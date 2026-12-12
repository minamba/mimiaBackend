using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Domain.Repositories
{
    /// <summary>
    /// Les modèles de courriel — diffusions enregistrées et courriels
    /// automatiques.
    ///
    /// LES LISTES NE RAMÈNENT NI TEXTE NI OCTETS. Seuls `GetPiecesAsync` et
    /// `GetPieceAsync` lisent les fichiers, au moment d'envoyer ou de servir
    /// une pièce.
    /// </summary>
    public interface IModeleMailRepository
    {
        /// <summary>
        /// Sort un lot de pièces de la base vers le dossier des templates
        /// (18/10/2026) ; rend le nombre déplacé, 0 quand il n'y a plus rien.
        /// </summary>
        Task<int> DeplacerPiecesVersDisqueAsync(int lot, CancellationToken ct = default);

        /// <summary>Les modèles d'une nature, les plus récemment modifiés d'abord.</summary>
        Task<IReadOnlyList<ModeleMailResume>> GetResumesAsync(string nature, CancellationToken ct = default);

        Task<ModeleMailDetail?> GetDetailAsync(int id, CancellationToken ct = default);

        /// <summary>Toutes les pièces d'un modèle, octets compris, par genre puis rang.</summary>
        Task<IReadOnlyList<PieceModeleMailContenu>> GetPiecesAsync(int id, CancellationToken ct = default);

        Task<PieceModeleMailContenu?> GetPieceAsync(int id, int pieceId, CancellationToken ct = default);

        /// <summary>
        /// Crée un modèle — une diffusion, ou un courriel automatique sans code
        /// (donc sans règle d'envoi) — avec ses pièces, dans l'ordre reçu : la
        /// première image reçue devient `[image:1]`.
        /// </summary>
        Task<ModeleMailDetail> CreerAsync(
            string nature,
            string nom,
            string? description,
            string sujet,
            string titre,
            string texte,
            IReadOnlyList<NouvellePieceMail> images,
            IReadOnlyList<NouvellePieceMail> documents,
            CancellationToken ct = default,
            string? codePromo = null,
            string? theme = null);

        /// <summary>
        /// La sauvegarde automatique : le texte, pas les pièces.
        /// Nul si le modèle n'existe pas ; sinon la nouvelle date de modification.
        /// </summary>
        /// <param name="nom">Nul : inchangé.</param>
        /// <param name="description">Nul : inchangée.</param>
        /// <param name="sujet">Nul : inchangé (appel API qui ne l'envoie pas, 12/12/2026) ; vide : effacé.</param>
        /// <param name="theme">Nul : inchangé ; vide ou « Autres » : groupe « Autres ».</param>
        Task<DateTime?> ModifierContenuAsync(
            int id,
            string? nom,
            string? description,
            string? sujet,
            string? titre,
            string? texte,
            CancellationToken ct = default,
            string? codePromo = null,
            string? theme = null);

        /// <summary>
        /// Ajoute une pièce au rang suivant de son genre. Refusée si le poids
        /// total du modèle dépasserait <paramref name="poidsMax"/>.
        /// </summary>
        Task<ResultatAjoutPiece> AjouterPieceAsync(
            int id,
            string genre,
            NouvellePieceMail piece,
            int poidsMax,
            CancellationToken ct = default);

        /// <summary>
        /// Retire une pièce, renumérote les suivantes et, pour une image,
        /// réécrit les marqueurs du texte — le tout dans la même transaction.
        /// Rend le modèle à jour, ou nul s'il n'existe pas.
        /// </summary>
        Task<ModeleMailDetail?> RetirerPieceAsync(int id, int pieceId, CancellationToken ct = default);

        /// <summary>
        /// Supprime un modèle et ses pièces. Faux s'il est introuvable, ou s'il
        /// est relié à un envoi (bilans, période d'essai, demandes d'avis) :
        /// ceux-là ne se suppriment pas.
        /// </summary>
        Task<bool> SupprimerAsync(int id, CancellationToken ct = default);

        /// <summary>Note un envoi (date et résultat), pour l'écran.</summary>
        Task NoterEnvoiAsync(int id, DateTime dateUtc, string? resultat, CancellationToken ct = default);

        /// <summary>Note un résultat sans envoi — « envoi manqué », par exemple.</summary>
        Task NoterResultatAsync(int id, string resultat, CancellationToken ct = default);

        // ------------------------------------------------- courriels automatiques

        /// <summary>Un courriel automatique par son code, ou nul s'il n'a pas été semé.</summary>
        Task<ModeleMailDetail?> GetParCodeAsync(string code, CancellationToken ct = default);

        /// <summary>
        /// ADOPTE UN TEMPLATE CRÉÉ DEPUIS L'ÉCRAN (07/12/2026) : si aucun courriel ne porte encore <paramref name="code"/>,
        /// le plus récent template sans code dont le texte contient tous les <paramref name="marqueurs"/> reçoit ce code,
        /// passe dans « Automatique », sans programmation ni case Promotion, ALLUMÉ (oui de Min's). Rend son id, ou nul.
        /// </summary>
        Task<int?> AdopterAsync(string code, IReadOnlyCollection<string> marqueurs, CancellationToken ct = default);

        /// <summary>Les courriels automatiques programmés.</summary>
        Task<IReadOnlyList<ModeleMailResume>> GetAutomatiquesActifsAsync(CancellationToken ct = default);

        /// <summary>
        /// Enregistre la planification d'un courriel AUTOMATIQUE. Faux si le
        /// modèle n'existe pas ou n'est pas automatique.
        /// </summary>
        /// <param name="derniereOccurrence">
        /// L'occurrence déjà échue au moment du réglage : la marquer comme prise
        /// empêche qu'un courriel programmé à 10 h, allumé à 14 h, parte
        /// aussitôt pour le créneau du matin.
        /// </param>
        Task<bool> DefinirPlanificationAsync(
            int id,
            string frequence,
            TimeOnly? heure,
            int? jourSemaine,
            int? jourMois,
            bool actif,
            DateTime? derniereOccurrence,
            string? cible,
            bool promotion = false,
            CancellationToken ct = default);

        /// <summary>
        /// Prend une occurrence en charge, en une seule écriture conditionnelle.
        /// Faux si elle l'était déjà — un second tour du planificateur, ou un
        /// redémarrage pendant l'envoi, ne la relance pas.
        /// </summary>
        Task<bool> ReserverOccurrenceAsync(int id, DateTime occurrenceUtc, CancellationToken ct = default);
    }
}
