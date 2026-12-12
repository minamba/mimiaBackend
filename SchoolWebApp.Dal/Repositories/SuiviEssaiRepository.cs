using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Dal.Repositories
{
    /// <summary>
    /// LE 1ER COURS DE L'ESSAI (Min's, 12/12/2026, oui 6820). Voir <see cref="ISuiviEssaiRepository"/>.
    /// Les seules écritures portent sur le journal `EnvoiAutomatique` (code RAPPEL_1ER_COURS) : jamais sur le parent ni l'enfant.
    /// </summary>
    public class SuiviEssaiRepository : ISuiviEssaiRepository
    {
        private const string Domaine1 = "@exemple.test";
        private const string Domaine2 = "@exemple.invalid";
        private const string Domaine3 = "@example.com";
        private const string Domaine4 = "@example.org";

        private readonly SchoolWebAppDatabaseContext _context;

        public SuiviEssaiRepository(SchoolWebAppDatabaseContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        // ------------------------------------------------------------------ lecture pour le parent
        public async Task<IReadOnlyList<CoursEnfant>> GetCoursEnfantsAsync(int parentId, CancellationToken ct = default)
        {
            var lignes = await RequeteCoursEnfants(parentId).ToListAsync(ct);

            return lignes
                .Select(l => new CoursEnfant(
                    l.EleveId,
                    l.NombreCours,
                    l.DernierCours is { } d ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : null,
                    l.Rapport is null
                        ? null
                        : new RapportSeanceResume(l.Rapport.Travaille, l.Rapport.ARevoir, l.Rapport.Matiere,
                            DateTime.SpecifyKind(l.Rapport.Date, DateTimeKind.Utc))))
                .ToList();
        }

        /// <summary>La requête seule : les tests vérifient sa traduction SQL Server (`ToQueryString`) sans base.</summary>
        public IQueryable<LigneCoursEnfant> RequeteCoursEnfants(int parentId) =>
            _context.Eleves
                .AsNoTracking()
                .Where(e => e.ParentId == parentId && e.ArchiveLe == null && e.AnonymiseLe == null)
                .OrderBy(e => e.Id)
                .Select(e => new LigneCoursEnfant
                {
                    EleveId = e.Id,
                    NombreCours = _context.Conversations.Count(c => c.EleveId == e.Id),
                    DernierCours = _context.Conversations
                        .Where(c => c.EleveId == e.Id)
                        .Max(c => (DateTime?)(c.DateDernierMessage ?? c.DateCreation)),
                    Rapport = _context.RapportsSeance
                        .Where(r => r.EleveId == e.Id)
                        .OrderByDescending(r => r.DateCreation)
                        .ThenByDescending(r => r.Id)
                        .Select(r => new LigneRapport
                        {
                            Travaille = r.Travaille,
                            ARevoir = r.ARevoir,
                            Matiere = r.Matiere!.Libelle,
                            Date = r.DateCreation,
                        })
                        .FirstOrDefault(),
                });

        public sealed class LigneCoursEnfant
        {
            public int EleveId { get; init; }
            public int NombreCours { get; init; }
            public DateTime? DernierCours { get; init; }
            public LigneRapport? Rapport { get; init; }
        }

        public sealed class LigneRapport
        {
            public string? Travaille { get; init; }
            public string? ARevoir { get; init; }
            public string? Matiere { get; init; }
            public DateTime Date { get; init; }
        }

        // ------------------------------------------------------------------ heure du 1er cours
        private IQueryable<EnvoiAutomatique> LigneRappel(int parentId)
        {
            var cle = PremierCoursEssai.Cle(parentId);
            return _context.EnvoisAutomatiques.Where(e => e.CodeModele == CodeModeleMail.RappelPremierCours && e.Cle == cle);
        }

        public async Task<DateTime?> GetHeurePremierCoursAsync(int parentId, CancellationToken ct = default)
        {
            var ligne = await LigneRappel(parentId).AsNoTracking()
                .Select(e => new { e.Statut, e.Occurrence })
                .FirstOrDefaultAsync(ct);

            return ligne is { Statut: PremierCoursEssai.StatutProgramme }
                ? DateTime.SpecifyKind(ligne.Occurrence, DateTimeKind.Utc)
                : null;
        }

        public async Task<bool> EnregistrerHeurePremierCoursAsync(
            int parentId, DateTime heureUtc, DateTime maintenantUtc, CancellationToken ct = default)
        {
            var ligne = await LigneRappel(parentId).FirstOrDefaultAsync(ct);
            if (ligne is not null)
            {
                if (ligne.Statut != PremierCoursEssai.StatutProgramme) return false;

                ligne.Occurrence = heureUtc;
                ligne.DateEnvoi = maintenantUtc;
                await _context.SaveChangesAsync(ct);
                return true;
            }

            ligne = new EnvoiAutomatique
            {
                CodeModele = CodeModeleMail.RappelPremierCours,
                ParentId = parentId,
                Cle = PremierCoursEssai.Cle(parentId),
                Occurrence = heureUtc,
                DateEnvoi = maintenantUtc,
                Statut = PremierCoursEssai.StatutProgramme,
            };
            _context.EnvoisAutomatiques.Add(ligne);

            try
            {
                await _context.SaveChangesAsync(ct);
                return true;
            }
            catch (DbUpdateException)
            {
                // Deux clics simultanés : l'index unique (code, clé) a refusé le second. On relit et on remplace.
                _context.Entry(ligne).State = EntityState.Detached;
                var existante = await LigneRappel(parentId).FirstOrDefaultAsync(ct);
                if (existante is not { Statut: PremierCoursEssai.StatutProgramme }) return false;
                existante.Occurrence = heureUtc;
                existante.DateEnvoi = maintenantUtc;
                await _context.SaveChangesAsync(ct);
                return true;
            }
        }

        // ------------------------------------------------------------------ rappel (5 b)
        public async Task<IReadOnlyList<RappelProgramme>> GetRappelsAsync(
            DateTime jusquaUtc, IReadOnlyCollection<string> adressesExclues, int limite, CancellationToken ct = default)
        {
            var lignes = await RequeteRappels(jusquaUtc, adressesExclues, DateTime.UtcNow).Take(limite).ToListAsync(ct);
            return lignes
                .Select(l => new RappelProgramme(
                    l.LigneId, l.ParentId, l.Mail!.Trim(), l.Prenom, DateTime.SpecifyKind(l.HeureUtc, DateTimeKind.Utc),
                    l.UnCours, l.EssaiActif, l.PrenomEnfant))
                .ToList();
        }

        /// <summary>
        /// Les rappels programmés dont l'heure est atteinte, OU dont un cours a commencé (à annuler tout de suite). Les
        /// administrateurs, adresses bannies et comptes de test sortent par la clôture « Annule » (même chemin).
        /// </summary>
        public IQueryable<LigneRappelProgramme> RequeteRappels(
            DateTime jusquaUtc, IReadOnlyCollection<string> adressesExclues, DateTime maintenantUtc)
        {
            var exclues = adressesExclues.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim().ToLower()).Distinct().ToList();

            return
                from e in _context.EnvoisAutomatiques.AsNoTracking()
                join p in _context.Parents.AsNoTracking() on e.ParentId equals p.Id
                where e.CodeModele == CodeModeleMail.RappelPremierCours
                      && e.Statut == PremierCoursEssai.StatutProgramme
                let unCours = _context.Conversations.Any(c => c.Eleve!.ParentId == p.Id)
                where e.Occurrence <= jusquaUtc || unCours
                orderby e.Occurrence
                select new LigneRappelProgramme
                {
                    LigneId = e.Id,
                    ParentId = p.Id,
                    Mail = p.Mail,
                    Prenom = p.Prenom,
                    HeureUtc = e.Occurrence,
                    UnCours = unCours,

                    // Joignable ET en essai actif ET pas un compte interne : sinon le rappel est annulé sans partir.
                    EssaiActif = p.Mail != null && p.Mail != ""
                                 && !p.EstAdministrateur
                                 && !_context.MailsBannis.Any(b => b.Mail == p.Mail)
                                 && !exclues.Contains(p.Mail.Trim().ToLower())
                                 && !p.Mail.EndsWith(Domaine1) && !p.Mail.EndsWith(Domaine2)
                                 && !p.Mail.EndsWith(Domaine3) && !p.Mail.EndsWith(Domaine4)
                                 && !p.Eleves.Any(x => x.Prenom != null && x.Prenom.Contains("Test"))
                                 && p.Abonnements.Any(a => a.Offre!.EstEssai
                                                           && a.Statut == StatutAbonnement.Actif
                                                           && (a.DateFin == null || a.DateFin > maintenantUtc)
                                                           && (a.PauseJusquau == null || a.PauseJusquau < maintenantUtc))
                                 && !p.Abonnements.Any(a => !a.Offre!.EstEssai && a.Statut != StatutAbonnement.Resilie),
                    PrenomEnfant = p.Eleves
                        .Where(x => x.ArchiveLe == null && x.AnonymiseLe == null)
                        .OrderBy(x => x.Id)
                        .Select(x => x.Prenom)
                        .FirstOrDefault(),
                };
        }

        public sealed class LigneRappelProgramme
        {
            public int LigneId { get; init; }
            public int ParentId { get; init; }
            public string? Mail { get; init; }
            public string? Prenom { get; init; }
            public DateTime HeureUtc { get; init; }
            public bool UnCours { get; init; }
            public bool EssaiActif { get; init; }
            public string? PrenomEnfant { get; init; }
        }

        public async Task<bool> PrendreRappelAsync(int ligneId, DateTime heureUtc, CancellationToken ct = default)
        {
            // Lue puis enregistrée sous la garde de concurrence d'EF : l'heure ne doit pas avoir bougé entre la lecture
            // de la cible et la prise (le parent a pu la changer entre-temps).
            var ligne = await _context.EnvoisAutomatiques.FirstOrDefaultAsync(e => e.Id == ligneId, ct);
            if (ligne is null || ligne.Statut != PremierCoursEssai.StatutProgramme || ligne.Occurrence != heureUtc) return false;

            var pris = await _context.EnvoisAutomatiques
                .Where(e => e.Id == ligneId && e.Statut == PremierCoursEssai.StatutProgramme && e.Occurrence == heureUtc)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.Statut, StatutEnvoiAutomatique.Reserve)
                    .SetProperty(e => e.DateEnvoi, DateTime.UtcNow), ct);

            _context.Entry(ligne).State = EntityState.Detached;
            return pris == 1;
        }

        public Task CloreRappelAsync(int ligneId, string statut, CancellationToken ct = default) =>
            _context.EnvoisAutomatiques
                .Where(e => e.Id == ligneId && e.Statut == PremierCoursEssai.StatutProgramme)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.Statut, statut)
                    .SetProperty(e => e.DateEnvoi, DateTime.UtcNow), ct);

        // ------------------------------------------------------------------ compte rendu (5 a)
        public async Task<IReadOnlyList<CandidatCompteRendu>> GetCandidatsCompteRenduAsync(
            DateTime premierCoursDepuisUtc, DateTime dernierMessageAvantUtc, IReadOnlyCollection<string> adressesExclues,
            DateTime maintenantUtc, int limite, CancellationToken ct = default)
        {
            var lignes = await RequeteCompteRendu(premierCoursDepuisUtc, dernierMessageAvantUtc, adressesExclues, maintenantUtc)
                .Take(limite)
                .ToListAsync(ct);

            return lignes
                .Select(l => new CandidatCompteRendu(
                    l.ParentId, l.Mail!.Trim(), l.Prenom,
                    DateTime.SpecifyKind(l.PremierCours, DateTimeKind.Utc),
                    DateTime.SpecifyKind(l.DernierMessage, DateTimeKind.Utc),
                    l.Secondes, l.MinutesAllouees * 60,
                    l.Rapport?.PrenomEnfant ?? l.PrenomEnfantDernierCours,
                    l.Rapport is null
                        ? null
                        : new RapportSeanceResume(l.Rapport.Travaille, l.Rapport.ARevoir, l.Rapport.Matiere, l.Rapport.Date)))
                .ToList();
        }

        /// <summary>
        /// Les foyers en ESSAI ACTIF (ni pause, ni formule payante) dont le 1er cours date de `premierCoursDepuisUtc` ou après,
        /// dont aucun message n'est plus récent que `dernierMessageAvantUtc` (aucun cours en train), et qui n'ont aucune
        /// ligne de compte rendu au journal (hors échec). Comptes internes, bannis, désabonnés de tout, enfants « Test » exclus.
        /// </summary>
        public IQueryable<LigneCompteRendu> RequeteCompteRendu(
            DateTime premierCoursDepuisUtc, DateTime dernierMessageAvantUtc, IReadOnlyCollection<string> adressesExclues,
            DateTime maintenantUtc)
        {
            var exclues = adressesExclues.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim().ToLower()).Distinct().ToList();

            return _context.Parents
                .AsNoTracking()
                .Where(p => p.Mail != null && p.Mail != ""
                            && !p.EstAdministrateur
                            && !_context.MailsBannis.Any(b => b.Mail == p.Mail)
                            && !exclues.Contains(p.Mail.Trim().ToLower())
                            && !p.Mail.EndsWith(Domaine1) && !p.Mail.EndsWith(Domaine2)
                            && !p.Mail.EndsWith(Domaine3) && !p.Mail.EndsWith(Domaine4)
                            && !p.Eleves.Any(x => x.Prenom != null && x.Prenom.Contains("Test"))
                            && !_context.DesabonnementsMail.Any(d => d.ParentId == p.Id)
                            && p.Abonnements.Any(a => a.Offre!.EstEssai
                                                      && a.Statut == StatutAbonnement.Actif
                                                      && (a.DateFin == null || a.DateFin > maintenantUtc)
                                                      && (a.PauseJusquau == null || a.PauseJusquau < maintenantUtc))
                            && !p.Abonnements.Any(a => !a.Offre!.EstEssai && a.Statut != StatutAbonnement.Resilie)
                            && _context.Conversations.Any(c => c.Eleve!.ParentId == p.Id)
                            && _context.Conversations.Where(c => c.Eleve!.ParentId == p.Id).Min(c => c.DateCreation) >= premierCoursDepuisUtc
                            && !_context.Conversations.Any(c => c.Eleve!.ParentId == p.Id
                                                                && (c.DateDernierMessage ?? c.DateCreation) > dernierMessageAvantUtc)
                            && !_context.EnvoisAutomatiques.Any(e => e.ParentId == p.Id
                                                                     && (e.CodeModele == CodeModeleMail.CompteRenduPremierCours
                                                                         || e.CodeModele == CodeModeleMail.CompteRenduPremierCoursSansRapport)
                                                                     && e.Statut != StatutEnvoiAutomatique.Echec))
                .OrderBy(p => p.Id)
                .Select(p => new LigneCompteRendu
                {
                    ParentId = p.Id,
                    Mail = p.Mail,
                    Prenom = p.Prenom,
                    PremierCours = _context.Conversations.Where(c => c.Eleve!.ParentId == p.Id).Min(c => c.DateCreation),
                    DernierMessage = _context.Conversations.Where(c => c.Eleve!.ParentId == p.Id)
                        .Max(c => c.DateDernierMessage ?? c.DateCreation),

                    // Les secondes de l'ESSAI en cours (toutes ses périodes, tous les enfants) et son pot.
                    Secondes = p.Abonnements
                        .Where(a => a.Offre!.EstEssai && a.Statut == StatutAbonnement.Actif)
                        .SelectMany(a => a.Consommations)
                        .Sum(c => (int?)c.SecondesConsommees) ?? 0,
                    // LE POT RÉEL (contrôle d'Ismail S1) : `vw_ForfaitAbonnement` (recharges offertes comprises), la même
                    // source que l'écran ; le pot de l'offre seulement si la vue ne rend rien (comme `ForfaitAsync`).
                    MinutesAllouees = p.Abonnements
                        .Where(a => a.Offre!.EstEssai && a.Statut == StatutAbonnement.Actif)
                        .Select(a => _context.ForfaitsAbonnement.Where(f => f.AbonnementId == a.Id)
                                         .Select(f => (int?)f.MinutesAllouees).FirstOrDefault()
                                     ?? a.Offre!.MinutesPotMensuel)
                        .FirstOrDefault(),
                    PrenomEnfantDernierCours = _context.Conversations
                        .Where(c => c.Eleve!.ParentId == p.Id)
                        .OrderByDescending(c => c.DateDernierMessage ?? c.DateCreation)
                        .Select(c => c.Eleve!.Prenom)
                        .FirstOrDefault(),

                    // LE DERNIER RAPPORT DU FOYER (le plus récent, tous enfants) : la version A du compte rendu.
                    Rapport = _context.RapportsSeance
                        .Where(r => r.Eleve!.ParentId == p.Id)
                        .OrderByDescending(r => r.DateCreation)
                        .ThenByDescending(r => r.Id)
                        .Select(r => new LigneRapportFoyer
                        {
                            PrenomEnfant = r.Eleve!.Prenom,
                            Travaille = r.Travaille,
                            ARevoir = r.ARevoir,
                            Matiere = r.Matiere!.Libelle,
                            Date = r.DateCreation,
                        })
                        .FirstOrDefault(),
                });
        }

        public sealed class LigneCompteRendu
        {
            public int ParentId { get; init; }
            public string? Mail { get; init; }
            public string? Prenom { get; init; }
            public DateTime PremierCours { get; init; }
            public DateTime DernierMessage { get; init; }
            public int Secondes { get; init; }
            public int MinutesAllouees { get; init; }
            public string? PrenomEnfantDernierCours { get; init; }
            public LigneRapportFoyer? Rapport { get; init; }
        }

        public sealed class LigneRapportFoyer
        {
            public string? PrenomEnfant { get; init; }
            public string? Travaille { get; init; }
            public string? ARevoir { get; init; }
            public string? Matiere { get; init; }
            public DateTime Date { get; init; }
        }

        // ------------------------------------------------------------------ règle commune
        public async Task<HashSet<int>> GetParentsDejaServisAsync(
            IReadOnlyCollection<int> parentIds, DateTime debutUtc, DateTime finUtc, bool rappelActif, CancellationToken ct = default)
        {
            if (parentIds.Count == 0) return [];
            var ids = parentIds.Distinct().ToList();

            var parMail = await _context.JournalMails.AsNoTracking()
                .Where(j => j.ParentId != null && ids.Contains(j.ParentId.Value)
                            && !j.EnCopie && j.Gabarit == "diffusion"
                            && j.DateEnvoi >= debutUtc && j.DateEnvoi < finUtc)
                .Select(j => j.ParentId!.Value)
                .Distinct()
                .ToListAsync(ct);

            var parEnvoi = await RequeteEnvoisDuJour(ids, debutUtc, finUtc, rappelActif).ToListAsync(ct);

            return [.. parMail, .. parEnvoi];
        }

        /// <summary>
        /// Un courriel automatique réservé ou parti aujourd'hui (au cas où le journal des mails ne l'aurait pas encore),
        /// ou — SEULEMENT SI LE RAPPEL EST ALLUMÉ (contrôle d'Ismail S2) — un rappel du 1er cours programmé dans la journée
        /// (priorité 1 : il garde sa place). Rappel éteint : un rappel « programmé » ne partira pas, il ne bloque rien.
        /// </summary>
        public IQueryable<int> RequeteEnvoisDuJour(IReadOnlyCollection<int> ids, DateTime debutUtc, DateTime finUtc, bool rappelActif) =>
            _context.EnvoisAutomatiques.AsNoTracking()
                .Where(e => ids.Contains(e.ParentId)
                            && ((rappelActif
                                 && e.CodeModele == CodeModeleMail.RappelPremierCours
                                 && e.Statut == PremierCoursEssai.StatutProgramme
                                 && e.Occurrence >= debutUtc && e.Occurrence < finUtc)
                                || ((e.Statut == StatutEnvoiAutomatique.Envoye || e.Statut == StatutEnvoiAutomatique.Reserve)
                                    && e.DateEnvoi >= debutUtc && e.DateEnvoi < finUtc)))
                .Select(e => e.ParentId)
                .Distinct();

        public async Task<HashSet<int>> GetParentsAvecHeureChoisieAsync(
            IReadOnlyCollection<int> parentIds, bool rappelActif, CancellationToken ct = default)
        {
            if (parentIds.Count == 0) return [];
            var liste = await RequeteAvecHeureChoisie(parentIds.Distinct().ToList(), rappelActif).ToListAsync(ct);
            return [.. liste];
        }

        /// <summary>
        /// Les parents dont le rappel du 1er cours est parti (ou en cours d'envoi), et — SEULEMENT SI LE RAPPEL EST ALLUMÉ
        /// (contrôle d'Ismail S2) — ceux dont il est encore programmé. Rappel éteint : la relance J+1 reste celle d'avant.
        /// </summary>
        public IQueryable<int> RequeteAvecHeureChoisie(IReadOnlyCollection<int> ids, bool rappelActif) =>
            _context.EnvoisAutomatiques.AsNoTracking()
                .Where(e => ids.Contains(e.ParentId)
                            && e.CodeModele == CodeModeleMail.RappelPremierCours
                            && ((rappelActif && e.Statut == PremierCoursEssai.StatutProgramme)
                                || e.Statut == StatutEnvoiAutomatique.Reserve
                                || e.Statut == StatutEnvoiAutomatique.Envoye))
                .Select(e => e.ParentId)
                .Distinct();
    }
}
