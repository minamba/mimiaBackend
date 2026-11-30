using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// IL RENVOIE SON TEXTE CORRIGÉ : ON LE RELIT EN ENTIER, ON NE LE CORRIGE PAS À SA PLACE — signalement #89 (Adam,
    /// 25/11/2026, CE1, rédaction) : « le chat se reveil et il mange sa pâté. il et content » ; le professeur fait corriger
    /// « et » → « est », l'élève renvoie « le chat se reveil et il mange sa pâté. il est content », et le professeur répond
    /// « « Le chat se réveille et il mange sa pâtée. Il est content. » C'est tout juste maintenant ! ». Quatre fautes
    /// jamais vues par l'enfant, écrites juste à sa place.
    ///
    /// La cause : le professeur ne vérifie que la faute qu'il venait de pointer, puis « valide » en recopiant sa propre
    /// version propre. La règle « ne réécris jamais un texte à la place de l'élève » est dans le prompt du français, loin
    /// derrière ; et la phrase renvoyée (12 mots) déclenchait en plus <see cref="ReponseCourte"/>, qui pousse vers un
    /// « Oui » d'entrée.
    ///
    /// PORTÉE GÉNÉRIQUE : tout professeur qui fait corriger un texte écrit (rédaction, phrase, anglais…) peut le faire.
    /// Le code ne sait pas juger l'orthographe d'un texte libre ; il sait reconnaître qu'un message de l'élève est une
    /// NOUVELLE VERSION de son message précédent (mêmes mots, à quelques retouches près), et c'est là seulement que le
    /// rappel part, juste à côté du message. Court, non mis en cache : une fraction de centime, et seulement sur ces tours.
    /// Sans les mots « dictée », « écoute », « conversation », « copie » (voir DetecteurExercicesLangue et CopieAuTableau).
    /// </summary>
    public static partial class NouvelleVersionDuTexte
    {
        public const string Rappel =
            "[IL RENVOIE SON TEXTE RETOUCHÉ : relis-le EN ENTIER, mot par mot, comme un texte neuf — orthographe, accents, "
            + "accords, majuscule en début de phrase, point final —, pas seulement la faute que tu venais de pointer. "
            + "Dis d'abord ce qu'il a bien corrigé. S'il reste une faute, tu lui montres OÙ chercher (le mot, ou le genre "
            + "de faute) et il corrige lui-même : une faute à la fois. N'écris JAMAIS la version corrigée de son texte, ni "
            + "dans ta phrase ni au tableau. « C'est tout juste » seulement s'il ne reste plus AUCUNE faute.]";

        /// <summary>Moins de mots, c'est une réponse, pas un texte : <see cref="ReponseCourte"/> s'en occupe.</summary>
        private const int MotsMin = 6;

        /// <summary>Part des mots de chaque version retrouvés dans l'autre.</summary>
        private const double Ressemblance = 0.6;

        [GeneratedRegex(@"\p{L}+|\d+")]
        private static partial Regex Mot();

        [GeneratedRegex(@"\[[^\]]*\]")]
        private static partial Regex FaitEntreCrochets();

        /// <summary>
        /// #89 v2 (Ismail, 29/11) : comme #87 v2, le rappel CÈDE au rappel d'exercice type (#90 : pas de verdict sur une
        /// réponse tapée) et à une copie au tableau déjà jugée par le code (#88 : son verdict suffit, pas de consigne
        /// contradictoire). Le builder passe <c>exercicesTypeEnJeu</c> et <c>longueurApresCopie is not null</c>.
        /// </summary>
        public static bool Concerne(string? messageEleve, string? precedentDeLEleve, bool exercicesTypeEnJeu, bool copieDejaJugee)
            => !exercicesTypeEnJeu && !copieDejaJugee && Concerne(messageEleve, precedentDeLEleve);

        /// <summary>
        /// Le message de l'élève (au moins 6 mots, sans « ? ») reprend son message précédent à quelques retouches
        /// près : au moins 60 % des mots de chacun se retrouvent dans l'autre (sans tenir compte des majuscules ni
        /// des accents, qui sont justement ce qu'il retouche). Les faits entre crochets accrochés par l'application
        /// sont écartés.
        /// </summary>
        public static bool Concerne(string? messageEleve, string? precedentDeLEleve)
        {
            var actuel = Mots(messageEleve, refuserQuestion: true);
            var avant = Mots(precedentDeLEleve, refuserQuestion: false);
            if (actuel is null || avant is null) return false;

            var setAvant = avant.ToHashSet();
            var setActuel = actuel.ToHashSet();
            var communsActuel = actuel.Count(setAvant.Contains) / (double)actuel.Count;
            var communsAvant = avant.Count(setActuel.Contains) / (double)avant.Count;
            return communsActuel >= Ressemblance && communsAvant >= Ressemblance;
        }

        // ------------------------------------------------------------------ #89 KO lot 4 : le PREMIER envoi du texte

        /// <summary>
        /// #89 KO au retest du lot 4 (Adam, 30/11/2026, CE1) : « Je voudrais écrire la suite d'une petite histoire sur un
        /// chat, je l'écris et tu m'aides à corriger. » puis « le chat se reveil et il mange sa pâté. il et content » →
        /// « Le chat se réveille et il mange sa pâtée. Il est content. Très bien écrit, il n'y a plus de faute ! », et la
        /// phrase suivante (« aprés il va dormire dans son panié ») → recopiée propre + « Bien écrit ! ». Le rappel
        /// ci-dessus ne partait jamais : aucun de ces messages n'est une NOUVELLE VERSION du précédent. Ici, le code
        /// reconnaît l'autre forme du même moment : il a DEMANDÉ qu'on l'aide à corriger ce qu'il écrit, et il envoie un
        /// texte. Même coût : une fraction de centime, sur ces tours seulement.
        /// </summary>
        public const string RappelTexteACorriger =
            "[IL T'ENVOIE SON TEXTE POUR QUE TU L'AIDES À LE CORRIGER : ce n'est pas une réponse à valider. Relis-le EN "
            + "ENTIER, mot par mot — orthographe, accents, accords, majuscule en début de phrase, point final. N'écris JAMAIS "
            + "la version corrigée de son texte, ni dans ta phrase ni au tableau. S'il reste une faute, tu lui montres OÙ "
            + "chercher (le mot, ou le genre de faute) et il corrige lui-même : une faute à la fois. Ni « bien écrit » ni "
            + "« plus de faute » tant qu'il en reste une.]";

        /// <summary>Combien de ses messages (celui du tour compris) on remonte pour retrouver sa demande.</summary>
        public const int MessagesDeLaDemande = 4;

        // « tu m'aides à corriger », « corrige mon texte », « la correction », « regarde mes fautes ». Pas « faute » au
        // singulier : « c'est pas ma faute » n'est pas une demande.
        [GeneratedRegex(@"\bcorrig\w*|\bcorrection\b|\bfautes\b", RegexOptions.IgnoreCase)]
        private static partial Regex DemandeDeCorrection();

        // « ne me corrige pas », « sans corriger », « pas besoin de corriger », « n'corrige pas » : le contraire.
        [GeneratedRegex(@"(?:\bne|\bn['’]|\bsans|\bpas)\s+(?:\w+['’]?\s*){0,3}corrig|corrig\w*\s+pas\b", RegexOptions.IgnoreCase)]
        private static partial Regex RefusDeCorrection();

        // La dictée, la copie et l'écoute ont leur propre correction (tableau numéroté, CopieAuTableau, DetecteurExercicesLangue).
        // #89 v2 (Ismail) : seulement quand c'est l'OBJET de la correction, dans la même phrase — « corrige ma dictée »,
        // « les fautes de ma copie », « ma dictée, tu peux la corriger », « une copie à corriger ». Pas une phrase de
        // clôture : « On laisse la dictée. Je l'écris et tu m'aides à corriger. » reste une demande.
        [GeneratedRegex(@"(?:\bcorrig\w*|\bcorrection|\bfautes)[^.!?;\n]{0,25}?(?:dict[ée]e|\bcopie|[ée]coute)"
            + @"|(?:dict[ée]e|\bcopie|[ée]coute)\w*(?:[^.!?;\n]{0,25}?\b(?:la|le|les|l['’])\s*|\s+à\s+)corrig",
            RegexOptions.IgnoreCase)]
        private static partial Regex AutreCorrection();

        private static bool DemandeLaCorrection(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return false;
            var dit = FaitEntreCrochets().Replace(message, " ");
            return DemandeDeCorrection().IsMatch(dit) && !RefusDeCorrection().IsMatch(dit) && !AutreCorrection().IsMatch(dit);
        }

        /// <summary>
        /// Il envoie un texte (au moins 6 mots, sans « ? ») et il a demandé, dans ce message ou l'un de ses
        /// <see cref="MessagesDeLaDemande"/> derniers, qu'on l'aide à corriger ce qu'il écrit. Si la demande est DANS le
        /// message (« corrige : le chat… »), seul ce qui suit les deux-points ou le retour à la ligne compte comme texte.
        /// <paramref name="precedentsDeLEleve"/> : ses messages d'avant, du plus ancien au plus récent.
        /// </summary>
        public static bool TexteACorriger(string? messageEleve, IReadOnlyList<string?> precedentsDeLEleve)
        {
            if (string.IsNullOrWhiteSpace(messageEleve)) return false;
            if (DemandeLaCorrection(messageEleve))
            {
                var dit = FaitEntreCrochets().Replace(messageEleve, " ");
                var coupe = dit.IndexOfAny(new[] { ':', '\n' });
                return coupe >= 0 && Mots(dit[(coupe + 1)..], refuserQuestion: true) is not null;
            }

            if (Mots(messageEleve, refuserQuestion: true) is null) return false;
            return precedentsDeLEleve.TakeLast(MessagesDeLaDemande - 1).Any(DemandeLaCorrection);
        }

        /// <summary>Même cession que <see cref="Concerne(string?, string?, bool, bool)"/> (#90, #88).</summary>
        public static bool TexteACorriger(string? messageEleve, IReadOnlyList<string?> precedentsDeLEleve,
            bool exercicesTypeEnJeu, bool copieDejaJugee)
            => !exercicesTypeEnJeu && !copieDejaJugee && TexteACorriger(messageEleve, precedentsDeLEleve);

        private static List<string>? Mots(string? message, bool refuserQuestion)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;
            var dit = FaitEntreCrochets().Replace(message, " ").Trim();
            if (dit.Length == 0 || (refuserQuestion && dit.Contains('?'))) return null;
            var mots = Mot().Matches(dit).Select(m => SansAccent(m.Value.ToLowerInvariant())).ToList();
            return mots.Count >= MotsMin ? mots : null;
        }

        private static string SansAccent(string mot)
        {
            var sb = new StringBuilder(mot.Length);
            foreach (var c in mot.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
