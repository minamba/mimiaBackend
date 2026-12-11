using System.ComponentModel.DataAnnotations;

namespace SchoolWebApp.IdentityServer.Models
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "L’adresse e-mail est obligatoire.")]
        [EmailAddress(ErrorMessage = "Adresse e-mail invalide.")]
        [Display(Name = "Adresse e-mail")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Le mot de passe est obligatoire.")]
        [DataType(DataType.Password)]
        [Display(Name = "Mot de passe")]
        public string Password { get; set; } = string.Empty;

        [Display(Name = "Rester connecté")]
        public bool RememberMe { get; set; } = true;

        public string? ReturnUrl { get; set; }

        /// <summary>
        /// Fournisseurs externes réellement enregistrés. Vide si les identifiants
        /// Google ne sont pas configurés — auquel cas le bouton ne doit pas
        /// s'afficher : le cliquer provoquerait une erreur 500.
        /// </summary>
        public IList<string> FournisseursExternes { get; set; } = new List<string>();
    }

    public class RegisterViewModel
    {
        [Required(ErrorMessage = "Le prénom est obligatoire.")]
        [StringLength(100)]
        [Display(Name = "Prénom")]
        public string Prenom { get; set; } = string.Empty;

        [Required(ErrorMessage = "Le nom est obligatoire.")]
        [StringLength(100)]
        [Display(Name = "Nom")]
        public string Nom { get; set; } = string.Empty;

        [Required(ErrorMessage = "L’adresse e-mail est obligatoire.")]
        [EmailAddress(ErrorMessage = "Adresse e-mail invalide.")]
        [Display(Name = "Adresse e-mail")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Le mot de passe est obligatoire.")]
        [StringLength(100, MinimumLength = 10,
            ErrorMessage = "Le mot de passe doit contenir au moins 10 caractères.")]
        [DataType(DataType.Password)]
        [Display(Name = "Mot de passe")]
        public string Password { get; set; } = string.Empty;

        [DataType(DataType.Password)]
        [Display(Name = "Confirmer le mot de passe")]
        [Compare(nameof(Password), ErrorMessage = "Les deux mots de passe ne correspondent pas.")]
        public string ConfirmPassword { get; set; } = string.Empty;

        /// <summary>
        /// Le compte est celui d'un adulte responsable : obligatoire pour le RGPD
        /// (consentement parental pour les profils enfants de moins de 15 ans).
        /// UNE SEULE CASE DEPUIS LE 09/12/2026 (Min's) : la certification est dans le libellé de la case des conditions
        /// (« Je suis le parent ou le responsable légal et j'accepte… »). Elle n'est donc plus postée à part : elle vaut
        /// ce que vaut cette case, et ne peut pas être vraie sans elle.
        /// </summary>
        public bool ConfirmeResponsabiliteParentale => AccepteConditions;

        /// <summary>
        /// Camara, le 08/11/2026 : obligatoire pour que l'inscription soit valide. Le libellé est écrit dans la vue : il
        /// porte les liens vers les conditions — et, depuis le 09/12/2026, la certification parentale.
        /// </summary>
        [Range(typeof(bool), "true", "true", ErrorMessage = "Vous devez certifier être le parent ou le responsable légal et accepter les conditions générales et la politique de confidentialité pour créer un compte.")]
        public bool AccepteConditions { get; set; }

        /// <summary>
        /// LES OFFRES ET NOUVEAUTÉS PAR EMAIL — Min's, le 19/11/2026 (art. L34-5 CPCE, RGPD). FACULTATIF et jamais coché
        /// d'avance : l'inscription passe sans. Distinct des conditions : accepter les unes ne vaut pas accepter l'autre.
        /// </summary>
        public bool AccepteOffresEmail { get; set; }

        public string? ReturnUrl { get; set; }

        public IList<string> FournisseursExternes { get; set; } = new List<string>();
    }

    public class ForgotPasswordViewModel
    {
        [Required(ErrorMessage = "L’adresse e-mail est obligatoire.")]
        [EmailAddress(ErrorMessage = "Adresse e-mail invalide.")]
        [Display(Name = "Adresse e-mail")]
        public string? Email { get; set; }

        public string? ReturnUrl { get; set; }

        /// <summary>
        /// Vrai après traitement, que le compte existe ou non : la vue affiche
        /// la même confirmation dans les deux cas.
        /// </summary>
        public bool Envoye { get; set; }

        /// <summary>Boutons externes réellement affichés (Apple n'est cité que s'il en fait partie).</summary>
        public IList<string> FournisseursExternes { get; set; } = new List<string>();
    }

    public class ResetPasswordViewModel
    {
        [Required]
        public string? Jeton { get; set; }

        [Required]
        [EmailAddress]
        public string? Email { get; set; }

        [Required(ErrorMessage = "Le mot de passe est obligatoire.")]
        [StringLength(100, MinimumLength = 10,
            ErrorMessage = "Le mot de passe doit contenir au moins 10 caractères.")]
        [DataType(DataType.Password)]
        [Display(Name = "Nouveau mot de passe")]
        public string? Password { get; set; }

        [DataType(DataType.Password)]
        [Display(Name = "Confirmer le mot de passe")]
        [Compare(nameof(Password), ErrorMessage = "Les deux mots de passe ne correspondent pas.")]
        public string? ConfirmPassword { get; set; }

        public string? ReturnUrl { get; set; }

        public bool Reussi { get; set; }
    }

    /// <summary>
    /// « Choisissez votre mot de passe » : l'écran du lien de confirmation d'un compte pas encore confirmé (10/12/2026).
    /// Le mot de passe tapé à l'inscription n'est pas gardé : n'importe qui a pu inscrire l'adresse d'un parent avec SON
    /// mot de passe. Seul celui qui tient la boîte choisit celui qui restera.
    /// </summary>
    public class ChoisirMotDePasseViewModel
    {
        [Required]
        public string? UserId { get; set; }

        [Required]
        public string? Code { get; set; }

        public string? ReturnUrl { get; set; }

        /// <summary>Affichée seulement (relue sur le compte, jamais reprise du formulaire).</summary>
        public string? Mail { get; set; }

        [Required(ErrorMessage = "Le mot de passe est obligatoire.")]
        [StringLength(100, MinimumLength = 10,
            ErrorMessage = "Le mot de passe doit contenir au moins 10 caractères.")]
        [DataType(DataType.Password)]
        [Display(Name = "Mot de passe")]
        public string? Password { get; set; }

        [DataType(DataType.Password)]
        [Display(Name = "Confirmer le mot de passe")]
        [Compare(nameof(Password), ErrorMessage = "Les deux mots de passe ne correspondent pas.")]
        public string? ConfirmPassword { get; set; }
    }

    /// <summary>
    /// L'écran « vérifiez votre boîte », après une inscription ou une tentative
    /// de connexion sur un compte pas encore confirmé.
    /// </summary>
    public class ConfirmationViewModel
    {
        /// <summary>
        /// L'adresse où le lien vient de partir. Affichée pour que le parent
        /// repère tout de suite une faute de frappe — c'est le seul moment où
        /// il peut encore la corriger sans écrire au support.
        /// </summary>
        public string? Mail { get; set; }

        public string? ReturnUrl { get; set; }

        /// <summary>Fournisseurs configurés : « Pas reçu ? Continuez avec Google » n'apparaît que si Google l'est.</summary>
        public IList<string> FournisseursExternes { get; set; } = new List<string>();
    }
}
