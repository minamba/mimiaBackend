namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// UN CODE PROMO EN POURCENTAGE — Camara, le 05/12/2026 : « titre + pourcentage, par exemple Bienvenue10 et
    /// 10 % ».
    ///
    /// LA RÈGLE VIT ICI, LA REMISE CHEZ STRIPE. Le code est vérifié par Mimia (expiration, formule, parent visé,
    /// une seule fois par parent) ; ce qui passe est transmis à Stripe sous la forme d'un coupon, qui fait le calcul
    /// sur la facture. Le champ « code promo » natif de Stripe n'est pas utilisé : il ne sait pas limiter un code à
    /// un parent précis ni à une utilisation par parent.
    /// </summary>
    public class CodePromo
    {
        public int Id { get; set; }

        /// <summary>Le texte que le parent tape, en majuscules (« BIENVENUE10 »). Unique.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>De 1 à 100.</summary>
        public int Pourcentage { get; set; }

        /// <summary>« once » (une facture), « repeating » (<see cref="DureeMois"/> factures) ou « forever ».</summary>
        public string Duree { get; set; } = "once";

        public int? DureeMois { get; set; }

        /// <summary>Après cette date (UTC), le code est refusé. Null : sans fin.</summary>
        public DateTime? ExpireLe { get; set; }

        /// <summary>« tous », « formules » (voir <see cref="Formules"/>) ou « parent » (voir <see cref="ParentId"/>).</summary>
        public string Portee { get; set; } = "tous";

        /// <summary>Codes de formules séparés par des virgules (« SOLO,FAMILLE »), quand la portée est « formules ».</summary>
        public string? Formules { get; set; }

        /// <summary>Le seul parent qui peut l'utiliser, quand la portée est « parent ».</summary>
        public int? ParentId { get; set; }

        public bool Actif { get; set; } = true;

        public DateTime DateCreation { get; set; }

        public virtual ICollection<UtilisationCodePromo> Utilisations { get; set; } = new List<UtilisationCodePromo>();
    }

    /// <summary>
    /// Un parent a utilisé un code : il ne pourra plus le reprendre. Écrite quand la remise est vraiment posée —
    /// facture payée après la caisse, ou abonnement en cours modifié — jamais à l'ouverture de la page de paiement.
    /// </summary>
    public class UtilisationCodePromo
    {
        public int Id { get; set; }

        public int CodePromoId { get; set; }

        public int ParentId { get; set; }

        public DateTime DateUtilisation { get; set; }

        public virtual CodePromo? CodePromo { get; set; }
    }

    /// <summary>Le code de parrainage d'un parent (« LIBOMI-7K2 »), créé la première fois qu'il le regarde.</summary>
    public class CodeParrainage
    {
        public int ParentId { get; set; }

        public string Code { get; set; } = string.Empty;

        public DateTime DateCreation { get; set; }
    }

    /// <summary>
    /// UN FILLEUL QUI A VRAIMENT PAYÉ. La ligne naît à la première facture payée (montant non nul) d'un abonnement
    /// ouvert avec un code de parrainage — jamais à l'ouverture de la caisse, jamais pendant l'essai.
    ///
    /// LES POURCENTAGES SONT FIGÉS À LA CAISSE : changer le réglage plus tard ne change pas ce qui a été promis.
    ///
    /// <see cref="ReductionRestante"/> : la part de la remise du parrain pas encore posée sur une de ses factures.
    /// Plafond de 100 % par facture : le surplus attend la suivante, il n'est jamais perdu.
    /// </summary>
    public class Parrainage
    {
        public int Id { get; set; }

        public int ParrainId { get; set; }

        /// <summary>Unique : un parent n'est parrainé qu'une fois.</summary>
        public int FilleulId { get; set; }

        public int PourcentageFilleul { get; set; }

        public int PourcentageParrain { get; set; }

        public int ReductionRestante { get; set; }

        public DateTime DateRecompense { get; set; }
    }
}
