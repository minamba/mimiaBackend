using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Repositories;
using M = SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Dal.Repositories
{
    /// <summary>LES ANNALES (29/11/2026) — voir <see cref="M.Annales"/>.</summary>
    public class AnnaleRepository : IAnnaleRepository
    {
        private readonly SchoolWebAppDatabaseContext _context;

        public AnnaleRepository(SchoolWebAppDatabaseContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        // ------------------------------------------------------------------ campagnes

        public async Task<M.AnnaleCampagne?> GetCampagneAsync(int annee, CancellationToken ct = default)
        {
            var c = await _context.AnnalesCampagnes.AsNoTracking().FirstOrDefaultAsync(x => x.Annee == annee, ct);
            return c is null ? null : Projeter(c);
        }

        public async Task<IReadOnlyList<M.AnnaleCampagne>> GetCampagnesAsync(CancellationToken ct = default) =>
            (await _context.AnnalesCampagnes.AsNoTracking().OrderByDescending(x => x.Annee).ToListAsync(ct))
                .Select(Projeter).ToList();

        public async Task EnregistrerCampagneAsync(M.AnnaleCampagne campagne, CancellationToken ct = default)
        {
            var c = await _context.AnnalesCampagnes.FirstOrDefaultAsync(x => x.Annee == campagne.Annee, ct);
            if (c is null)
            {
                c = new AnnaleCampagne { Annee = campagne.Annee };
                _context.AnnalesCampagnes.Add(c);
            }

            c.PageUrl = Couper(campagne.PageUrl, 500);
            c.LienManuel = campagne.LienManuel;
            c.PageTrouveeLe = campagne.PageTrouveeLe;
            c.TraiteeLe = campagne.TraiteeLe;
            c.DerniereTentativeLe = campagne.DerniereTentativeLe;
            c.AlerteTrouveeLe = campagne.AlerteTrouveeLe;
            c.AlerteIntrouvableLe = campagne.AlerteIntrouvableLe;
            c.Erreur = Couper(campagne.Erreur, 1000);
            c.Sujets = campagne.Sujets;

            await _context.SaveChangesAsync(ct);
        }

        // ------------------------------------------------------------------ sujets

        public async Task<IReadOnlyList<M.AnnaleSujet>> GetSujetsAsync(CancellationToken ct = default) =>
            (await _context.AnnalesSujets.AsNoTracking().Include(s => s.Documents)
                .OrderByDescending(s => s.Annee).ThenBy(s => s.EpreuveCode).ToListAsync(ct))
                .Select(Projeter).ToList();

        public async Task<M.AnnaleSujet?> GetSujetAsync(int id, CancellationToken ct = default)
        {
            var s = await _context.AnnalesSujets.AsNoTracking().Include(x => x.Documents).FirstOrDefaultAsync(x => x.Id == id, ct);
            return s is null ? null : Projeter(s);
        }

        public async Task<(M.AnnaleSujet? Sujet, IReadOnlyList<string> CheminsRemplaces)> AjouterSujetAsync(
            M.AnnaleSujet sujet, CancellationToken ct = default)
        {
            var cle = M.Annales.CleStable(sujet.EpreuveCode);

            var memes = await _context.AnnalesSujets.Include(s => s.Documents)
                .Where(s => s.Cle == cle && s.Annee == sujet.Annee)
                .ToListAsync(ct);

            // UN SUJET VALIDÉ NE SE REMPLACE PAS PAR UN TÉLÉCHARGEMENT : l'administrateur l'a relu.
            if (memes.Any(s => s.Statut == M.Annales.Validee)) return (null, []);

            var remplaces = memes.SelectMany(s => s.Documents).Select(d => d.Chemin).ToList();
            _context.AnnalesSujets.RemoveRange(memes);

            var entite = new AnnaleSujet
            {
                Annee = sujet.Annee,
                EpreuveCode = sujet.EpreuveCode.Trim().ToUpperInvariant(),
                Cle = cle,
                Statut = M.Annales.AGenerer,
                Source = Couper(sujet.Source, 500),
                DateCreation = DateTime.UtcNow,
                Documents = sujet.Documents.Take(M.Annales.DocumentsMax).Select(d => new AnnaleDocument
                {
                    Nom = Couper(d.Nom, 200) ?? "sujet.pdf",
                    Url = Couper(d.Url, 500),
                    Chemin = d.Chemin,
                    Taille = d.Taille,
                }).ToList(),
            };

            _context.AnnalesSujets.Add(entite);
            await _context.SaveChangesAsync(ct);

            return (Projeter(entite), remplaces);
        }

        public async Task EnregistrerFicheAsync(int id, string? fiche, string statut, string? erreur, CancellationToken ct = default)
        {
            var s = await _context.AnnalesSujets.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s is null) return;

            if (fiche is not null)
            {
                s.Fiche = fiche.Length <= M.Annales.FicheMax ? fiche : fiche[..M.Annales.FicheMax];
                s.FicheLe = DateTime.UtcNow;
            }

            // Une fiche modifiée après validation redevient « à valider » seulement si on le demande (statut passé).
            s.Statut = statut;
            s.Erreur = Couper(erreur, 1000);
            if (statut != M.Annales.Validee) s.ValideLe = null;

            await _context.SaveChangesAsync(ct);
        }

        public async Task<IReadOnlyList<string>?> ValiderAsync(int id, DateTime maintenant, CancellationToken ct = default)
        {
            var s = await _context.AnnalesSujets.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s is null || string.IsNullOrWhiteSpace(s.Fiche)) return null;

            s.Statut = M.Annales.Validee;
            s.ValideLe = maintenant;
            s.Erreur = null;

            // LES ANNÉES PRÉCÉDENTES DE CETTE ÉPREUVE PARTENT (Camara, 29/11/2026) : de la base ici, du disque par l'appelant.
            var anciens = await _context.AnnalesSujets.Include(x => x.Documents)
                .Where(x => x.Cle == s.Cle && x.Annee < s.Annee)
                .ToListAsync(ct);

            var chemins = anciens.SelectMany(x => x.Documents).Select(d => d.Chemin).ToList();
            _context.AnnalesSujets.RemoveRange(anciens);

            await _context.SaveChangesAsync(ct);
            return chemins;
        }

        public async Task<IReadOnlyList<string>?> SupprimerAsync(int id, CancellationToken ct = default)
        {
            var s = await _context.AnnalesSujets.Include(x => x.Documents).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s is null) return null;

            var chemins = s.Documents.Select(d => d.Chemin).ToList();
            _context.AnnalesSujets.Remove(s);
            await _context.SaveChangesAsync(ct);
            return chemins;
        }

        // ------------------------------------------------------------------ épreuves et séance

        public async Task<IReadOnlyList<M.EpreuvePourAnnale>> GetEpreuvesAsync(int annee, CancellationToken ct = default)
        {
            var sessions = await _context.Examens.AsNoTracking().Where(e => e.Actif)
                .Select(e => e.Session).Distinct().ToListAsync(ct);
            if (sessions.Count == 0) return [];

            // Les sujets de juin 2026 préparent les épreuves de juin 2027 ; si celles-ci ne sont pas encore semées,
            // ceux de la dernière session connue.
            var session = sessions.Contains(annee + 1) ? annee + 1 : sessions.Max();

            return await _context.EpreuvesExamens.AsNoTracking()
                .Where(p => p.Examen != null && p.Examen.Actif && p.Examen.Session == session)
                .OrderBy(p => p.Examen!.Libelle).ThenBy(p => p.Ordre)
                .Select(p => new M.EpreuvePourAnnale(
                    p.Code, p.Libelle, p.Examen!.Libelle, p.Examen.Session, p.Description, p.Remarque, p.Examen.Code))
                .ToListAsync(ct);
        }

        public async Task<M.FicheAnnale?> GetFicheValideeAsync(string epreuveCode, CancellationToken ct = default)
        {
            var cle = M.Annales.CleStable(epreuveCode);
            return await _context.AnnalesSujets.AsNoTracking()
                .Where(s => s.Cle == cle && s.Statut == M.Annales.Validee && s.Fiche != null)
                .OrderByDescending(s => s.Annee)
                .Select(s => new M.FicheAnnale(s.Id, s.Annee, s.EpreuveCode, s.Fiche!))
                .FirstOrDefaultAsync(ct);
        }

        public async Task<bool> EstControleDExamenBlancPretAsync(int eleveId, int controleId, CancellationToken ct = default) =>
            await _context.ControlesScolaires.AsNoTracking()
                .AnyAsync(c => c.Id == controleId && c.EleveId == eleveId
                    && c.PretVerdict == M.PretControle.VerdictPret
                    && _context.ExamensBlancsMatieres.Any(m => m.ControleId == controleId), ct);

        public async Task<bool> EstEpreuvePreteAsync(int eleveId, string epreuveCode, int matiereId, CancellationToken ct = default) =>
            await _context.PreparationsEpreuves.AsNoTracking()
                .AnyAsync(p => p.EleveId == eleveId && p.MatiereId == matiereId
                    && p.Epreuve != null && p.Epreuve.Code == epreuveCode
                    && p.PretVerdict == M.PretControle.VerdictPret, ct);

        // ------------------------------------------------------------------ projections

        private static M.AnnaleCampagne Projeter(AnnaleCampagne c) => new()
        {
            Annee = c.Annee,
            PageUrl = c.PageUrl,
            LienManuel = c.LienManuel,
            PageTrouveeLe = c.PageTrouveeLe,
            TraiteeLe = c.TraiteeLe,
            DerniereTentativeLe = c.DerniereTentativeLe,
            AlerteTrouveeLe = c.AlerteTrouveeLe,
            AlerteIntrouvableLe = c.AlerteIntrouvableLe,
            Erreur = c.Erreur,
            Sujets = c.Sujets,
        };

        private static M.AnnaleSujet Projeter(AnnaleSujet s) => new()
        {
            Id = s.Id,
            Annee = s.Annee,
            EpreuveCode = s.EpreuveCode,
            Cle = s.Cle,
            Statut = s.Statut,
            Fiche = s.Fiche,
            Erreur = s.Erreur,
            Source = s.Source,
            DateCreation = s.DateCreation,
            FicheLe = s.FicheLe,
            ValideLe = s.ValideLe,
            Documents = s.Documents.OrderBy(d => d.Id).Select(d => new M.AnnaleDocument
            {
                Id = d.Id,
                SujetId = d.SujetId,
                Nom = d.Nom,
                Url = d.Url,
                Chemin = d.Chemin,
                Taille = d.Taille,
            }).ToList(),
        };

        private static string? Couper(string? texte, int max) =>
            texte is null ? null : texte.Length <= max ? texte : texte[..max];
    }
}
