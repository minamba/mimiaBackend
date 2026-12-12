using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Domain.Repositories
{
    /// <summary>
    /// LE 1ER COURS DE L'ESSAI (Min's, 12/12/2026, oui 6820) : le dernier rapport de séance de chaque enfant pour le parent,
    /// l'heure choisie pour le 1er cours, et les cibles du rappel et du compte rendu. Voir <see cref="PremierCoursEssai"/>.
    /// </summary>
    public interface ISuiviEssaiRepository
    {
        /// <summary>LECTURE SEULE : les cours et le dernier rapport de chaque enfant non archivé du parent.</summary>
        Task<IReadOnlyList<CoursEnfant>> GetCoursEnfantsAsync(int parentId, CancellationToken ct = default);

        /// <summary>L'heure choisie (UTC) d'un rappel encore programmé, ou null.</summary>
        Task<DateTime?> GetHeurePremierCoursAsync(int parentId, CancellationToken ct = default);

        /// <summary>
        /// Enregistre (ou remplace) l'heure choisie. Faux si un rappel existe déjà et n'est plus programmé (parti, annulé,
        /// manqué) : rien ne change.
        /// </summary>
        Task<bool> EnregistrerHeurePremierCoursAsync(int parentId, DateTime heureUtc, DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>Les rappels programmés dont l'heure est atteinte (ou qu'un cours a rendus inutiles).</summary>
        Task<IReadOnlyList<RappelProgramme>> GetRappelsAsync(
            DateTime jusquaUtc, IReadOnlyCollection<string> adressesExclues, int limite, CancellationToken ct = default);

        /// <summary>
        /// Prend un rappel programmé AVANT de l'envoyer (Programme → Reserve, écriture conditionnelle) : faux si un autre
        /// passage l'a déjà pris ou si le parent vient de le changer.
        /// </summary>
        Task<bool> PrendreRappelAsync(int ligneId, DateTime heureUtc, CancellationToken ct = default);

        /// <summary>Clôt un rappel encore programmé (Annule, Manque) sans l'envoyer.</summary>
        Task CloreRappelAsync(int ligneId, string statut, CancellationToken ct = default);

        /// <summary>Les foyers en essai qui ont fait leur 1er cours récemment et n'ont pas reçu de compte rendu.</summary>
        Task<IReadOnlyList<CandidatCompteRendu>> GetCandidatsCompteRenduAsync(
            DateTime premierCoursDepuisUtc, DateTime dernierMessageAvantUtc, IReadOnlyCollection<string> adressesExclues,
            DateTime maintenantUtc, int limite, CancellationToken ct = default);

        /// <summary>
        /// RÈGLE COMMUNE « UN COURRIEL PAR JOUR » : parmi ces parents, ceux qui ont déjà reçu un courriel de diffusion ou un
        /// courriel automatique entre `debutUtc` et `finUtc` (le jour de Paris), ou — seulement si `rappelActif` (modèle
        /// RAPPEL_1ER_COURS allumé) — dont le rappel du 1er cours est programmé dans cette même journée.
        /// </summary>
        Task<HashSet<int>> GetParentsDejaServisAsync(
            IReadOnlyCollection<int> parentIds, DateTime debutUtc, DateTime finUtc, bool rappelActif, CancellationToken ct = default);

        /// <summary>
        /// Parmi ces parents, ceux qui ont choisi une heure de 1er cours : rappel parti, ou encore programmé SEULEMENT si
        /// `rappelActif` (modèle RAPPEL_1ER_COURS allumé). Rappel éteint : la relance J+1 n'est pas décalée.
        /// </summary>
        Task<HashSet<int>> GetParentsAvecHeureChoisieAsync(IReadOnlyCollection<int> parentIds, bool rappelActif, CancellationToken ct = default);
    }
}
