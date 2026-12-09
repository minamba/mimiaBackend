using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Dal.Repositories
{
    /// <summary>Codes promo et parrainage — Camara, le 05/12/2026.</summary>
    public class CodesPromoRepository : ICodesPromoRepository
    {
        private readonly SchoolWebAppDatabaseContext _context;

        public CodesPromoRepository(SchoolWebAppDatabaseContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        /// <summary>« bienvenue 10 » → « BIENVENUE10 » : la casse et les espaces ne comptent pas.</summary>
        public static string Normaliser(string? code) =>
            new string((code ?? string.Empty).Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

        // ---- Codes promo -------------------------------------------------

        public async Task<IReadOnlyList<CodePromoInfo>> ListerAsync(CancellationToken ct = default)
        {
            var codes = await _context.CodesPromo.AsNoTracking()
                .OrderByDescending(c => c.DateCreation)
                .Select(c => new { Code = c, Utilisations = c.Utilisations.Count })
                .ToListAsync(ct);

            var ids = codes.Where(c => c.Code.ParentId != null).Select(c => c.Code.ParentId!.Value).Distinct().ToList();
            var parents = await _context.Parents.AsNoTracking()
                .Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.Prenom, p.Nom, p.Mail })
                .ToDictionaryAsync(p => p.Id, ct);

            return codes.Select(c =>
            {
                var info = VersInfo(c.Code, c.Utilisations);
                if (c.Code.ParentId is int id && parents.TryGetValue(id, out var p))
                    info.ParentLibelle = $"{p.Prenom} {p.Nom} ({p.Mail})".Trim();
                return info;
            }).ToList();
        }

        public async Task<CodePromoInfo?> TrouverAsync(string code, CancellationToken ct = default)
        {
            var normalise = Normaliser(code);
            if (normalise.Length == 0) return null;

            var trouve = await _context.CodesPromo.AsNoTracking().FirstOrDefaultAsync(c => c.Code == normalise, ct);
            return trouve is null ? null : VersInfo(trouve, 0);
        }

        public async Task<CodePromoInfo?> GetAsync(int id, CancellationToken ct = default)
        {
            var trouve = await _context.CodesPromo.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
            return trouve is null ? null : VersInfo(trouve, 0);
        }

        public async Task<CodePromoInfo?> EnregistrerAsync(CodePromoInfo code, CancellationToken ct = default)
        {
            var normalise = Normaliser(code.Code);

            if (await _context.CodesPromo.AnyAsync(c => c.Code == normalise && c.Id != code.Id, ct)) return null;

            var ligne = code.Id > 0 ? await _context.CodesPromo.FirstOrDefaultAsync(c => c.Id == code.Id, ct) : null;
            if (code.Id > 0 && ligne is null) return null;

            if (ligne is null)
            {
                ligne = new CodePromo { DateCreation = DateTime.UtcNow };
                _context.CodesPromo.Add(ligne);
            }

            ligne.Code = normalise;
            ligne.Pourcentage = code.Pourcentage;
            ligne.Duree = code.Duree;
            ligne.DureeMois = code.Duree == DureeCodePromo.PlusieursMois ? code.DureeMois : null;
            ligne.ExpireLe = code.ExpireLe;
            ligne.Portee = code.Portee;
            ligne.Formules = code.Portee == PorteeCodePromo.Formules
                ? string.Join(',', code.Formules.Select(f => f.Trim().ToUpperInvariant()).Where(f => f.Length > 0).Distinct())
                : null;
            ligne.ParentId = code.Portee == PorteeCodePromo.Parent ? code.ParentId : null;
            ligne.Actif = code.Actif;

            await _context.SaveChangesAsync(ct);
            return VersInfo(ligne, await _context.UtilisationsCodesPromo.CountAsync(u => u.CodePromoId == ligne.Id, ct));
        }

        public async Task<bool> SupprimerAsync(int id, CancellationToken ct = default)
        {
            var ligne = await _context.CodesPromo.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (ligne is null) return false;
            _context.CodesPromo.Remove(ligne);
            await _context.SaveChangesAsync(ct);
            return true;
        }

        public Task<bool> DejaUtiliseAsync(int codePromoId, int parentId, CancellationToken ct = default) =>
            _context.UtilisationsCodesPromo.AnyAsync(u => u.CodePromoId == codePromoId && u.ParentId == parentId, ct);

        public Task<bool> EstEnEssaiAsync(int parentId, CancellationToken ct = default) =>
            _context.Parents.AsNoTracking().AnyAsync(p => p.Id == parentId
                && p.Abonnements.Any(a => a.Offre!.EstEssai && a.Statut != StatutAbonnement.Resilie)
                && !p.Abonnements.Any(a => a.Statut != StatutAbonnement.Resilie && !a.Offre!.EstEssai), ct);

        public async Task<bool> InscrireUtilisationAsync(int codePromoId, int parentId, CancellationToken ct = default)
        {
            if (await DejaUtiliseAsync(codePromoId, parentId, ct)) return false;
            if (!await _context.CodesPromo.AnyAsync(c => c.Id == codePromoId, ct)) return false;

            var ligne = new UtilisationCodePromo
            {
                CodePromoId = codePromoId,
                ParentId = parentId,
                DateUtilisation = DateTime.UtcNow,
            };
            _context.UtilisationsCodesPromo.Add(ligne);

            try
            {
                await _context.SaveChangesAsync(ct);
                return true;
            }
            catch (DbUpdateException)
            {
                // L'index unique a gagné une course avec un rejeu du webhook : déjà inscrite.
                _context.Entry(ligne).State = EntityState.Detached;
                return false;
            }
        }

        private static CodePromoInfo VersInfo(CodePromo c, int utilisations) => new()
        {
            Id = c.Id,
            Code = c.Code,
            Pourcentage = c.Pourcentage,
            Duree = c.Duree,
            DureeMois = c.DureeMois,
            ExpireLe = c.ExpireLe,
            Portee = c.Portee,
            Formules = string.IsNullOrWhiteSpace(c.Formules)
                ? []
                : c.Formules.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            ParentId = c.ParentId,
            Actif = c.Actif,
            DateCreation = c.DateCreation,
            Utilisations = utilisations,
        };

        // ---- Parrainage --------------------------------------------------

        /// <summary>Sans 0/O ni 1/I/L : un code se dicte au téléphone.</summary>
        private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

        /// <summary>« Élodie » → « ELODIE » ; rien d'utilisable → « MIMIA ».</summary>
        public static string RacineDuCode(string? prenom)
        {
            var sansAccents = new StringBuilder();
            foreach (var c in (prenom ?? string.Empty).Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                var maj = char.ToUpperInvariant(c);
                if (maj is >= 'A' and <= 'Z') sansAccents.Append(maj);
                if (sansAccents.Length == 8) break;
            }

            return sansAccents.Length >= 2 ? sansAccents.ToString() : "MIMIA";
        }

        public async Task<string> CodeDeParrainageAsync(int parentId, string prenom, CancellationToken ct = default)
        {
            var existant = await _context.CodesParrainage.AsNoTracking()
                .Where(c => c.ParentId == parentId).Select(c => c.Code).FirstOrDefaultAsync(ct);
            if (existant is not null) return existant;

            var racine = RacineDuCode(prenom);

            for (var essai = 0; essai < 10; essai++)
            {
                var suffixe = new string(Enumerable.Range(0, 4)
                    .Select(_ => Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]).ToArray());
                var code = $"{racine}-{suffixe}";

                // Un code promo du même nom rendrait la saisie ambiguë.
                if (await _context.CodesParrainage.AnyAsync(c => c.Code == code, ct)
                    || await _context.CodesPromo.AnyAsync(c => c.Code == code, ct)) continue;

                var ligne = new CodeParrainage { ParentId = parentId, Code = code, DateCreation = DateTime.UtcNow };
                _context.CodesParrainage.Add(ligne);

                try
                {
                    await _context.SaveChangesAsync(ct);
                    return code;
                }
                catch (DbUpdateException)
                {
                    _context.Entry(ligne).State = EntityState.Detached;

                    // Deux onglets ouverts en même temps : l'autre a créé le code, on le relit.
                    var cree = await _context.CodesParrainage.AsNoTracking()
                        .Where(c => c.ParentId == parentId).Select(c => c.Code).FirstOrDefaultAsync(ct);
                    if (cree is not null) return cree;
                }
            }

            throw new InvalidOperationException("Impossible de créer un code de parrainage unique.");
        }

        public Task<string?> CodeDeParrainageExistantAsync(int parentId, CancellationToken ct = default) =>
            _context.CodesParrainage.AsNoTracking()
                .Where(c => c.ParentId == parentId).Select(c => (string?)c.Code).FirstOrDefaultAsync(ct);

        public async Task<int?> ParrainDuCodeAsync(string code, CancellationToken ct = default)
        {
            var normalise = Normaliser(code);
            if (normalise.Length == 0) return null;

            return await _context.CodesParrainage.AsNoTracking()
                .Where(c => c.Code == normalise).Select(c => (int?)c.ParentId).FirstOrDefaultAsync(ct);
        }

        public Task<bool> EstUnCodeDeParrainageAsync(string code, CancellationToken ct = default)
        {
            var normalise = Normaliser(code);
            return _context.CodesParrainage.AnyAsync(c => c.Code == normalise, ct);
        }

        public Task<bool> EstDejaParraineAsync(int filleulId, CancellationToken ct = default) =>
            _context.Parrainages.AnyAsync(p => p.FilleulId == filleulId, ct);

        public async Task<ParrainageInfo?> CreerParrainageAsync(
            int parrainId, int filleulId, int pourcentageFilleul, int pourcentageParrain, DateTime maintenant,
            CancellationToken ct = default)
        {
            if (parrainId == filleulId || await EstDejaParraineAsync(filleulId, ct)) return null;

            var ligne = new Parrainage
            {
                ParrainId = parrainId,
                FilleulId = filleulId,
                PourcentageFilleul = pourcentageFilleul,
                PourcentageParrain = pourcentageParrain,
                ReductionRestante = Math.Max(0, pourcentageParrain),
                DateRecompense = maintenant,
            };
            _context.Parrainages.Add(ligne);

            try
            {
                await _context.SaveChangesAsync(ct);
                return VersInfo(ligne);
            }
            catch (DbUpdateException)
            {
                // Le rejeu du webhook a perdu la course contre l'index unique du filleul.
                _context.Entry(ligne).State = EntityState.Detached;
                return null;
            }
        }

        public async Task<IReadOnlyList<ParrainageInfo>> ReductionsEnAttenteAsync(int parrainId, CancellationToken ct = default) =>
            (await _context.Parrainages.AsNoTracking()
                .Where(p => p.ParrainId == parrainId && p.ReductionRestante > 0)
                .OrderBy(p => p.DateRecompense).ThenBy(p => p.Id)
                .ToListAsync(ct))
            .Select(VersInfo).ToList();

        public async Task ConsommerAsync(int parrainId, int pourcentage, CancellationToken ct = default)
        {
            if (pourcentage <= 0) return;

            var lignes = await _context.Parrainages
                .Where(p => p.ParrainId == parrainId && p.ReductionRestante > 0)
                .OrderBy(p => p.DateRecompense).ThenBy(p => p.Id)
                .ToListAsync(ct);

            var reste = pourcentage;
            foreach (var ligne in lignes)
            {
                if (reste <= 0) break;
                var pris = Math.Min(reste, ligne.ReductionRestante);
                ligne.ReductionRestante -= pris;
                reste -= pris;
            }

            await _context.SaveChangesAsync(ct);
        }

        public async Task<int> RendreAsync(int parrainId, int points, CancellationToken ct = default)
        {
            if (points <= 0) return 0;

            var lignes = await _context.Parrainages
                .Where(p => p.ParrainId == parrainId && p.ReductionRestante < p.PourcentageParrain)
                .OrderByDescending(p => p.DateRecompense).ThenByDescending(p => p.Id)
                .ToListAsync(ct);

            var reste = points;
            foreach (var ligne in lignes)
            {
                if (reste <= 0) break;
                var rendu = Math.Min(reste, ligne.PourcentageParrain - ligne.ReductionRestante);
                ligne.ReductionRestante += rendu;
                reste -= rendu;
            }

            await _context.SaveChangesAsync(ct);
            return reste;
        }

        public async Task<IReadOnlyList<ParrainageInfo>> ParrainagesDuParrainAsync(int parrainId, CancellationToken ct = default) =>
            (await _context.Parrainages.AsNoTracking()
                .Where(p => p.ParrainId == parrainId)
                .OrderByDescending(p => p.DateRecompense)
                .ToListAsync(ct))
            .Select(VersInfo).ToList();

        public async Task<IReadOnlyList<ParrainageInfo>> TousLesParrainagesAsync(CancellationToken ct = default) =>
            (await _context.Parrainages.AsNoTracking()
                .OrderByDescending(p => p.DateRecompense)
                .Take(500)
                .ToListAsync(ct))
            .Select(VersInfo).ToList();

        private static ParrainageInfo VersInfo(Parrainage p) => new(
            p.Id, p.ParrainId, p.FilleulId, p.PourcentageFilleul, p.PourcentageParrain, p.ReductionRestante,
            p.DateRecompense);
    }
}
