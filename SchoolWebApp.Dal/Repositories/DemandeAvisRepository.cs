using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Dal.Repositories
{
    /// <summary>La fenêtre d'avis montrée d'elle-même au parent (06/12/2026). Voir <see cref="IDemandeAvisRepository"/>.</summary>
    public class DemandeAvisRepository : IDemandeAvisRepository
    {
        private readonly SchoolWebAppDatabaseContext _context;

        public DemandeAvisRepository(SchoolWebAppDatabaseContext context) => _context = context;

        /// <summary>La règle de rythme seule, sans base (testée à part).</summary>
        public static bool RythmePermet(int nombre, DateTime? derniere, bool nePlus, DateTime maintenantUtc) =>
            !nePlus
            && nombre < IDemandeAvisRepository.NombreMax
            && (derniere is null || derniere.Value.AddDays(IDemandeAvisRepository.EcartJours) <= maintenantUtc);

        public async Task<int?> SeancesSiADemanderAsync(int parentId, DateTime maintenantUtc, CancellationToken ct = default)
        {
            if (await _context.AvisClients.AnyAsync(a => a.ParentId == parentId, ct)) return null;

            var demande = await _context.DemandesAvis.AsNoTracking().FirstOrDefaultAsync(d => d.ParentId == parentId, ct);
            if (!RythmePermet(demande?.Nombre ?? 0, demande?.DerniereLe, demande?.NePlusDemander ?? false, maintenantUtc))
                return null;

            // UNE SÉANCE TERMINÉE LAISSE UN RAPPORT : on compte ceux des enfants du parent.
            var seances = await _context.RapportsSeance
                .CountAsync(r => _context.Eleves.Any(e => e.Id == r.EleveId && e.ParentId == parentId), ct);

            return seances >= IDemandeAvisRepository.SeancesMin ? seances : null;
        }

        public async Task NoterAsync(int parentId, DateTime maintenantUtc, CancellationToken ct = default)
        {
            var demande = await LigneAsync(parentId, ct);
            demande.Nombre++;
            demande.DerniereLe = maintenantUtc;
            await _context.SaveChangesAsync(ct);
        }

        public async Task ArreterAsync(int parentId, DateTime maintenantUtc, CancellationToken ct = default)
        {
            var demande = await LigneAsync(parentId, ct);
            demande.NePlusDemander = true;
            if (demande.Nombre == 0) demande.DerniereLe = maintenantUtc;
            await _context.SaveChangesAsync(ct);
        }

        private async Task<DemandeAvis> LigneAsync(int parentId, CancellationToken ct)
        {
            var demande = await _context.DemandesAvis.FirstOrDefaultAsync(d => d.ParentId == parentId, ct);
            if (demande is not null) return demande;

            demande = new DemandeAvis { ParentId = parentId };
            _context.DemandesAvis.Add(demande);
            return demande;
        }
    }
}
