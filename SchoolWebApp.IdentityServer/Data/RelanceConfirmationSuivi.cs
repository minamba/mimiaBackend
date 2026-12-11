namespace SchoolWebApp.IdentityServer.Data
{
    /// <summary>
    /// Le compteur des relances de confirmation, UNE ligne par compte suivi.
    ///
    /// DANS UNE PETITE TABLE À PART, et c'est voulu (règle de Min's : on ne modifie pas les lignes des comptes) :
    /// AspNetUsers ne reçoit ni colonne ni écriture. Supprimer cette table ne touche à aucun compte.
    ///
    /// LA LIGNE « MISE EN SERVICE ». La migration qui crée la table y pose une ligne spéciale
    /// (<see cref="IdMiseEnService"/>) dont <see cref="SuiviDepuis"/> vaut l'heure à laquelle la migration a tourné,
    /// c'est-à-dire la mise en production. Seuls les comptes créés APRÈS sont relancés : aucun rattrapage des
    /// comptes plus anciens (le parent relancé à la main le 11/12 ne doit rien recevoir en double).
    /// </summary>
    public class RelanceConfirmationSuivi
    {
        public const string IdMiseEnService = "__mise-en-service__";

        /// <summary>L'identifiant du compte (AspNetUsers.Id), sans clé étrangère : la table ne retient aucun compte.</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>Relances automatiques envoyées (0, 1 ou 2).</summary>
        public int Relances { get; set; }

        public DateTime? DerniereRelance { get; set; }

        /// <summary>
        /// Dernier lien de confirmation envoyé par un AUTRE chemin (inscription, bouton « Renvoyer le lien ») :
        /// moins d'une heure → la relance attend.
        /// </summary>
        public DateTime? DernierLien { get; set; }

        /// <summary>Création de la ligne (pour la ligne « mise en service » : le début du suivi).</summary>
        public DateTime SuiviDepuis { get; set; } = DateTime.UtcNow;
    }
}
