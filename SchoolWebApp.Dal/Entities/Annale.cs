namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// LES ANNALES (29/11/2026) — le sujet officiel d'une épreuve pour une année, et sa fiche de structure. Voir
    /// <c>SchoolWebApp.Domain.Models.Annales</c>.
    /// </summary>
    public class AnnaleSujet
    {
        public int Id { get; set; }

        public int Annee { get; set; }

        /// <summary>Le code de l'épreuve (<c>EpreuveExamen.Code</c>), sans clé étrangère : l'épreuve est re-semée.</summary>
        public string EpreuveCode { get; set; } = null!;

        /// <summary>Le code sans l'année : la même épreuve d'une session à l'autre.</summary>
        public string Cle { get; set; } = null!;

        public string Statut { get; set; } = null!;

        public string? Fiche { get; set; }

        public string? Erreur { get; set; }

        public string? Source { get; set; }

        public DateTime DateCreation { get; set; }

        public DateTime? FicheLe { get; set; }

        public DateTime? ValideLe { get; set; }

        public virtual ICollection<AnnaleDocument> Documents { get; set; } = new List<AnnaleDocument>();
    }

    /// <summary>Un PDF du sujet : le chemin sur le disque, jamais les octets (règle « aucun document en base »).</summary>
    public class AnnaleDocument
    {
        public int Id { get; set; }

        public int SujetId { get; set; }

        public string Nom { get; set; } = null!;

        public string? Url { get; set; }

        public string Chemin { get; set; } = null!;

        public long Taille { get; set; }

        public virtual AnnaleSujet? Sujet { get; set; }
    }

    /// <summary>La recherche d'une année : la page des sujets et les alertes (une par an).</summary>
    public class AnnaleCampagne
    {
        public int Annee { get; set; }

        public string? PageUrl { get; set; }

        public bool LienManuel { get; set; }

        public DateTime? PageTrouveeLe { get; set; }

        public DateTime? TraiteeLe { get; set; }

        public DateTime? DerniereTentativeLe { get; set; }

        public DateTime? AlerteTrouveeLe { get; set; }

        public DateTime? AlerteIntrouvableLe { get; set; }

        public string? Erreur { get; set; }

        public int Sujets { get; set; }
    }
}
