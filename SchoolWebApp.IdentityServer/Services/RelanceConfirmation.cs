namespace SchoolWebApp.IdentityServer.Services
{
    /// <summary>
    /// LA RELANCE DES COMPTES NON CONFIRMÉS — oui de Min's du 11/12/2026, cadrage de Slimane.
    ///
    /// Un parent qui s'inscrit par le formulaire reçoit un lien de confirmation ; tant qu'il n'a pas cliqué, son
    /// compte reste fermé. Une partie de ces liens se perd (courrier indésirable chez Microsoft surtout). On relance
    /// DEUX fois au plus, avec un lien neuf à chaque fois :
    ///   R1 = inscription + 1 h ;
    ///   R2 = inscription + 24 h, et jamais moins de 12 h après R1.
    /// Seulement entre 8 h et 22 h, heure de Paris : une échéance tombée la nuit part à 8 h.
    ///
    /// Tout ce qui DÉCIDE est ici, en fonctions pures (aucune base, aucune horloge) : c'est ce qui se teste.
    /// Le worker (`RelanceConfirmationWorker`) ne fait que lire, appeler <see cref="Decider"/>, puis envoyer.
    /// </summary>
    public static class RelanceConfirmation
    {
        /// <summary>Deux relances au plus : au-delà, ce n'est plus un rappel, c'est de l'insistance.</summary>
        public const int RelancesMax = 2;

        public static readonly TimeSpan DelaiR1 = TimeSpan.FromHours(1);
        public static readonly TimeSpan DelaiR2 = TimeSpan.FromHours(24);
        public static readonly TimeSpan EcartMinR1R2 = TimeSpan.FromHours(12);

        /// <summary>Un compte plus vieux que ça n'est plus relancé : le parent a tranché.</summary>
        public static readonly TimeSpan Fenetre = TimeSpan.FromDays(7);

        /// <summary>« Renvoyer le lien » cliqué il y a moins d'une heure : le parent a déjà un lien tout frais.</summary>
        public static readonly TimeSpan AttenteApresLien = TimeSpan.FromHours(1);

        public const int HeureDebut = 8;
        public const int HeureFin = 22;

        /// <summary>Réglage (table Reglage de la base métier) : « false » coupe toute relance sans redéployer.</summary>
        public const string CleActive = "RELANCE_CONFIRMATION_ACTIVE";

        /// <summary>
        /// Réglage : adresses ou domaines jamais relancés (comptes de test), séparés par des virgules, des
        /// points-virgules ou des retours à la ligne. « @domaine.fr » exclut tout un domaine.
        /// </summary>
        public const string CleExclusions = "RELANCE_CONFIRMATION_EXCLUSIONS";

        /// <summary>
        /// Domaines réservés aux exemples et aux essais (RFC 2606 / 6761) : jamais une vraie boîte.
        /// </summary>
        private static readonly string[] DomainesDeTest =
            ["example.com", "example.net", "example.org"];

        private static readonly string[] SuffixesDeTest = [".example", ".invalid", ".test", ".localhost"];

        /// <summary>Ce que le worker sait d'un compte au moment de décider.</summary>
        public sealed record Compte(
            DateTime CreeLeUtc,
            bool Confirme,
            bool ParFournisseurExterne,
            bool Verrouille,
            int RelancesEnvoyees,
            DateTime? DerniereRelanceUtc,
            DateTime? DernierLienUtc);

        public enum Decision
        {
            /// <summary>Rien à faire, ni maintenant ni plus tard (confirmé, externe, trop vieux, quota atteint…).</summary>
            Jamais,

            /// <summary>Pas encore : échéance future, nuit, ou lien renvoyé il y a moins d'une heure.</summary>
            PasEncore,

            R1,
            R2,
        }

        /// <summary>
        /// LA règle. <paramref name="maintenantUtc"/> et <paramref name="heureParis"/> sont passés par l'appelant pour
        /// que les tests fixent l'horloge.
        /// </summary>
        public static Decision Decider(Compte c, DateTime maintenantUtc, int heureParis, DateTime suiviDepuisUtc)
        {
            if (c.Confirme || c.ParFournisseurExterne || c.Verrouille) return Decision.Jamais;

            // AUCUN RATTRAPAGE : seuls les comptes nés après la mise en service sont relancés.
            if (c.CreeLeUtc < suiviDepuisUtc) return Decision.Jamais;

            if (c.RelancesEnvoyees >= RelancesMax) return Decision.Jamais;
            if (maintenantUtc - c.CreeLeUtc > Fenetre) return Decision.Jamais;

            var r2 = c.RelancesEnvoyees >= 1;
            var echeance = r2
                ? Max(c.CreeLeUtc + DelaiR2, (c.DerniereRelanceUtc ?? c.CreeLeUtc) + EcartMinR1R2)
                : c.CreeLeUtc + DelaiR1;

            if (maintenantUtc < echeance) return Decision.PasEncore;
            if (heureParis < HeureDebut || heureParis >= HeureFin) return Decision.PasEncore;
            if (c.DernierLienUtc is { } lien && maintenantUtc - lien < AttenteApresLien) return Decision.PasEncore;

            return r2 ? Decision.R2 : Decision.R1;
        }

        private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

        /// <summary>Compte de test : réservé aux essais, compte de démonstration, ou liste d'exclusion du réglage.</summary>
        public static bool EstExclu(string? adresse, string? compteDemonstration, string? listeReglage)
        {
            if (string.IsNullOrWhiteSpace(adresse)) return true;
            var a = adresse.Trim().ToLowerInvariant();
            var at = a.LastIndexOf('@');
            if (at <= 0 || at == a.Length - 1) return true;
            var domaine = a[(at + 1)..];

            if (DomainesDeTest.Contains(domaine) || SuffixesDeTest.Any(s => domaine.EndsWith(s, StringComparison.Ordinal)))
                return true;

            if (!string.IsNullOrWhiteSpace(compteDemonstration)
                && string.Equals(a, compteDemonstration.Trim(), StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.IsNullOrWhiteSpace(listeReglage)) return false;

            foreach (var brut in listeReglage.Split([',', ';', '\n', '\r', ' '], StringSplitOptions.RemoveEmptyEntries))
            {
                var e = brut.Trim().ToLowerInvariant();
                if (e.StartsWith('@') ? domaine == e[1..] : a == e) return true;
            }

            return false;
        }

        /// <summary>
        /// Messageries de Microsoft : leur filtre range volontiers un premier message dans « Courrier indésirable »,
        /// d'où une phrase d'aide propre à elles.
        /// </summary>
        public static bool EstMicrosoft(string? adresse)
        {
            if (string.IsNullOrWhiteSpace(adresse)) return false;
            var at = adresse.LastIndexOf('@');
            if (at < 0) return false;
            var d = adresse[(at + 1)..].Trim().ToLowerInvariant();
            var racine = d.Split('.')[0];
            return racine is "outlook" or "hotmail" or "live" or "msn" or "windowslive" or "passport";
        }

        public static string Objet(Decision d) => d == Decision.R2
            ? "Votre lien pour ouvrir votre compte Mimia"
            : "Il manque un clic pour ouvrir votre compte Mimia";

        /// <summary>Étiquette Brevo (en-tête X-Mailin-Tag) : remise, ouverture et clic se lisent dans le tableau Brevo.</summary>
        public const string EtiquetteBrevo = "relance-confirmation";

        public const string Gabarit = "relance-confirmation";

        /// <summary>
        /// Les valeurs du gabarit `relance-confirmation` — textes du cadrage de Slimane (11/12/2026), au mot près.
        /// Une seule ligne change selon le domaine : le conseil « indésirables » (Microsoft ou autres).
        /// </summary>
        public static Dictionary<string, string> Valeurs(Decision d, string? prenom, string? adresse, string lien)
        {
            var r2 = d == Decision.R2;

            return new Dictionary<string, string>
            {
                ["salutation"] = string.IsNullOrWhiteSpace(prenom)
                    ? "Bonjour,"
                    : $"Bonjour {System.Net.WebUtility.HtmlEncode(prenom.Trim())},",
                ["apercu"] = r2
                    ? "Dernier rappel : votre compte attend seulement la confirmation de votre adresse."
                    : "Confirmez votre adresse, et le premier cours de votre enfant peut commencer.",
                ["phraseOuverture"] = r2
                    ? "Vous avez créé votre compte Mimia hier, mais il n'est pas encore ouvert : il manque la confirmation de votre adresse."
                    : "Votre compte Mimia est créé, mais votre adresse n'est pas encore confirmée.",
                ["dernierRappel"] = r2
                    ? "<p style=\"margin:0 0 18px 0;\">C'est notre dernier rappel.</p>"
                    : "",
                ["conseilIndesirables"] = EstMicrosoft(adresse)
                    ? "Vous ne trouvez pas nos messages ? Regardez dans le dossier « Courrier indésirable » d'Outlook ou Hotmail, puis cliquez sur « Ce n'est pas du courrier indésirable » : les prochains messages de Mimia, comme les bilans de votre enfant, arriveront au bon endroit."
                    : "Vous ne trouvez pas nos messages ? Regardez dans vos indésirables (ou dans l'onglet « Promotions » sur Gmail) et ajoutez no-reply@mimia.fr à vos contacts.",
                ["lien"] = lien,
            };
        }
    }
}
