using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// TAPER LE Ñ — signalement #100 (Adam, Espagnol 5e, 29/11/2026). « Je n'ai pas le ñ sur mon clavier, je l'ai copié.
    /// Comment je fais ? » → « Tu peux simplement écrire "anio" ou "n" tout seul », alors que Lucía venait d'expliquer
    /// qu'« ano » est un autre mot. Le professeur n'a pas de consigne sur le clavier et invente un contournement faux.
    ///
    /// Propre aux professeurs d'espagnol (collège-lycée et LLCER). Le fait ne part QUE quand l'élève parle d'une lettre
    /// espagnole qu'il ne sait pas taper : aucun jeton de plus sur les autres tours.
    /// </summary>
    public static partial class ClavierEspagnol
    {
        public const string Fait =
            "[IL PARLE DE TAPER UNE LETTRE ESPAGNOLE (ñ, accent). S'il ne sait pas la taper, donne-lui un VRAI moyen, en "
            + "une ou deux phrases : sur téléphone ou tablette, appui long sur « n » (ou sur la voyelle pour l'accent) ; sur "
            + "Windows, Alt maintenu + 164 AVEC LE PAVÉ NUMÉRIQUE pour ñ (Alt+165 pour Ñ ; á 160, é 130, í 161, ó 162, "
            + "ú 163) ; sans pavé numérique (portable), copier-coller « ñ » ou ajouter le clavier espagnol ; sur Mac, "
            + "Option + n, PUIS n. Le copier-coller est bien : s'il l'a fait, dis-le-lui. "
            + "JAMAIS « n », « ni », « nn » ou une autre lettre à la place du ñ : « ano » et « año » ne sont pas le même mot.]";

        /// <summary>
        /// #100 KO (retest du lot 5, 30/11/2026) : « Hablo un poco español. Je n'ai pas le ñ sur mon clavier, je l'ai
        /// copié. Comment je fais ? » — « Tu peux me la retaper […] avec le ñ cette fois ? ». Le ñ était là. Quand son
        /// message le contient déjà, on le dit au professeur.
        /// </summary>
        public const string DejaLa =
            "[LE ñ EST DÉJÀ DANS SON MESSAGE (tapé ou copié) : c'est réussi. Ne lui redemande PAS le ñ et ne lui fais pas "
            + "retaper sa phrase pour ça.]";

        /// <summary>Le fait du tour : <see cref="Fait"/>, plus <see cref="DejaLa"/> si son message contient déjà un ñ.</summary>
        public static string FaitPour(string? messageEleve)
        {
            var dit = Regex.Replace(messageEleve ?? "", @"\[[^\]]*\]", " ");
            return dit.Contains('ñ') || dit.Contains('Ñ') ? Fait + "\n" + DejaLa : Fait;
        }

        /// <summary>Une lettre espagnole : ñ, les mots « tilde », « eñe », ou les accents/signes nommés.</summary>
        [GeneratedRegex(@"ñ|(?<!\p{L})(?:tilde|e[nñ]e|accents?)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex Lettre();

        /// <summary>Le clavier, ou le fait de ne pas savoir / pouvoir la taper.</summary>
        [GeneratedRegex(
            @"clavier|teclado|(?<!\p{L})(?:tape[rsz]?|taper|copi[ée]e?s?|copier|coll[ée]e?s?|coller|"
            + @"(?:trouve|ai|a) pas (?:le|la|les|d.) ?(?:ñ|tilde|e[nñ]e|accents?))(?!\p{L})",
            RegexOptions.IgnoreCase)]
        private static partial Regex Clavier();

        public static bool Concerne(string? agentSlug, string? messageEleve)
        {
            if (agentSlug is not ("agent-espagnol" or "agent-llcer-espagnol")) return false;
            if (string.IsNullOrWhiteSpace(messageEleve)) return false;
            var dit = Regex.Replace(messageEleve, @"\[[^\]]*\]", " ");
            return Lettre().IsMatch(dit) && Clavier().IsMatch(dit);
        }
    }
}
