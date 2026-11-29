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
