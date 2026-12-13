using System.Net.Mail;

namespace SchoolWebApp.Domain.Emails
{
    /// <summary>
    /// LES ADRESSES EN COPIE D'UN PARENT — Camara, le 13/12/2026 : « possibilité d'ajouter jusqu'à 2 adresses en plus de
    /// l'adresse du parent », pour RECEVOIR tous les courriels envoyés au compte (voir ServiceEmailCopies ; d'abord : bilan, alerte d'heures
    /// restantes). Elles ne servent jamais à se connecter : le serveur d'identité ne les connaît pas.
    ///
    /// UNE SEULE RÈGLE DE VALIDATION, partagée par « Mon compte » et la fiche du parent dans l'admin : deux écrans qui
    /// n'accepteraient pas les mêmes adresses finiraient par en enregistrer une que l'autre refuse de réafficher.
    /// </summary>
    public static class AdressesCopie
    {
        /// <summary>Combien d'adresses en copie, au plus, en plus de l'adresse du compte.</summary>
        public const int Maximum = 2;

        /// <summary>La longueur de la colonne (`mail_copie_1`, `mail_copie_2`).</summary>
        public const int LongueurMax = 256;

        /// <summary>
        /// Nettoie et vérifie la saisie. Les cases vides sont ignorées (c'est ainsi qu'on SUPPRIME une adresse). Rend
        /// les adresses retenues, dans l'ordre saisi, ou le message d'erreur à montrer tel quel.
        /// </summary>
        public static (string[] Adresses, string? Erreur) Valider(IEnumerable<string?>? saisies, string? adresseDuCompte)
        {
            var retenues = new List<string>();

            foreach (var brute in saisies ?? [])
            {
                var adresse = brute?.Trim();
                if (string.IsNullOrEmpty(adresse)) continue;

                if (adresse.Length > LongueurMax || !EstValide(adresse))
                    return ([], $"« {adresse} » n'est pas une adresse e-mail valide.");

                if (Egales(adresse, adresseDuCompte))
                    return ([], "Cette adresse est déjà celle du compte : elle reçoit déjà tous les courriels.");

                if (retenues.Any(r => Egales(r, adresse)))
                    return ([], "La même adresse est saisie deux fois.");

                retenues.Add(adresse);
            }

            if (retenues.Count > Maximum)
                return ([], $"Au plus {Maximum} adresses en copie.");

            return (retenues.ToArray(), null);
        }

        /// <summary>
        /// L'adresse du compte, puis les copies, sans doublon ni vide : la liste des destinataires d'un courriel du suivi.
        /// </summary>
        public static IReadOnlyList<string> Destinataires(string? adresseDuCompte, params string?[] copies)
        {
            var liste = new List<string>();

            foreach (var adresse in copies.Prepend(adresseDuCompte))
            {
                var propre = adresse?.Trim();
                if (string.IsNullOrEmpty(propre) || liste.Any(a => Egales(a, propre))) continue;
                liste.Add(propre);
            }

            return liste;
        }

        private static bool Egales(string? a, string? b) =>
            a is not null && b is not null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

        private static bool EstValide(string adresse)
        {
            if (adresse.Contains(' ') || adresse.Count(c => c == '@') != 1) return false;

            var arobase = adresse.IndexOf('@');
            var domaine = adresse[(arobase + 1)..];
            if (arobase == 0 || !domaine.Contains('.') || domaine.StartsWith('.') || domaine.EndsWith('.')) return false;

            return MailAddress.TryCreate(adresse, out var lue) && lue.Address == adresse;
        }
    }
}
