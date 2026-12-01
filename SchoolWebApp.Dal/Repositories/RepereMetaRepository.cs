using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Repositories;
using M = SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Dal.Repositories
{
    /// <summary>LES REPÈRES PUBLICITAIRES DES PARENTS (01/12/2026) — voir <see cref="M.ConversionsMeta"/>.</summary>
    public class RepereMetaRepository : IRepereMetaRepository
    {
        private readonly SchoolWebAppDatabaseContext _context;

        public RepereMetaRepository(SchoolWebAppDatabaseContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task EnregistrerAsync(int parentId, string fbp, string? fbc, string navigateur, CancellationToken ct = default)
        {
            var ligne = await _context.ReperesMeta.FirstOrDefaultAsync(r => r.ParentId == parentId, ct);
            if (ligne is null)
            {
                ligne = new RepereMetaParent { ParentId = parentId };
                _context.ReperesMeta.Add(ligne);
            }

            ligne.Fbp = fbp;
            // Un nouveau navigateur sans clic publicitaire ne garde pas le clic d'un autre.
            ligne.Fbc = string.IsNullOrWhiteSpace(fbc) ? null : fbc;
            ligne.Navigateur = navigateur;
            ligne.ReleveLe = DateTime.UtcNow;

            await _context.SaveChangesAsync(ct);
        }

        public async Task<M.RepereMeta?> GetAsync(int parentId, CancellationToken ct = default)
        {
            var r = await _context.ReperesMeta.AsNoTracking().FirstOrDefaultAsync(x => x.ParentId == parentId, ct);
            return r is null ? null : new M.RepereMeta(r.ParentId, r.Fbp, r.Fbc, r.Navigateur, r.ReleveLe, r.EssaiEnvoyeLe);
        }

        public async Task MarquerEssaiEnvoyeAsync(int parentId, CancellationToken ct = default)
        {
            var ligne = await _context.ReperesMeta.FirstOrDefaultAsync(r => r.ParentId == parentId, ct);
            if (ligne is null) return;
            ligne.EssaiEnvoyeLe = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);
        }

        public async Task SupprimerAsync(int parentId, CancellationToken ct = default)
        {
            var ligne = await _context.ReperesMeta.FirstOrDefaultAsync(r => r.ParentId == parentId, ct);
            if (ligne is null) return;
            _context.ReperesMeta.Remove(ligne);
            await _context.SaveChangesAsync(ct);
        }

        public async Task<int> PurgerAsync(DateTime releveAvantUtc, CancellationToken ct = default)
        {
            var anciens = await _context.ReperesMeta.Where(r => r.ReleveLe < releveAvantUtc).ToListAsync(ct);
            if (anciens.Count == 0) return 0;
            _context.ReperesMeta.RemoveRange(anciens);
            await _context.SaveChangesAsync(ct);
            return anciens.Count;
        }
    }
}
