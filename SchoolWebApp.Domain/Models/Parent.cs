namespace SchoolWebApp.Domain.Models
{
    public class Parent
    {
        public int Id { get; set; }

        public string IdentityUserId { get; set; } = string.Empty;

        public string? Prenom { get; set; }

        public string? Nom { get; set; }

        public string? Mail { get; set; }

        /// <summary>
        /// Le client correspondant chez Stripe (`cus_…`), null tant qu'il n'a
        /// jamais atteint la caisse.
        /// </summary>
        public string? StripeClientId { get; set; }

        public DateTime DateCreation { get; set; }

        /// <summary>
        /// Le droit d'administrer, accordé par le super-administrateur.
        ///
        /// PORTÉ JUSQU'AU DOMAINE DEPUIS LE 16/09/2026, pour la facturation :
        /// « toutes les personnes qui ont le rôle d'administrateur ne se font
        /// pas facturer les heures et les forfaits » (Camara). La caisse lit
        /// ce drapeau en base, et non le jeton : un droit accordé vaut à
        /// l'instant, sans attendre que le parent se reconnecte.
        /// </summary>
        public bool EstAdministrateur { get; set; }

        /// <summary>
        /// Les sections du tableau de bord qui lui sont ouvertes.
        ///
        /// Vide pour un administrateur qu'on vient de nommer : le
        /// super-administrateur coche ce qu'il veut lui ouvrir.
        /// </summary>
        public string[] OngletsAdmin { get; set; } = [];

        /// <summary>Ce parent peut-il enregistrer un enfant de plus ?</summary>
        public bool PeutAjouterEnfant { get; set; } = true;

        /// <summary>Vide tant que ce parent n'a pas vu le tutoriel (02/11/2026).</summary>
        public DateTime? TutorielVuLe { get; set; }

        /// <summary>Vide tant que ce parent n'a pas vu le tutoriel de la fiche (08/11/2026).</summary>
        public DateTime? TutorielFicheVuLe { get; set; }

        /// <summary>Vide tant que ce parent n'a pas vu le tutoriel de « Vos enfants » (17/11/2026).</summary>
        public DateTime? TutorielEnfantsVuLe { get; set; }

        /// <summary>La version des conditions générales qu'il a acceptée en dernier ; vide s'il n'en a accepté aucune.</summary>
        public string? ConditionsVersion { get; set; }

        /// <summary>Quand il l'a acceptée (UTC).</summary>
        public DateTime? ConditionsAccepteesLe { get; set; }

        /// <summary>A-t-il consenti à recevoir les offres et nouveautés par email (19/11/2026) ? Faux par défaut.</summary>
        public bool OffresEmail { get; set; }

        /// <summary>Quand il a donné ce consentement (UTC) : la preuve RGPD.</summary>
        public DateTime? OffresEmailConsentiLe { get; set; }

        /// <summary>Quand il l'a retiré (UTC) ; vide s'il ne l'a jamais retiré.</summary>
        public DateTime? OffresEmailRetireLe { get; set; }

        /// <summary>
        /// Les adresses en copie (13/12/2026), 0 à 2 : elles reçoivent tous les courriels du compte, jamais la
        /// connexion. Voir <c>AdressesCopie</c>.
        /// </summary>
        public string[] AdressesCopie { get; set; } = [];
    }
}
