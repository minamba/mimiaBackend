using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Domain.Repositories
{
    /// <summary>LES ANNALES (29/11/2026) — voir <see cref="Annales"/>.</summary>
    public interface IAnnaleRepository
    {
        Task<AnnaleCampagne?> GetCampagneAsync(int annee, CancellationToken ct = default);

        Task<IReadOnlyList<AnnaleCampagne>> GetCampagnesAsync(CancellationToken ct = default);

        /// <summary>Crée ou met à jour la campagne d'une année.</summary>
        Task EnregistrerCampagneAsync(AnnaleCampagne campagne, CancellationToken ct = default);

        /// <summary>Tous les sujets, avec leurs documents, les plus récents d'abord.</summary>
        Task<IReadOnlyList<AnnaleSujet>> GetSujetsAsync(CancellationToken ct = default);

        Task<AnnaleSujet?> GetSujetAsync(int id, CancellationToken ct = default);

        /// <summary>
        /// Ajoute le sujet d'une épreuve pour une année. Un sujet NON VALIDÉ de la même épreuve et de la même année est
        /// remplacé (nouveau téléchargement, dépôt manuel) ; un sujet validé, jamais. Rend le sujet créé (null si un
        /// sujet validé est déjà là) et les chemins des PDF remplacés, à effacer du disque.
        /// </summary>
        Task<(AnnaleSujet? Sujet, IReadOnlyList<string> CheminsRemplaces)> AjouterSujetAsync(
            AnnaleSujet sujet, CancellationToken ct = default);

        /// <summary>Écrit la fiche (ou l'erreur) d'un sujet et son statut.</summary>
        Task EnregistrerFicheAsync(int id, string? fiche, string statut, string? erreur, CancellationToken ct = default);

        /// <summary>
        /// Valide la fiche, et EFFACE de la base les sujets des années précédentes de la même épreuve (même clé). Rend
        /// les chemins de leurs PDF, à effacer du disque. Null si le sujet n'existe pas ou n'a pas de fiche.
        /// </summary>
        Task<IReadOnlyList<string>?> ValiderAsync(int id, DateTime maintenant, CancellationToken ct = default);

        /// <summary>Supprime un sujet et ses documents. Rend les chemins à effacer du disque, null s'il n'existe pas.</summary>
        Task<IReadOnlyList<string>?> SupprimerAsync(int id, CancellationToken ct = default);

        /// <summary>Les épreuves que préparent les sujets de cette année : celles de la session suivante, sinon de la dernière semée.</summary>
        Task<IReadOnlyList<EpreuvePourAnnale>> GetEpreuvesAsync(int annee, CancellationToken ct = default);

        /// <summary>La fiche validée la plus récente de cette épreuve (par sa clé stable), ou null.</summary>
        Task<FicheAnnale?> GetFicheValideeAsync(string epreuveCode, CancellationToken ct = default);

        /// <summary>
        /// Vrai si ce contrôle est le contrôle caché d'une matière d'EXAMEN BLANC de cet élève, et que son professeur
        /// l'y a déclaré PRÊT (Camara, 29/11/2026 : les exercices type, c'est pour le brevet blanc).
        /// </summary>
        Task<bool> EstControleDExamenBlancPretAsync(int eleveId, int controleId, CancellationToken ct = default);

        /// <summary>Vrai si le professeur a déclaré l'élève PRÊT pour cette épreuve officielle dans cette matière.</summary>
        Task<bool> EstEpreuvePreteAsync(int eleveId, string epreuveCode, int matiereId, CancellationToken ct = default);
    }
}
