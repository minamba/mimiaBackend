using System.Net;
using System.Text.RegularExpressions;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Api.Services.Paiement
{
    /// <summary>
    /// LE BLOC « CODE PROMO » MIS EN VALEUR (Min's, Telegram 4605, 05/12/2026) : un code choisi dans l'écran d'envoi
    /// ajoute de lui-même au mail une carte encadrée (titre, accroche adaptée au type de mail, code en très gros façon
    /// ticket, réduction + durée + date de fin lues dans la table CodePromo, bouton vers /tarifs avec le code pré-rempli,
    /// petite ligne support). Textes de Slimane (messages-par-type.md), maquette `maquette-bloc.png`.
    ///
    /// RÈGLES :
    /// - aucun code choisi : rien ne change, le mail est celui d'avant ;
    /// - le texte emploie déjà {{code_promo}} : PAS de bloc (le code est déjà mis en scène par la maquette, un 2e
    ///   affichage le doublerait) ; les autres variables seules ({{remise}}…) n'empêchent pas le bloc ;
    /// - « paiement refusé » : pas de bloc tant que <see cref="DansPaiementRefuse"/> est faux (avis de Slimane, en attente
    ///   de Min's) ;
    /// - placé après le corps, juste avant la formule de fin (« À bientôt, L’équipe Mimia »), sinon en fin de corps ;
    /// - tables et styles en ligne, fonds posés aussi en `bgcolor` (clients mail, mode sombre).
    /// Les règles d'éligibilité ne changent pas : le bloc active simplement le même chemin que {{code_promo}}.
    /// </summary>
    public static class BlocCodePromo
    {
        /// <summary>
        /// LE BLOC DANS « PAIEMENT REFUSÉ » (question 4611 à Min's) : faux = jamais de bloc dans ce mail transactionnel
        /// (recommandation de Slimane). Vrai = le bloc « BON À SAVOIR ».
        /// </summary>
        public static bool DansPaiementRefuse { get; set; } = false;

        /// <summary>Le type « message libre à un parent » (écran « Écrire à un parent », template non reconnu).</summary>
        public const string Libre = "libre";

        /// <summary>Le type par défaut (tout type non listé ou futur).</summary>
        public const string Generique = "generique";

        /// <summary>Les textes d'un type : titre (capitales), accroche (normale puis en gras jaune), bouton.</summary>
        public record Textes(string Titre, string Accroche, string AccrocheForte, string Bouton);

        private const string Remise = "{{remise}} {{duree_remise}}";

        /// <summary>Les textes de Slimane par type (messages-par-type.md, 05/12/2026).</summary>
        public static readonly IReadOnlyDictionary<string, Textes> ParType = new Dictionary<string, Textes>
        {
            [CodeModeleMail.FinEssai] = new("POUR CONTINUER SEREINEMENT",
                "Son professeur connaît déjà son niveau et ce qui a été travaillé. Pour que votre enfant le garde,",
                $"voici un petit coup de pouce : {Remise}.", "Garder son professeur →"),
            [CodeModeleMail.EssaiTempsEpuise] = new("POUR CONTINUER AVEC SON PROFESSEUR",
                "Votre enfant a fait connaissance avec son professeur, et c’est le meilleur moment pour continuer.",
                $"Voici un code rien que pour vous : {Remise}.", "Garder son professeur →"),
            [CodeModeleMail.AvisEssai] = new("UN PETIT MERCI",
                "Merci de prendre le temps de nous donner votre avis. Si vous souhaitez continuer avec Mimia,",
                "ce code est pour vous.", "Voir les formules →"),
            [CodeModeleMail.AvisGeneral] = new("MERCI POUR VOTRE CONFIANCE",
                "Votre avis nous aide à améliorer Mimia chaque semaine. En remerciement,",
                "un petit cadeau sur votre prochaine facture.", "Utiliser mon code →"),
            [CodeModeleMail.Bilans] = new("UN PETIT PLUS POUR LA SUITE",
                "Les progrès de la semaine se construisent séance après séance. Pour accompagner la suite,",
                "voici un code rien que pour vous.", "Utiliser mon code →"),
            [CodeModeleMail.Relance] = new("SON PROFESSEUR L’ATTEND",
                "Votre enfant peut reprendre là où il s’est arrêté, à son rythme. Pour l’aider à s’y remettre,",
                $"profitez de {Remise}.", "J’en profite →"),
            [CodeModeleMail.Rappels] = new("UN PETIT CADEAU",
                "Merci de suivre Mimia avec votre enfant.",
                "Ce code est à vous si vous souhaitez continuer.", "Voir les formules →"),
            [CodeModeleMail.ParrainageRecompense] = new("ET CE N’EST PAS TOUT",
                "Merci d’avoir fait découvrir Mimia autour de vous.",
                "En plus de votre récompense, voici un code à utiliser quand vous le souhaitez.", "Utiliser mon code →"),
            [CodeModeleMail.PrelevementRefuse] = new("BON À SAVOIR",
                "Une fois votre moyen de paiement mis à jour,",
                "ce code s’applique sur votre prochaine facture.", "Mettre à jour et en profiter →"),
            ["suivi_essai"] = new("ENVIE DE CONTINUER ?",
                "Si la séance lui a plu, votre enfant peut continuer avec le même professeur, qui se souvient de tout ce qu’il a vu.",
                "Pour bien démarrer, voici un code rien que pour vous.", "Continuer avec son professeur →"),
            ["offre"] = new("VOTRE CODE EXCLUSIF",
                "Pour aller plus loin avec son professeur,",
                $"profitez de {Remise} avec ce code.", "J’en profite →"),
            ["premiere_seance"] = new("PRÊT POUR LA PREMIÈRE SÉANCE ?",
                "Son professeur est prêt et l’attend dès qu’il le souhaite.",
                "Et pour la suite, un code vous attend aussi.", "Découvrir les formules →"),
            ["sans_enfant"] = new("UN CADEAU DE BIENVENUE",
                "Il ne reste qu’à créer le profil de votre enfant pour qu’il rencontre son professeur.",
                "Gardez ce code pour la suite.", "Découvrir les formules →"),
            ["parrainage"] = new("UN CODE POUR VOUS AUSSI",
                "Merci de faire grandir Mimia autour de vous.",
                "Pour vous remercier, ce code s’applique sur votre propre abonnement.", "Utiliser mon code →"),
            [Libre] = new("UN PETIT CADEAU POUR VOUS",
                "Pour accompagner votre enfant avec son professeur Mimia,",
                "voici un code rien que pour vous.", "J’en profite →"),
            [Generique] = new("VOTRE CODE MIMIA",
                "Pour que votre enfant continue de progresser avec son professeur,",
                "profitez de ce code.", "J’en profite →"),
        };

        /// <summary>
        /// LES MODÈLES DE DIFFUSION DE LA PRODUCTION (ids de messages-par-type.md). Un modèle hors de cette liste prend le
        /// texte « libre » s'il est envoyé à un parent, le générique s'il est diffusé.
        /// </summary>
        public static readonly IReadOnlyDictionary<int, string> TypeParId = new Dictionary<int, string>
        {
            [7] = "offre", [8] = "suivi_essai", [9] = "offre", [10] = "premiere_seance", [11] = "sans_enfant",
            [12] = CodeModeleMail.PrelevementRefuse, [14] = "suivi_essai", [16] = "parrainage",
        };

        private static readonly Regex VariableCode = new(@"\{\{\s*code_promo\s*\}\}", RegexOptions.Compiled);

        /// <summary>Le type du mail : son code (courriel automatique), sinon l'id du modèle, sinon libre / générique.</summary>
        public static string Type(ModeleMailDetail? modele, bool individuel)
        {
            if (modele is not null)
            {
                if (!string.IsNullOrEmpty(modele.Code) && ParType.ContainsKey(modele.Code)) return modele.Code;
                if (TypeParId.TryGetValue(modele.Id, out var type)) return type;

                // Un « paiement refusé » recopié sous un autre id se reconnaît à ses variables.
                if (MailPaiementRefuseService.Emploie(modele.Sujet, modele.Titre, modele.Texte)) return CodeModeleMail.PrelevementRefuse;
            }

            return individuel ? Libre : Generique;
        }

        /// <summary>
        /// Vrai si le bloc s'ajoute : un code est choisi, le texte n'emploie pas déjà {{code_promo}}, et le type le permet.
        /// </summary>
        public static bool Actif(string? code, string type, params string?[] textes) =>
            !string.IsNullOrWhiteSpace(code)
            && !textes.Any(t => VariableCode.IsMatch(t ?? string.Empty))
            && (type != CodeModeleMail.PrelevementRefuse || DansPaiementRefuse);

        /// <summary>
        /// Le HTML du bloc, valeurs du code déjà remplies et échappées. `site` : l'adresse du site (sans « / » final).
        /// </summary>
        public static string Composer(string type, IReadOnlyDictionary<string, ValeurVariable> promo, string site)
        {
            // « TEMPS ÉPUISÉ » (v2, Ismail) : son texte porte déjà « Une question ? … support@mimia.fr » ; le bloc ne la
            // répète pas (envoi, aperçu et envoi manuel du même template : même rendu).
            var avecQuestion = type != CodeModeleMail.EssaiTempsEpuise;

            var textes = ParType.TryGetValue(type, out var t) ? t : ParType[Generique];

            string V(string cle) => promo.TryGetValue(cle, out var v) ? v.Texte : string.Empty;
            string Remplir(string texte) => WebUtility.HtmlEncode(
                Regex.Replace(texte.Replace("{{remise}}", V("remise")).Replace("{{duree_remise}}", V("duree_remise")), @"\s{2,}", " ")
                    .Replace(" .", "."));

            var code = V("code_promo");

            // « {{remise}} de réduction {{duree_remise}} · valable … » (Min's, 05/12/2026, 4631) : « 10 % de réduction sur le
            // premier mois · valable jusqu’au 31 décembre 2026 inclus ». {{validite_code}} commence par « , » (vide sans
            // date de fin : la ligne s'arrête alors à la durée).
            var validite = V("validite_code").TrimStart(',', ' ');
            var detail = $"{V("remise")} de réduction {V("duree_remise")}".Trim() + (validite.Length > 0 ? " · " + validite : string.Empty);

            // LE TICKET À LA TAILLE DU CODE (v2, Ismail) : 34 px jusqu'à 7 caractères ; au-delà, plus petit et moins espacé,
            // et le retour à la ligne reste permis : un code de 12 caractères tient dans une carte de téléphone à 360 px.
            var (taille, espacement, marge) = code.Length switch
            {
                <= 7 => ("34px", ".18em", "12px 26px"),
                <= 10 => ("26px", ".1em", "12px 16px"),
                _ => ("22px", ".08em", "10px 12px"),
            };

            var lien = $"{site}/tarifs?code={Uri.EscapeDataString(code)}"
                       + "&utm_source=email&utm_medium=email&utm_campaign=code_promo";

            const string police = "font-family:Outfit,Arial,Helvetica,sans-serif;";

            return "<!--mimia:bloc-code-promo-->"
                   + "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:8px 0 22px\">"
                   + "<tr><td bgcolor=\"#0A1A5C\" class=\"b0A1A5C\" style=\"background:#0A1A5C;"
                   + "background-image:linear-gradient(180deg,rgba(11,34,104,.94),#081849),linear-gradient(#0A1A5C,#0A1A5C);"
                   + "border:2px solid #F5A524;border-radius:20px;box-shadow:0 0 0 1px rgba(245,165,36,.45),0 0 22px rgba(245,165,36,.25);"
                   + "padding:22px 22px 18px\">"
                   // 1. Le titre
                   + $"<p class=\"cFFFFFF\" style=\"margin:0 0 10px;{police}font-size:13px;font-weight:800;letter-spacing:.14em;"
                   + $"text-transform:uppercase;color:#FFFFFF\">{WebUtility.HtmlEncode(textes.Titre)}</p>"
                   // 2. L'accroche, la fin en gras jaune
                   + $"<p class=\"cF2F6FF\" style=\"margin:0 0 16px;{police}font-size:16px;line-height:1.6;color:#F2F6FF\">"
                   + $"{Remplir(textes.Accroche)} <strong class=\"cFFC83D\" style=\"color:#FFC83D\">{Remplir(textes.AccrocheForte)}</strong></p>"
                   // 3. Le ticket
                   + "<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" align=\"center\" style=\"margin:0 auto 8px;max-width:100%\">"
                   + "<tr><td align=\"center\" bgcolor=\"#061852\" class=\"b061852\" style=\"background:#061852;border:2px dashed #F5A524;"
                   + $"border-radius:12px;padding:{marge};{police}font-size:{taille};line-height:1.15;font-weight:800;"
                   + $"letter-spacing:{espacement};word-break:break-all;overflow-wrap:anywhere;color:#FFC93C\">"
                   + $"<span class=\"cFFC83D\" style=\"color:#FFC93C\">{WebUtility.HtmlEncode(code)}</span></td></tr></table>"
                   // 4. La ligne détail
                   + $"<p class=\"cC9D6F5\" style=\"margin:0 0 16px;{police}font-size:14px;line-height:1.5;color:#C9D6F5;text-align:center\">"
                   + $"{WebUtility.HtmlEncode(detail)}</p>"
                   // 5. Le bouton : styles en ligne SEULS (pas la classe « btn » du gabarit, qui interdit le retour à la
                   //    ligne) ; le texte passe sur 2 lignes sur téléphone au lieu de faire déborder la carte (v2, Ismail).
                   + "<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" align=\"center\" style=\"margin:0 auto 14px;max-width:100%\">"
                   + "<tr><td align=\"center\" bgcolor=\"#E8600C\" class=\"bE8600C\" style=\"border-radius:999px;background:#E8600C;"
                   + "background-image:linear-gradient(180deg,#F18731,#E8600C 58%,#D4530B),linear-gradient(#E8600C,#E8600C);"
                   + "border:2px solid #F5A86A;box-shadow:0 0 14px rgba(232,96,12,.55),0 8px 18px rgba(0,0,0,.35)\">"
                   + $"<a class=\"cFFFFFF\" href=\"{WebUtility.HtmlEncode(lien)}\" {TexteBrut.AttributAdresseEnTexte} style=\"display:inline-block;"
                   + $"white-space:normal;padding:14px 22px;{police}text-align:center;"
                   + "font-size:17px;font-weight:800;line-height:1.25;color:#FFFFFF;text-decoration:none;border-radius:999px\">"
                   + $"{WebUtility.HtmlEncode(textes.Bouton)}</a></td></tr></table>"
                   // 6. La petite ligne
                   + $"<p class=\"cC9D6F5\" style=\"margin:0;{police}font-size:13px;line-height:1.5;color:#C9D6F5;text-align:center\">"
                   + "Code à saisir au moment du paiement."
                   + (avecQuestion
                       ? " Une question ? Écrivez-nous à "
                         + "<a href=\"mailto:support@mimia.fr\" class=\"cFFC83D\" style=\"color:#FFC83D;font-weight:700;text-decoration:underline\">support@mimia.fr</a>."
                       : string.Empty)
                   + "</p>"
                   + "</td></tr></table>";
        }

        // ------------------------------------------------------------------ placement

        private static readonly Regex Paragraphe = new(@"<p\b[^>]*>(?<texte>.*?)</p\s*>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        /// <summary>La formule de fin : « À bientôt, », « Merci, », « Cordialement », « L’équipe Mimia »…</summary>
        private static readonly Regex FormuleDeFin = new(
            @"^\s*(?:[ÀA]\s+(?:très\s+)?bient[ôo]t|Merci(?:\s+[\p{L}’']+){0,4}\s*,|Cordialement|Bien\s+à\s+vous|Belle\s+journée|L[’']équipe\s+Mimia)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex FinDuCorps = new(@"</body\s*>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.RightToLeft);

        /// <summary>
        /// Place le bloc dans un courriel composé (valeurs du gabarit « diffusion ») : dans le HTML complet s'il y en a un,
        /// sinon dans le corps. Juste avant le DERNIER paragraphe qui commence par une formule de fin, sinon en fin de corps
        /// (HTML complet : juste avant `&lt;/body&gt;`, dans une colonne centrée de 600 px).
        /// </summary>
        public static void Inserer(IDictionary<string, string> valeurs, string bloc)
        {
            if (valeurs.TryGetValue(HtmlComplet.Cle, out var html) && !string.IsNullOrEmpty(html))
            {
                valeurs[HtmlComplet.Cle] = InsererAvantLaFin(html, bloc, true);
                return;
            }

            valeurs.TryGetValue("corpsMessage", out var corps);
            valeurs["corpsMessage"] = InsererAvantLaFin(corps ?? string.Empty, bloc, false);
        }

        /// <summary>Le HTML avec le bloc placé avant la formule de fin (voir <see cref="Inserer"/>).</summary>
        public static string InsererAvantLaFin(string html, string bloc, bool documentComplet)
        {
            Match? fin = null;
            foreach (Match p in Paragraphe.Matches(html))
            {
                var texte = WebUtility.HtmlDecode(Regex.Replace(p.Groups["texte"].Value, "<[^>]*>", " "));
                if (FormuleDeFin.IsMatch(texte)) fin = p;
            }

            if (fin is not null) return html.Insert(fin.Index, bloc);

            if (documentComplet)
            {
                var corps = FinDuCorps.Match(html);
                var colonne = "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr><td align=\"center\" style=\"padding:0 16px\">"
                              + "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"max-width:600px\"><tr><td>"
                              + bloc + "</td></tr></table></td></tr></table>";
                return corps.Success ? html.Insert(corps.Index, colonne) : html + colonne;
            }

            return html + bloc;
        }
    }
}
