using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Dal.Repositories
{
    public class EnvoiAutomatiqueRepository : IEnvoiAutomatiqueRepository
    {
        private readonly SchoolWebAppDatabaseContext _context;

        public EnvoiAutomatiqueRepository(SchoolWebAppDatabaseContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        /// <summary>
        /// Les parents qu'on a le droit d'écrire pour une catégorie : une
        /// adresse, pas bannie, pas désabonnée.
        ///
        /// ÉCRIT UNE FOIS, partagé par toutes les requêtes : un filtre recopié
        /// quatre fois finit toujours par manquer à l'une d'elles — et c'est
        /// alors un parent désabonné qui reçoit quand même.
        /// </summary>
        private IQueryable<Entities.Parent> Joignables(string? categorie)
        {
            var requete = _context.Parents
                .AsNoTracking()
                .Where(p => p.Mail != null && p.Mail != ""
                            && !_context.MailsBannis.Any(b => b.Mail == p.Mail));

            // LE FILTRE D'ENVOI COMMERCIAL (19/11/2026) : une offre ne part qu'à qui a consenti. Posé ICI, une seule fois,
            // il vaut pour la diffusion à tous comme pour les courriels programmés par cible. Le consentement est LA
            // source de vérité : un ancien désabonnement des « annonces », antérieur, ne l'emporte pas sur un accord donné
            // depuis en cochant la case ; et le retrait, lui, remet `OffresEmail` à faux.
            if (CategorieDesabonnement.EstCommerciale(categorie)) return requete.Where(ConsentEnVigueur(categorie!));

            return categorie == null
                ? requete
                : requete.Where(p => !_context.DesabonnementsMail.Any(d => d.ParentId == p.Id && d.Categorie == categorie));
        }

        /// <summary>
        /// LE CONSENTEMENT AUX OFFRES EN VIGUEUR : la case cochée, ET aucune désinscription écrite APRÈS l'accord.
        ///
        /// LE PIÈGE DU RETOUR ARRIÈRE (20/11/2026, revue d'Omar). L'ancien code ne connaît pas `OffresEmail` : un parent
        /// qui se désinscrit pendant un retour arrière n'y laisse qu'une ligne `DesabonnementMail` « diffusion », et
        /// garde `OffresEmail = 1`. Sans ce test, la remise en ligne du lot lui renverrait les offres. Une ligne
        /// ANTÉRIEURE à l'accord, elle, ne compte pas : c'est l'ancien désabonnement des « annonces », dépassé par la case
        /// cochée depuis. Un accord sans date (impossible par le code) ne résiste à aucune ligne.
        ///
        /// UNE SEULE DÉFINITION, pour l'envoi (`Joignables`) comme pour l'état affiché (`EstDesabonneAsync`).
        /// </summary>
        private Expression<Func<Entities.Parent, bool>> ConsentEnVigueur(string categorie) =>
            p => p.OffresEmail
                 && !_context.DesabonnementsMail.Any(d =>
                     d.ParentId == p.Id
                     && d.Categorie == categorie
                     && (p.OffresEmailConsentiLe == null || d.DateCreation > p.OffresEmailConsentiLe));

        public async Task<IReadOnlyList<DestinataireAutomatique>> GetEssaisExpirantAsync(
            DateTime debutUtc, DateTime finUtc, DateTime maintenantUtc, int limite, CancellationToken ct = default)
        {
            // LA FIN D'ESSAI SE LIT SUR LA DATE, PAS SUR LE STATUT : un essai
            // expiré reste « Actif » en base tant que personne ne l'a relu (la
            // bascule est paresseuse). `Resilie` écarte en revanche un essai
            // interrompu par le choix d'une formule payante.
            var essais = await _context.Abonnements
                .AsNoTracking()
                .Where(a => a.Offre!.EstEssai
                            && a.Statut != StatutAbonnement.Resilie
                            && a.DateFin != null
                            && a.DateFin >= debutUtc
                            && a.DateFin < finUtc
                            && a.DateFin > maintenantUtc)
                .OrderBy(a => a.DateFin)
                .Select(a => new { a.Id, a.ParentId, a.DateFin })
                .ToListAsync(ct);

            if (essais.Count == 0) return [];

            var cles = essais.Select(e => $"abonnement:{e.Id}").ToList();

            var dejaPrevenus = await _context.EnvoisAutomatiques
                .AsNoTracking()
                .Where(e => e.CodeModele == CodeModeleMail.FinEssai && e.Cle != null && cles.Contains(e.Cle))
                .Select(e => e.Cle!)
                .ToListAsync(ct);

            var parentsIds = essais.Select(e => e.ParentId).Distinct().ToList();

            // UN PARENT QUI A DÉJÀ UNE FORMULE PAYANTE n'a rien à apprendre de la
            // fin de son essai. NI CELUI QUI A DÉJÀ REÇU « TEMPS ÉPUISÉ » (05/12/2026) :
            // un seul courriel de fin d'essai par parent.
            var parents = await Joignables(null)
                .Where(p => parentsIds.Contains(p.Id)
                            && !p.Abonnements.Any(b => !b.Offre!.EstEssai && b.Statut != StatutAbonnement.Resilie)
                            && !_context.EnvoisAutomatiques.Any(e => e.ParentId == p.Id
                                                                     && e.CodeModele == CodeModeleMail.EssaiTempsEpuise
                                                                     && e.Statut != StatutEnvoiAutomatique.Echec))
                .Select(p => new { p.Id, p.Mail, p.Prenom })
                .ToDictionaryAsync(p => p.Id, ct);

            return essais
                .Where(e => !dejaPrevenus.Contains($"abonnement:{e.Id}") && parents.ContainsKey(e.ParentId))
                .Take(limite)
                .Select(e => new DestinataireAutomatique(
                    e.ParentId, parents[e.ParentId].Mail!, parents[e.ParentId].Prenom, e.Id, e.DateFin))
                .ToList();
        }

        public async Task<DestinataireAutomatique?> GetEssaiTempsEpuiseAsync(int parentId, CancellationToken ct = default)
        {
            // L'ESSAI EN COURS (non résilié) : c'est lui que le décompte vient d'user.
            var essai = await _context.Abonnements
                .AsNoTracking()
                .Where(a => a.ParentId == parentId && a.Offre!.EstEssai && a.Statut != StatutAbonnement.Resilie)
                .OrderByDescending(a => a.Id)
                .Select(a => (int?)a.Id)
                .FirstOrDefaultAsync(ct);

            if (essai is null) return null;

            // UN SEUL COURRIEL DE FIN D'ESSAI PAR PARENT : ni « temps épuisé » déjà parti (ou réservé), ni « Période
            // d’essai » (FIN_ESSAI, « se termine demain »). Un envoi en ÉCHEC ne compte pas : le parent n'a rien reçu.
            var ligne = await Joignables(null)
                .Where(p => p.Id == parentId
                            && !p.Abonnements.Any(b => !b.Offre!.EstEssai && b.Statut != StatutAbonnement.Resilie)
                            && !_context.EnvoisAutomatiques.Any(e => e.ParentId == p.Id
                                                                     && (e.CodeModele == CodeModeleMail.EssaiTempsEpuise
                                                                         || e.CodeModele == CodeModeleMail.FinEssai)
                                                                     && e.Statut != StatutEnvoiAutomatique.Echec))
                .Select(p => new { p.Id, p.Mail, p.Prenom })
                .FirstOrDefaultAsync(ct);

            return ligne is null ? null : new DestinataireAutomatique(ligne.Id, ligne.Mail!.Trim(), ligne.Prenom, essai);
        }

        public async Task<IReadOnlyList<CandidatEssaiNonCommence>> GetEssaiNonCommenceAsync(
            DateTime inscritDepuisUtc, DateTime inscritAvantUtc, IReadOnlyCollection<string> objets,
            IReadOnlyCollection<string> adressesExclues, DateTime maintenantUtc, CancellationToken ct = default)
        {
            var lignes = await RequeteEssaiNonCommence(inscritDepuisUtc, inscritAvantUtc, objets, adressesExclues, maintenantUtc)
                .ToListAsync(ct);

            return lignes
                .Select(l => new CandidatEssaiNonCommence(
                    l.Id, l.Mail!.Trim(), l.Prenom, l.DateCreation, l.Enfants, l.Recus.Count, l.Recus.Max()))
                .ToList();
        }

        /// <summary>La requête seule : les tests vérifient sa traduction SQL Server (`ToQueryString`) sans base.</summary>
        public IQueryable<LigneEssaiNonCommence> RequeteEssaiNonCommence(
            DateTime inscritDepuisUtc, DateTime inscritAvantUtc, IReadOnlyCollection<string> objets,
            IReadOnlyCollection<string> adressesExclues, DateTime maintenantUtc)
        {
            var sujets = objets.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim()).Distinct().ToList();
            var exclues = adressesExclues.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim().ToLower()).Distinct().ToList();

            return Joignables(null)
                .Where(p => !p.EstAdministrateur
                            && p.DateCreation >= inscritDepuisUtc
                            && p.DateCreation < inscritAvantUtc
                            && !exclues.Contains(p.Mail!.Trim().ToLower())

                            // UN ESSAI EN COURS : Actif, non expiré, pas en pause.
                            && p.Abonnements.Any(a => a.Offre!.EstEssai
                                                      && a.Statut == StatutAbonnement.Actif
                                                      && (a.DateFin == null || a.DateFin > maintenantUtc)
                                                      && (a.PauseJusquau == null || a.PauseJusquau < maintenantUtc))

                            // DÉJÀ ABONNÉ : rien à relancer.
                            && !p.Abonnements.Any(a => !a.Offre!.EstEssai && a.Statut != StatutAbonnement.Resilie)

                            // AUCUN COURS : ni conversation (enfants archivés compris), ni seconde consommée.
                            && !_context.Conversations.Any(c => c.Eleve!.ParentId == p.Id)
                            && !p.Abonnements.Any(a => a.Consommations.Any(c => c.SecondesConsommees > 0))

                            // DÉSABONNÉ D'UN COURRIEL, QUEL QU'IL SOIT (comme `cible.sh`) ; COMPTE DE TEST (enfant « Test »).
                            && !_context.DesabonnementsMail.Any(d => d.ParentId == p.Id)
                            && !p.Eleves.Any(e => e.Prenom != null && e.Prenom.Contains("Test")))
                .OrderBy(p => p.DateCreation)
                .Select(p => new LigneEssaiNonCommence
                {
                    Id = p.Id,
                    Mail = p.Mail,
                    Prenom = p.Prenom,
                    DateCreation = p.DateCreation,
                    Enfants = p.Eleves.Count(e => e.ArchiveLe == null && e.AnonymiseLe == null),
                    Recus = _context.JournalMails.Where(j => !j.EnCopie
                                                             && (j.ParentId == p.Id || j.Destinataire == p.Mail)
                                                             && sujets.Contains(j.Sujet))
                        .Select(j => (DateTime?)j.DateEnvoi)
                        .ToList(),
                });
        }

        public sealed class LigneEssaiNonCommence
        {
            public int Id { get; init; }
            public string? Mail { get; init; }
            public string? Prenom { get; init; }
            public DateTime DateCreation { get; init; }
            public int Enfants { get; init; }
            public List<DateTime?> Recus { get; init; } = [];
        }

        public async Task<IReadOnlyList<DestinataireAutomatique>> GetDemandeAvis1hAsync(
            IReadOnlyCollection<string> adressesExclues, IReadOnlyCollection<int> parentsExclus, DateTime maintenantUtc,
            int limite, CancellationToken ct = default)
        {
            var sujets = await SujetsDemandeAvis1hAsync(ct);

            var lignes = await RequeteDemandeAvis1h(sujets, adressesExclues, parentsExclus, maintenantUtc)
                .Take(Math.Max(1, limite))
                .ToListAsync(ct);

            return lignes.Select(l => new DestinataireAutomatique(l.Id, l.Mail!.Trim(), l.Prenom, null, null)).ToList();
        }

        public async Task<bool> RelireDemandeAvis1hAsync(
            int parentId, IReadOnlyCollection<string> adressesExclues, IReadOnlyCollection<int> parentsExclus,
            DateTime maintenantUtc, CancellationToken ct = default)
        {
            var sujets = await SujetsDemandeAvis1hAsync(ct);
            return await RequeteDemandeAvis1h(sujets, adressesExclues, parentsExclus, maintenantUtc)
                .AnyAsync(p => p.Id == parentId, ct);
        }

        /// <summary>
        /// « DÉJÀ REÇU À LA MAIN » : les objets du modèle manuel (id 24 en ligne, retrouvé par son nom, et son objet écrit en
        /// dur depuis le 13/12 : il va être supprimé) et du modèle automatique lui-même. Lus d'abord : modifiables.
        /// </summary>
        private async Task<List<string>> SujetsDemandeAvis1hAsync(CancellationToken ct)
        {
            var noms = DemandeAvis1h.NomsModeleManuel.ToList();
            var sujets = await _context.ModelesMail.AsNoTracking()
                .Where(m => noms.Contains(m.Nom) || m.Code == CodeModeleMail.AvisDemande1h)
                .Select(m => m.Sujet)
                .ToListAsync(ct);
            sujets.Add(DemandeAvis1h.ObjetModeleManuel);
            return sujets;
        }

        public async Task<IReadOnlyList<CandidatBienvenue>> GetBienvenueAsync(
            DateTime creeDepuisUtc, DateTime creeAvantUtc, IReadOnlyCollection<string> adressesExclues, int limite,
            int? seulParentId = null, CancellationToken ct = default)
        {
            var requete = RequeteBienvenue(creeDepuisUtc, creeAvantUtc, adressesExclues);
            if (seulParentId is { } id) requete = requete.Where(l => l.Id == id);

            var lignes = await requete.Take(Math.Max(1, limite)).ToListAsync(ct);
            return lignes.Select(l => new CandidatBienvenue(l.Id, l.Mail!.Trim(), l.Prenom, l.DateCreation, l.Enfants)).ToList();
        }

        /// <summary>
        /// L'ACCUEIL (13/12/2026) : parent créé dans la fenêtre, joignable (adresse, non banni), ni administrateur, ni compte
        /// de test, jamais accueilli (réservation BIENVENUE non échouée), moins de 3 échecs. Le nombre d'enfants non archivés
        /// décide de la version. La requête seule : les tests vérifient sa traduction SQL Server sans base.
        /// </summary>
        public IQueryable<LigneBienvenue> RequeteBienvenue(
            DateTime creeDepuisUtc, DateTime creeAvantUtc, IReadOnlyCollection<string> adressesExclues)
        {
            var exclues = adressesExclues.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim().ToLower()).Distinct().ToList();
            var code = Bienvenue.CodeJournal;

            return Joignables(null)
                .Where(p => !p.EstAdministrateur
                            && p.DateCreation >= creeDepuisUtc
                            && p.DateCreation < creeAvantUtc
                            && !exclues.Contains(p.Mail!.Trim().ToLower())
                            && !p.Mail!.Trim().ToLower().EndsWith(DemandeAvis1h.DomaineTest1)
                            && !p.Mail!.Trim().ToLower().EndsWith(DemandeAvis1h.DomaineTest2)
                            && !p.Mail!.Trim().ToLower().EndsWith(DemandeAvis1h.DomaineTest3)
                            && !p.Mail!.Trim().ToLower().EndsWith(DemandeAvis1h.DomaineTest4)
                            && !p.Eleves.Any(e => e.Prenom != null && e.Prenom.Contains("Test"))

                            // COURS DÉJÀ COMMENCÉ (Slimane 03h45, Omar 13/12) : même critère que la relance essai,
                            // ni conversation (enfants archivés compris), ni seconde consommée. La relecture repasse ici.
                            && !_context.Conversations.Any(c => c.Eleve!.ParentId == p.Id)
                            && !p.Abonnements.Any(a => a.Consommations.Any(c => c.SecondesConsommees > 0))

                            && !_context.EnvoisAutomatiques.Any(e => e.ParentId == p.Id
                                                                     && e.CodeModele == code
                                                                     && e.Statut != StatutEnvoiAutomatique.Echec)
                            && _context.EnvoisAutomatiques.Count(e => e.ParentId == p.Id
                                                                      && e.CodeModele == code
                                                                      && e.Statut == StatutEnvoiAutomatique.Echec)
                               < DemandeAvis1h.EchecsMaximum)
                .OrderBy(p => p.DateCreation)
                .Select(p => new LigneBienvenue
                {
                    Id = p.Id,
                    Mail = p.Mail,
                    Prenom = p.Prenom,
                    DateCreation = p.DateCreation,
                    Enfants = p.Eleves.Count(e => e.ArchiveLe == null && e.AnonymiseLe == null),
                });
        }

        public sealed class LigneBienvenue
        {
            public int Id { get; init; }
            public string? Mail { get; init; }
            public string? Prenom { get; init; }
            public DateTime DateCreation { get; init; }
            public int Enfants { get; init; }
        }

        public async Task<CandidatEssaiNonCommence?> RelireEssaiNonCommenceAsync(
            int parentId, DateTime inscritDepuisUtc, DateTime inscritAvantUtc, IReadOnlyCollection<string> objets,
            IReadOnlyCollection<string> adressesExclues, DateTime maintenantUtc, CancellationToken ct = default)
        {
            var l = await RequeteEssaiNonCommence(inscritDepuisUtc, inscritAvantUtc, objets, adressesExclues, maintenantUtc)
                .Where(x => x.Id == parentId)
                .FirstOrDefaultAsync(ct);

            return l is null
                ? null
                : new CandidatEssaiNonCommence(l.Id, l.Mail!.Trim(), l.Prenom, l.DateCreation, l.Enfants, l.Recus.Count, l.Recus.Max());
        }

        public async Task<IReadOnlyList<(DateTime DateEnvoiUtc, string Gabarit, string Sujet)>> GetMailsRecusAsync(
            int parentId, string mail, DateTime depuisUtc, CancellationToken ct = default)
        {
            var adresse = (mail ?? string.Empty).Trim();
            var lignes = await _context.JournalMails.AsNoTracking()
                .Where(j => !j.EnCopie && j.DateEnvoi > depuisUtc && (j.ParentId == parentId || j.Destinataire == adresse))
                .Select(j => new { j.DateEnvoi, j.Gabarit, j.Sujet })
                .ToListAsync(ct);

            return lignes.Select(j => (j.DateEnvoi, j.Gabarit, j.Sujet)).ToList();
        }

        public async Task<IReadOnlyList<MailRecu>> GetMailsRecusParParentsAsync(
            IReadOnlyCollection<int> parentIds, IReadOnlyCollection<string> mails, DateTime depuisUtc, string? prefixeObjet,
            CancellationToken ct = default)
        {
            var ids = parentIds.Where(i => i > 0).Distinct().ToList();
            var adresses = mails.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim()).Distinct().ToList();
            if (ids.Count == 0 && adresses.Count == 0) return [];

            var prefixe = (prefixeObjet ?? string.Empty).Trim();
            var avecPrefixe = prefixe.Length >= 6;

            var lignes = await _context.JournalMails.AsNoTracking()
                .Where(j => !j.EnCopie
                            && ((j.ParentId != null && ids.Contains(j.ParentId.Value)) || adresses.Contains(j.Destinataire))
                            && (j.DateEnvoi > depuisUtc || (avecPrefixe && j.Sujet.StartsWith(prefixe))))
                .Select(j => new { j.ParentId, j.Destinataire, j.DateEnvoi, j.Gabarit, j.Sujet })
                .ToListAsync(ct);

            return lignes.Select(j => new MailRecu(j.ParentId, j.Destinataire, j.DateEnvoi, j.Gabarit, j.Sujet)).ToList();
        }

        /// <summary>La requête seule : les tests vérifient sa traduction SQL Server (`ToQueryString`) sans base.</summary>
        public IQueryable<Entities.Parent> RequeteDemandeAvis1h(
            IReadOnlyCollection<string> sujetsDejaRecus, IReadOnlyCollection<string> adressesExclues,
            IReadOnlyCollection<int> parentsExclus, DateTime maintenantUtc)
        {
            var sujets = sujetsDejaRecus.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim()).Distinct().ToList();
            var exclues = adressesExclues.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim().ToLower()).Distinct().ToList();
            var ids = parentsExclus.Distinct().ToList();
            var code = CodeModeleMail.AvisDemande1h;

            return Joignables(CategorieDesabonnement.Avis)
                .Where(p => !p.EstAdministrateur
                            && !ids.Contains(p.Id)
                            && !exclues.Contains(p.Mail!.Trim().ToLower())
                            && !p.Eleves.Any(e => e.Prenom != null && e.Prenom.Contains("Test"))

                            // DOMAINES DE TEST écartés ICI, avant la limite du lot (sinon ils prendraient des places).
                            && !p.Mail!.Trim().ToLower().EndsWith(DemandeAvis1h.DomaineTest1)
                            && !p.Mail!.Trim().ToLower().EndsWith(DemandeAvis1h.DomaineTest2)
                            && !p.Mail!.Trim().ToLower().EndsWith(DemandeAvis1h.DomaineTest3)
                            && !p.Mail!.Trim().ToLower().EndsWith(DemandeAvis1h.DomaineTest4)

                            // 1 H EXACTE (3 600 s), tous enfants et tous abonnements confondus.
                            && _context.ConsommationsEleves
                                .Where(c => c.Abonnement!.ParentId == p.Id)
                                .Sum(c => c.SecondesConsommees) >= DemandeAvis1h.SeuilSecondes

                            // UNE PÉRIODE EN COURS (Othman) : un essai jugé sur sa fin de période (un essai expiré reste
                            // « Actif » en base), une formule sur sa date de fin (sa période se renouvelle à la lecture).
                            && p.Abonnements.Any(a => a.Statut != StatutAbonnement.Resilie
                                                      && (a.DateFin == null || a.DateFin > maintenantUtc)
                                                      && (!a.Offre!.EstEssai || a.PeriodeFin >= maintenantUtc))

                            // NI AVIS, NI HEURE OFFERTE, NI CET ENVOI (réservé, envoyé ou antérieur), NI LE MODÈLE MANUEL.
                            && !_context.AvisClients.Any(v => v.ParentId == p.Id)
                            && !_context.CadeauxAvis.Any(k => k.ParentId == p.Id)
                            && !_context.EnvoisAutomatiques.Any(e => e.ParentId == p.Id
                                                                     && e.CodeModele == code
                                                                     && e.Statut != StatutEnvoiAutomatique.Echec)

                            // 3 ÉCHECS : on arrête (plus de ligne « Echec » toutes les 5 min).
                            && _context.EnvoisAutomatiques.Count(e => e.ParentId == p.Id
                                                                      && e.CodeModele == code
                                                                      && e.Statut == StatutEnvoiAutomatique.Echec)
                               < DemandeAvis1h.EchecsMaximum
                            && !_context.JournalMails.Any(j => !j.EnCopie
                                                               && (j.ParentId == p.Id || j.Destinataire == p.Mail)
                                                               && sujets.Contains(j.Sujet)))
                .OrderBy(p => p.Id);
        }

        public async Task<IReadOnlyList<DestinataireAutomatique>> GetAvisEssaiAsync(
            DateTime inscritApresUtc, DateTime inscritAvantUtc, int limite, CancellationToken ct = default) =>
            await RequeteAvisEssai(inscritApresUtc, inscritAvantUtc)
                .Take(limite)
                .Select(p => new DestinataireAutomatique(p.Id, p.Mail!, p.Prenom, null, null))
                .ToListAsync(ct);

        /// <summary>
        /// MODÈLE 5 (AVIS_ESSAI) : son texte parle de la 1re séance → AU MOINS UN COURS FAIT (complément Slimane, Omar 13/12),
        /// critère inverse de « aucun cours » : une conversation (enfants archivés compris) ou une seconde consommée.
        /// </summary>
        public IQueryable<Entities.Parent> RequeteAvisEssai(DateTime inscritApresUtc, DateTime inscritAvantUtc) =>
            Joignables(CategorieDesabonnement.Avis)
                .Where(p => p.DateCreation > inscritApresUtc
                            && p.DateCreation <= inscritAvantUtc
                            && p.Abonnements.Any(a => a.Offre!.EstEssai)
                            && (_context.Conversations.Any(c => c.Eleve!.ParentId == p.Id)
                                || p.Abonnements.Any(a => a.Consommations.Any(c => c.SecondesConsommees > 0)))
                            && !_context.AvisClients.Any(v => v.ParentId == p.Id)
                            && !_context.EnvoisAutomatiques.Any(e =>
                                e.ParentId == p.Id && e.CodeModele == CodeModeleMail.AvisEssai))
                .OrderBy(p => p.DateCreation);

        public async Task<IReadOnlyList<DestinataireAutomatique>> GetAvisGeneralAsync(
            DateTime depuisUtc, int limite, CancellationToken ct = default) =>
            await Joignables(CategorieDesabonnement.Avis)
                .Where(p => p.Abonnements.Any(a => a.Statut == StatutAbonnement.Actif && !a.Offre!.EstEssai)
                            && !_context.AvisClients.Any(v => v.ParentId == p.Id)

                            // LA FENÊTRE COMPTE LES DEUX DEMANDES D'AVIS : un parent
                            // sollicité à la fin de son essai n'a pas à l'être de
                            // nouveau le mois suivant.
                            && !_context.EnvoisAutomatiques.Any(e =>
                                e.ParentId == p.Id
                                && (e.CodeModele == CodeModeleMail.AvisGeneral || e.CodeModele == CodeModeleMail.AvisEssai)
                                && e.DateEnvoi > depuisUtc))
                .OrderBy(p => p.Id)
                .Take(limite)
                .Select(p => new DestinataireAutomatique(p.Id, p.Mail!, p.Prenom, null, null))
                .ToListAsync(ct);

        public async Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesOffresAsync(
            CancellationToken ct = default)
        {
            // « OFFRES ET PROMOTIONS » : ni les bannis — ils ne reçoivent plus rien du
            // tout —, et SEULEMENT les parents qui ont consenti aux offres par email (19/11/2026).
            var lignes = await Joignables(CategorieDesabonnement.Diffusion)
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Mail, p.Prenom })
                .ToListAsync(ct);

            // Une même adresse sur deux comptes ne reçoit qu'un courriel.
            return lignes
                .GroupBy(p => p.Mail!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new DestinataireAutomatique(g.First().Id, g.Key, g.First().Prenom, null, null))
                .ToList();
        }

        public async Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesInformationAsync(
            CancellationToken ct = default)
        {
            // LE « MESSAGE DE DIFFUSION » VA À TOUS (décision de Min's, 20/11/2026) : le filtre sans catégorie — une
            // adresse, pas bannie —, SANS le consentement aux offres ni un ancien désabonnement des « annonces » : ce sont
            // les informations de Mimia que Min's envoie à tous les parents.
            var lignes = await Joignables(null)
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Mail, p.Prenom })
                .ToListAsync(ct);

            return lignes
                .GroupBy(p => p.Mail!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new DestinataireAutomatique(g.First().Id, g.Key, g.First().Prenom, null, null))
                .ToList();
        }

        public Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesAsync(string mode, CancellationToken ct = default) =>
            mode switch
            {
                ModeDiffusion.Information => GetDestinatairesInformationAsync(ct),
                ModeDiffusion.Offres => GetDestinatairesOffresAsync(ct),
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Mode de diffusion inconnu."),
            };

        /// <summary>La base d'un mode : tous les joignables (information), ou les seuls consentants (offres).</summary>
        private IQueryable<Entities.Parent> BaseDuMode(string mode) =>
            mode switch
            {
                ModeDiffusion.Information => Joignables(null),
                ModeDiffusion.Offres => Joignables(CategorieDesabonnement.Diffusion),
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Mode de diffusion inconnu."),
            };

        /// <summary>
        /// UN GROUPE DE PARENTS (04/12/2026), appliqué à une base. Les définitions, choisies pour coller aux mots de
        /// Camara :
        ///  - formule:X — un abonnement payant à X, actif ou en pause ;
        ///  - essai — un essai ouvert (non résilié) et aucune formule payante en cours. L'essai n'a plus de date de fin
        ///    depuis le 18/10/2026 : on ne la regarde pas ;
        ///  - essai_non_commence — aucune formule payante en cours, et pas une seconde de cours consommée, jamais (essai
        ///    ouvert ou pas encore) ;
        ///  - essai_entame — « essai » ET au moins une seconde de cours consommée ET aucun essai fini (règle de
        ///    « essai_termine » ci-dessous) : un essai épuisé mais pas encore clos est « terminé », pas « entamé » ;
        ///  - essai_termine — un essai FINI : clos (`Resilie`), date de fin passée (anciens essais d'avant le 18/10/2026),
        ///    ou minutes épuisées sur la période (pot de `vw_ForfaitAbonnement`, ajustements compris, comme le verdict
        ///    `EssaiEpuise`) — ET aucune formule payante en cours (ceux-là sont dans « Formule … ») ET aucun impayé (ceux-là
        ///    sont dans « Paiement refusé ») ;
        ///  - sans_enfant — aucun enfant (non archivé) ;
        ///  - paiement_refuse — un abonnement non résilié marqué impayé (`impaye_depuis`) ;
        ///  - inactifs — au moins un enfant déjà venu, et aucun venu depuis 14 jours. Un enfant jamais venu ne compte pas
        ///    ici : c'est « essai pas encore commencé ».
        /// </summary>
        private IQueryable<Entities.Parent> FiltrerGroupe(
            IQueryable<Entities.Parent> requete, string segment, DateTime maintenantUtc)
        {
            if (SegmentDiffusion.CodeFormule(segment) is { } code)
            {
                return requete.Where(p => p.Abonnements.Any(a =>
                    a.Statut != StatutAbonnement.Resilie && !a.Offre!.EstEssai && a.Offre.Code == code));
            }

            var seuilInactif = maintenantUtc.AddDays(-SegmentDiffusion.JoursInactifs);

            // UN ESSAI FINI (04/12/2026) : clos, date de fin passée, ou minutes épuisées sur la période. La même règle
            // pour « Essai terminé » (il en faut un) et « Essai entamé » (il n'en faut aucun) : les deux groupes ne se
            // recouvrent jamais (demande de Min's, parent 52 à 30/30 min).
            Expression<Func<Entities.Abonnement, bool>> essaiFini = a => a.Offre!.EstEssai
                && (a.Statut == StatutAbonnement.Resilie
                    || (a.DateFin != null && a.DateFin <= maintenantUtc)
                    || a.Consommations.Where(c => c.PeriodeDebut == a.PeriodeDebut).Sum(c => c.SecondesConsommees)
                       >= 60 * (_context.ForfaitsAbonnement.Where(f => f.AbonnementId == a.Id)
                                   .Select(f => (int?)f.MinutesAllouees).FirstOrDefault()
                                ?? a.Offre.MinutesPotMensuel));

            return segment switch
            {
                SegmentDiffusion.Essai => requete.Where(p =>
                    p.Abonnements.Any(a => a.Offre!.EstEssai && a.Statut != StatutAbonnement.Resilie)
                    && !p.Abonnements.Any(a => a.Statut != StatutAbonnement.Resilie && !a.Offre!.EstEssai)),
                SegmentDiffusion.EssaiNonCommence => requete.Where(p =>
                    !p.Abonnements.Any(a => a.Statut != StatutAbonnement.Resilie && !a.Offre!.EstEssai)
                    && !p.Abonnements.Any(a => a.Consommations.Any(c => c.SecondesConsommees > 0))),
                SegmentDiffusion.EssaiEntame => requete.Where(p =>
                    p.Abonnements.Any(a => a.Offre!.EstEssai && a.Statut != StatutAbonnement.Resilie)
                    && !p.Abonnements.Any(a => a.Statut != StatutAbonnement.Resilie && !a.Offre!.EstEssai)
                    && p.Abonnements.Any(a => a.Consommations.Any(c => c.SecondesConsommees > 0))
                    && !p.Abonnements.AsQueryable().Any(essaiFini)),
                SegmentDiffusion.EssaiTermine => requete.Where(p =>
                    p.Abonnements.AsQueryable().Any(essaiFini)
                    && !p.Abonnements.Any(a => a.Statut != StatutAbonnement.Resilie && !a.Offre!.EstEssai)
                    && !p.Abonnements.Any(a => a.ImpayeDepuis != null && a.Statut != StatutAbonnement.Resilie)),
                SegmentDiffusion.SansEnfant => requete.Where(p => !p.Eleves.Any(e => e.ArchiveLe == null)),
                SegmentDiffusion.PaiementRefuse => requete.Where(p =>
                    p.Abonnements.Any(a => a.ImpayeDepuis != null && a.Statut != StatutAbonnement.Resilie)),
                SegmentDiffusion.Inactifs => requete.Where(p =>
                    p.Eleves.Any(e => e.ArchiveLe == null && e.DerniereActivite != null)
                    && !p.Eleves.Any(e => e.ArchiveLe == null && e.DerniereActivite != null && e.DerniereActivite >= seuilInactif)),
                // LES CLASSES À EXAMEN (Min's, 08/12/2026) : au moins un enfant non archivé dans la classe. Lecture
                // seule ; un parent de plusieurs enfants n'est qu'une ligne (l'union se fait sur l'identifiant).
                SegmentDiffusion.ClasseExamen => requete.Where(p => p.Eleves.Any(e => e.ArchiveLe == null
                    && (SegmentDiffusion.Niveaux3e.Contains(e.NiveauScolaire!.Code!)
                        || (e.NiveauScolaire!.Code!.StartsWith(SegmentDiffusion.PrefixePremiere)
                            && e.NiveauScolaire!.Code! != SegmentDiffusion.PremierePro)
                        || e.NiveauScolaire!.Code!.StartsWith(SegmentDiffusion.PrefixeTerminale)))),
                SegmentDiffusion.ClasseExamen3e => requete.Where(p => p.Eleves.Any(e => e.ArchiveLe == null
                    && SegmentDiffusion.Niveaux3e.Contains(e.NiveauScolaire!.Code!))),
                // Sans la 1re pro : pas d'épreuve anticipée (décision du 08/12/2026, diffusion seulement).
                SegmentDiffusion.ClasseExamen1re => requete.Where(p => p.Eleves.Any(e => e.ArchiveLe == null
                    && e.NiveauScolaire!.Code!.StartsWith(SegmentDiffusion.PrefixePremiere)
                    && e.NiveauScolaire!.Code! != SegmentDiffusion.PremierePro)),
                SegmentDiffusion.ClasseExamenTerminale => requete.Where(p => p.Eleves.Any(e => e.ArchiveLe == null
                    && e.NiveauScolaire!.Code!.StartsWith(SegmentDiffusion.PrefixeTerminale))),
                _ => requete.Where(_ => false),
            };
        }

        /// <summary>Les identifiants d'un groupe : assez peu de parents pour réunir les groupes en mémoire.</summary>
        private Task<List<int>> IdsDuGroupe(string mode, string segment, DateTime maintenantUtc, CancellationToken ct) =>
            FiltrerGroupe(BaseDuMode(mode), segment, maintenantUtc).Select(p => p.Id).ToListAsync(ct);

        public async Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesAsync(
            string mode, IReadOnlyCollection<string> segments, DateTime maintenantUtc, CancellationToken ct = default)
        {
            if (segments is null || segments.Count == 0) return await GetDestinatairesAsync(mode, ct);

            // UN PARENT DANS AU MOINS UN GROUPE : l'union des groupes, chacun déjà restreint au mode.
            var ids = new HashSet<int>();
            foreach (var segment in segments) ids.UnionWith(await IdsDuGroupe(mode, segment, maintenantUtc, ct));

            var lignes = await BaseDuMode(mode)
                .Where(p => ids.Contains(p.Id))
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Mail, p.Prenom })
                .ToListAsync(ct);

            // Une même adresse sur deux comptes ne reçoit qu'un courriel, comme la diffusion à tous.
            return lignes
                .GroupBy(p => p.Mail!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new DestinataireAutomatique(g.First().Id, g.Key, g.First().Prenom, null, null))
                .ToList();
        }

        public async Task<HashSet<int>> GetParentsDesGroupesAsync(
            IReadOnlyCollection<string> segments, DateTime maintenantUtc, CancellationToken ct = default)
        {
            var ids = new HashSet<int>();
            foreach (var segment in segments ?? [])
            {
                ids.UnionWith(await IdsDuGroupe(ModeDiffusion.Information, segment, maintenantUtc, ct));
            }

            return ids;
        }

        public async Task<IReadOnlyList<GroupeDiffusion>> GetGroupesDiffusionAsync(
            string mode, DateTime maintenantUtc, CancellationToken ct = default)
        {
            // Les formules payantes proposées aujourd'hui, dans l'ordre des tarifs.
            var formules = await _context.Offres.AsNoTracking()
                .Where(o => o.Active && !o.EstEssai)
                .OrderBy(o => o.Ordre)
                .Select(o => new { o.Code, o.Libelle })
                .ToListAsync(ct);

            var groupes = formules
                .Select(f => (Code: SegmentDiffusion.PrefixeFormule + f.Code, Libelle: $"Formule {f.Libelle ?? f.Code}"))
                .Concat(SegmentDiffusion.Fixes)
                .ToList();

            var resultat = new List<GroupeDiffusion>(groupes.Count);
            foreach (var (code, libelle) in groupes)
            {
                // LE MÊME DÉCOMPTE QUE L'ENVOI : une adresse comptée une fois.
                var nombre = (await GetDestinatairesAsync(mode, [code], maintenantUtc, ct)).Count;
                resultat.Add(new GroupeDiffusion(code, libelle, nombre));
            }

            return resultat;
        }

        public async Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesCibleAsync(
            string cible, string? categorie, DateTime maintenantUtc, CancellationToken ct = default)
        {
            var requete = Joignables(categorie);

            // Une formule payante en cours ; un essai en cours (la date fait foi :
            // un essai expiré reste « Actif » en base tant que personne ne l'a relu).
            requete = cible switch
            {
                CibleEnvoi.Tous => requete,
                CibleEnvoi.Abonnes => requete.Where(p => p.Abonnements.Any(a =>
                    a.Statut == StatutAbonnement.Actif && !a.Offre!.EstEssai)),
                // L'ESSAI N'A PLUS DE DATE DE FIN DEPUIS LE 18/10/2026 (`essai-sans-delai`) : l'ancienne condition
                // `DateFin > maintenant` ne trouvait plus aucun parent en essai, et les comptait « sans formule »
                // (corrigé le 04/12/2026). Un essai ouvert = non résilié.
                CibleEnvoi.Essai => requete.Where(p =>
                    p.Abonnements.Any(a => a.Offre!.EstEssai && a.Statut != StatutAbonnement.Resilie)
                    && !p.Abonnements.Any(a => a.Statut == StatutAbonnement.Actif && !a.Offre!.EstEssai)),
                CibleEnvoi.SansFormule => requete.Where(p =>
                    !p.Abonnements.Any(a => a.Statut == StatutAbonnement.Actif && !a.Offre!.EstEssai)
                    && !p.Abonnements.Any(a => a.Offre!.EstEssai && a.Statut != StatutAbonnement.Resilie)),
                // Les mêmes définitions que les groupes de la diffusion de masse (04/12/2026).
                CibleEnvoi.PaiementRefuse => FiltrerGroupe(requete, SegmentDiffusion.PaiementRefuse, maintenantUtc),
                CibleEnvoi.SansEnfant => FiltrerGroupe(requete, SegmentDiffusion.SansEnfant, maintenantUtc),
                CibleEnvoi.Nouveaux => requete.Where(p => p.DateCreation >= maintenantUtc.AddDays(-CibleEnvoi.JoursNouveaux)),
                CibleEnvoi.Inactifs => requete.Where(p =>
                    p.Eleves.Any(e => e.ArchiveLe == null)
                    && !p.Eleves.Any(e => e.ArchiveLe == null && e.DerniereActivite != null
                                          && e.DerniereActivite >= maintenantUtc.AddDays(-CibleEnvoi.JoursInactifs))),
                _ => requete.Where(_ => false),
            };

            var lignes = await requete
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Mail, p.Prenom })
                .ToListAsync(ct);

            return lignes
                .GroupBy(p => p.Mail!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new DestinataireAutomatique(g.First().Id, g.Key, g.First().Prenom, null, null))
                .ToList();
        }

        public async Task<DestinataireAutomatique?> GetDestinataireParMailAsync(
            string mail, string categorie, CancellationToken ct = default)
        {
            // LE MÊME FILTRE QUE LA DIFFUSION (`Joignables`) : une offre envoyée à un seul parent obéit à la même règle
            // qu'une offre envoyée à tous. Comparaison sans casse ni espaces, comme le dédoublonnage des listes.
            var adresse = mail?.Trim() ?? string.Empty;
            if (adresse.Length == 0) return null;

            var ligne = await Joignables(categorie)
                .Where(p => p.Mail!.Trim().ToLower() == adresse.ToLower())
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Mail, p.Prenom })
                .FirstOrDefaultAsync(ct);

            return ligne is null ? null : new DestinataireAutomatique(ligne.Id, ligne.Mail!.Trim(), ligne.Prenom, null, null);
        }

        public async Task<int?> ReserverAsync(
            string codeModele, int parentId, string? cle, DateTime occurrenceUtc, CancellationToken ct = default)
        {
            var ligne = new EnvoiAutomatique
            {
                CodeModele = codeModele,
                ParentId = parentId,
                Cle = cle,
                Occurrence = occurrenceUtc,
                DateEnvoi = DateTime.UtcNow,
                Statut = StatutEnvoiAutomatique.Reserve,
            };

            _context.EnvoisAutomatiques.Add(ligne);

            try
            {
                await _context.SaveChangesAsync(ct);
                return ligne.Id;
            }
            catch (DbUpdateException)
            {
                // L'index unique a refusé : ce courriel est déjà parti. On
                // détache la ligne, sinon le prochain `SaveChanges` de ce
                // contexte retenterait l'insertion et échouerait à son tour.
                _context.Entry(ligne).State = EntityState.Detached;
                return null;
            }
        }

        public async Task LibererApresEchecAsync(int id, CancellationToken ct = default)
        {
            // Lue puis enregistrée (pas ExecuteUpdate) : le même code tourne sur la base de test en mémoire.
            var ligne = await _context.EnvoisAutomatiques.FirstOrDefaultAsync(e => e.Id == id, ct);
            if (ligne is null) return;

            ligne.Statut = StatutEnvoiAutomatique.Echec;

            // La clé sort de l'index unique (code, clé) : « parent:12|echec:345 », ou plus de clé si elle dépasse 80 car.
            if (ligne.Cle is { } cle)
            {
                var liberee = $"{cle}|echec:{id}";
                ligne.Cle = liberee.Length <= 80 ? liberee : null;
            }

            await _context.SaveChangesAsync(ct);
        }

        public Task MarquerAsync(int id, string statut, CancellationToken ct = default) =>
            _context.EnvoisAutomatiques
                .Where(e => e.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Statut, statut), ct);

        /// <summary>
        /// Pour les offres (catégorie commerciale), « désabonné » veut dire « n'a pas de consentement en vigueur » : un
        /// parent qui n'a jamais coché la case ne reçoit rien, exactement comme celui qui s'est désinscrit — y compris par
        /// l'ancien code pendant un retour arrière (`ConsentEnVigueur`, la même règle que l'envoi).
        /// </summary>
        public async Task<bool> EstDesabonneAsync(int parentId, string categorie, CancellationToken ct = default) =>
            CategorieDesabonnement.EstCommerciale(categorie)
                ? !await _context.Parents.Where(p => p.Id == parentId).AnyAsync(ConsentEnVigueur(categorie), ct)
                : await _context.DesabonnementsMail.AnyAsync(d => d.ParentId == parentId && d.Categorie == categorie, ct);

        public async Task<bool> DesabonnerAsync(int parentId, string categorie, string source, CancellationToken ct = default)
        {
            // LE RETRAIT DU CONSENTEMENT, EFFET IMMÉDIAT (19/11/2026) : la date du retrait est la preuve. Aucune ligne de
            // désabonnement n'est écrite pour les offres : le consentement suffit, et une ligne survivrait à un nouvel
            // accord. Rien ne change pour qui n'avait pas consenti (pas de fausse date de retrait).
            if (CategorieDesabonnement.EstCommerciale(categorie))
            {
                // Déjà désinscrit pendant un retour arrière : ce retrait-là entre au journal, à sa date. Ce clic-ci ne
                // retire rien — le parent ne recevait déjà plus d'offres —, il n'ouvre donc aucun droit d'annulation.
                if (await ConsentementOffres.InscrireRetraitDuRetourArriereAsync(_context, parentId, ct)) return false;

                return await ConsentementOffres.ChangerAsync(_context, parentId, false, source, DateTime.UtcNow, ct);
            }

            if (await EstDesabonneAsync(parentId, categorie, ct)) return false;

            // Un lien qui désigne un compte supprimé depuis : rien à faire.
            if (!await _context.Parents.AnyAsync(p => p.Id == parentId, ct)) return false;

            var ligne = new DesabonnementMail
            {
                ParentId = parentId,
                Categorie = categorie,
                DateCreation = DateTime.UtcNow,
            };

            _context.DesabonnementsMail.Add(ligne);

            try
            {
                await _context.SaveChangesAsync(ct);
                return true;
            }
            catch (DbUpdateException)
            {
                // Deux clics simultanés : l'autre a gagné, le résultat est le même.
                _context.Entry(ligne).State = EntityState.Detached;
                return false;
            }
        }

        /// <summary>
        /// Pour les offres, se réabonner c'est CONSENTIR : un geste du parent lui-même (l'interrupteur de son espace, ou
        /// le bouton « me réabonner » juste après une désinscription, avec le jeton d'annulation), daté, avec sa source.
        /// Un consentement déjà en vigueur garde sa date d'origine ; la date d'un retrait passé reste, c'est l'historique.
        /// </summary>
        public async Task ReabonnerAsync(int parentId, string categorie, string source, CancellationToken ct = default)
        {
            // POUR LES OFFRES, L'ACCORD D'ABORD : `ConsentementOffres` inscrit au passage, à sa date, une désinscription faite
            // pendant un retour arrière (il la lit dans `DesabonnementMail`), puis le nouvel accord, daté, avec sa source.
            if (CategorieDesabonnement.EstCommerciale(categorie))
            {
                await ConsentementOffres.ChangerAsync(_context, parentId, true, source, DateTime.UtcNow, ct);
            }

            // Puis le ménage : pour les offres, il efface une éventuelle ligne d'avant le 19/11/2026 (désabonnement des
            // « annonces ») ou du retour arrière, désormais inscrite au journal.
            await _context.DesabonnementsMail
                .Where(d => d.ParentId == parentId && d.Categorie == categorie)
                .ExecuteDeleteAsync(ct);
        }
    }
}
