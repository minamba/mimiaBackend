namespace SchoolWebApp.Domain.Models
{
    /// <summary>
    /// Codes promo et parrainage — Camara, le 05/12/2026.
    /// </summary>
    public static class DureeCodePromo
    {
        /// <summary>Une seule facture.</summary>
        public const string UneFois = "once";

        /// <summary>Pendant <c>DureeMois</c> factures mensuelles.</summary>
        public const string PlusieursMois = "repeating";

        /// <summary>Tant que l'abonnement dure.</summary>
        public const string Toujours = "forever";

        public static bool EstValide(string? duree) =>
            duree is UneFois or PlusieursMois or Toujours;
    }

    public static class PorteeCodePromo
    {
        public const string Tous = "tous";
        public const string Formules = "formules";
        public const string Parent = "parent";

        /// <summary>
        /// LES PARENTS EN ESSAI (Camara, 05/12/2026) : un essai ouvert (non résilié) et aucune formule payante en cours —
        /// la même définition que le groupe « essai » de la diffusion en masse.
        /// </summary>
        public const string Essai = "essai";

        public static bool EstValide(string? portee) => portee is Tous or Formules or Parent or Essai;
    }

    /// <summary>Un code promo, tel que l'administration le lit et l'écrit.</summary>
    public class CodePromoInfo
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public int Pourcentage { get; set; }
        public string Duree { get; set; } = DureeCodePromo.UneFois;
        public int? DureeMois { get; set; }
        public DateTime? ExpireLe { get; set; }
        public string Portee { get; set; } = PorteeCodePromo.Tous;
        public List<string> Formules { get; set; } = [];
        public int? ParentId { get; set; }

        /// <summary>Lecture seule : « Prénom Nom (adresse) » du parent visé.</summary>
        public string? ParentLibelle { get; set; }

        public bool Actif { get; set; } = true;
        public DateTime DateCreation { get; set; }

        /// <summary>Lecture seule : combien de parents l'ont déjà utilisé.</summary>
        public int Utilisations { get; set; }
    }

    /// <summary>Un parrainage récompensé, pour l'administration et pour le parrain.</summary>
    public record ParrainageInfo(
        int Id, int ParrainId, int FilleulId, int PourcentageFilleul, int PourcentageParrain,
        int ReductionRestante, DateTime DateRecompense);

    /// <summary>Les deux pourcentages du parrainage, réglés dans l'administration. Les deux à 0 : éteint.</summary>
    public record ReglagesParrainage(int PourcentageFilleul, int PourcentageParrain)
    {
        public bool Actif => PourcentageFilleul > 0 || PourcentageParrain > 0;
    }

    /// <summary>
    /// Un code tapé par un parent et accepté : soit un code promo, soit le code de parrainage d'un autre parent.
    /// </summary>
    public record CodeAccepte(
        string Type, string Code, int Pourcentage, string Duree, int? DureeMois,
        int? CodePromoId, int? ParrainId, int PourcentageParrain,
        IReadOnlyList<string>? Formules = null)
    {
        /// <summary>Les formules où le code s'applique ; null ou vide : toutes.</summary>
        public IReadOnlyList<string> FormulesVisees => Formules ?? [];

        public const string TypePromo = "promo";
        public const string TypeParrainage = "parrainage";

        /// <summary>Ce que l'écran montre au parent : « -10 % sur votre premier mois ».</summary>
        public string Libelle => Duree switch
        {
            DureeCodePromo.Toujours => $"-{Pourcentage} % sur chaque facture",
            DureeCodePromo.PlusieursMois when DureeMois is > 1 => $"-{Pourcentage} % pendant {DureeMois} mois",
            _ => $"-{Pourcentage} % sur une facture",
        };
    }
}
