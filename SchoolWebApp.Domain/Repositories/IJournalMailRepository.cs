namespace SchoolWebApp.Domain.Repositories
{
    /// <summary>Une ligne de l'historique des courriels envoyés (06/12/2026).</summary>
    public record LigneJournalMail(
        long Id, DateTime DateEnvoi, string Destinataire, int? ParentId, string? ParentPrenom, string? ParentNom,
        string Sujet, string Gabarit, bool EnCopie);

    /// <summary>
    /// L'HISTORIQUE DES COURRIELS ENVOYÉS — Camara, le 06/12/2026. Écrit par l'enveloppe du service d'envoi
    /// (<c>ServiceEmailJournal</c>), lu par l'onglet « Historique des mails » de l'administration.
    /// </summary>
    public interface IJournalMailRepository
    {
        Task NoterAsync(
            DateTime dateEnvoi, string destinataire, string sujet, string gabarit, bool enCopie, string? html,
            CancellationToken ct = default);

        /// <summary>Les plus récents d'abord, au plus <paramref name="limite"/>. Recherche : nom, prénom ou adresse.</summary>
        Task<(IReadOnlyList<LigneJournalMail> Lignes, int Total)> ListerAsync(
            string? recherche, DateTime? duUtc, DateTime? auUtc, int limite, CancellationToken ct = default);

        /// <summary>Le HTML tel qu'il est parti, ou null.</summary>
        Task<string?> ContenuAsync(long id, CancellationToken ct = default);

        Task<bool> SupprimerAsync(long id, CancellationToken ct = default);

        /// <summary>Tout l'historique ; rend le nombre de lignes effacées.</summary>
        Task<int> ToutSupprimerAsync(CancellationToken ct = default);
    }
}
