namespace SchoolWebApp.Domain.Repositories
{
    /// <summary>
    /// LA FENÊTRE D'AVIS MONTRÉE D'ELLE-MÊME AU PARENT — Camara, le 06/12/2026. Les règles :
    ///  - jamais à un parent qui a déjà laissé un avis, ni à celui qui a demandé qu'on arrête ;
    ///  - seulement après au moins <see cref="SeancesMin"/> séances terminées de ses enfants (du recul) ;
    ///  - <see cref="NombreMax"/> fois au plus, espacées d'au moins <see cref="EcartJours"/> jours.
    /// </summary>
    public interface IDemandeAvisRepository
    {
        public const int SeancesMin = 3;
        public const int NombreMax = 3;
        public const int EcartJours = 10;

        /// <summary>Le nombre de séances terminées si la fenêtre doit s'ouvrir maintenant ; null sinon.</summary>
        Task<int?> SeancesSiADemanderAsync(int parentId, DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>La fenêtre vient de s'ouvrir : une demande de plus.</summary>
        Task NoterAsync(int parentId, DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>« Ne plus me demander ».</summary>
        Task ArreterAsync(int parentId, DateTime maintenantUtc, CancellationToken ct = default);
    }
}
