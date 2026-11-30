using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// UNE FAUTE DE FRANÇAIS QUE LE PROFESSEUR SE RECOPIE — Camara, le
    /// 04/10/2026, en anglais : « la prof dit une phrase qui ne veut rien dire
    /// en français : "je te réécoute l'histoire" ».
    ///
    /// CE QUI S'EST PASSÉ, EN BASE. À la reprise d'une compréhension orale,
    /// Marine a écrit « Je te la réécoute » le 28/09, puis « je te réécoute
    /// l'histoire » la séance suivante, puis encore le 04/10. La première fois
    /// est une faute du modèle — il confond celui qui LIT et celui qui ÉCOUTE.
    /// Les suivantes sont une imitation : ses propres messages sont dans la
    /// fenêtre d'historique, et il reprend sa formule.
    ///
    /// La consigne de l'exercice dit désormais la bonne tournure. Mais une
    /// consigne ne vaut pas un fait, et ici le fait, c'est l'historique : tant
    /// que la phrase fautive y figure, elle reviendra. On la corrige donc là où
    /// elle se propage — dans le texte enregistré, et dans l'historique relu —
    /// par une règle étroite, qui ne touche à rien d'autre.
    ///
    /// ÉTROITE, PARCE QUE « JE TE RÉÉCOUTE » SEUL EST JUSTE : « redis-le, je te
    /// réécoute » veut bien dire que le professeur écoute l'élève. La faute,
    /// c'est le COMPLÉMENT : « je te LA réécoute », « je te réécoute
    /// L'HISTOIRE ». Seules ces deux formes sont réécrites.
    /// </summary>
    public static partial class TournuresFautives
    {
        /// <summary>« je te la réécoute », « je vous le réécoute ».</summary>
        [GeneratedRegex(@"\b(?<je>[Jj]e)\s+(?<a>te|vous)\s+(?<quoi>la|le|les)\s+réécoute\b")]
        private static partial Regex AvecPronom();

        /// <summary>« je te réécoute l'histoire », « je te réécoute ce passage ».</summary>
        [GeneratedRegex(
            @"\b(?<je>[Jj]e)\s+(?<a>te|vous)\s+réécoute(?=\s+(?:l['’]|le\s|la\s|les\s|ce\s|cet\s|cette\s|ces\s|ton\s|ta\s|tes\s|un\s|une\s|tout\s|toute\s))")]
        private static partial Regex AvecComplement();

        /// <summary>
        /// #100 KO lot 8 (🟡 d'Adam, Lucía) : « Je réécoute le texte sur Marta, écoute bien : » — c'est le professeur qui
        /// relit, pas l'élève. Sans « te » et devant un article ou un démonstratif seulement (« je réécoute ta phrase »
        /// peut être juste : le professeur réécoute l'élève).
        /// </summary>
        [GeneratedRegex(
            @"\b(?<je>[Jj]e)\s+réécoute(?=\s+(?:l['’]|le\s|la\s|les\s|ce\s|cet\s|cette\s|ces\s|un\s|une\s|tout\s|toute\s))")]
        private static partial Regex SansPronom();

        /// <summary>
        /// LA QUESTION DE LA SUITE SANS SON SUJET — Minamba, le 21/11/2026, signalement #53 (point mineur d'Adam) :
        /// « Et après 74, ça vient ? », à l'écrit comme à l'oral, au lieu de « qu'est-ce qui vient ? ». C'est le
        /// modèle qui l'écrit ainsi (aucun filtre ne retire de mots ici), et il se recopie. Règle étroite : seulement
        /// juste après « après / avant » + trois mots au plus et une virgule, et seulement devant le « ? ».
        /// </summary>
        [GeneratedRegex(@"(?<=(?<!\p{L})(?:[Aa]près|[Aa]vant)(?:\s+[\p{L}\d'’-]+){1,3}\s*,\s*)ça\s+vient(?=\s*\?)")]
        private static partial Regex CaVient();

        /// <summary>
        /// LES ÉLISIONS DE L'ORAL FAMILIER — contrôle d'Omar sur le lot groupé v3 (89f010e, point 5 ; bout en bout QE2, conv. de
        /// test 1155, tour 1) : « je veux que tu m'dises le mot anglais que t'entends », « Qu'est-ce que t'entends ? ». Un
        /// professeur écrit « me dises », « tu entends ». Étroit : « m' » devant une consonne (« m'dises ») ; « t' » SUJET
        /// devant entends / écoutes / as entendu (« que t'entends ») — jamais « je t'entends », « il t'écoute », « ne
        /// t'entends » (« te » complément, juste).
        /// </summary>
        [GeneratedRegex(@"\b(?<m>[Mm])['’](?=[bcdfgjklmnpqrstvwxzç]\p{L})")]
        private static partial Regex MeElide();

        [GeneratedRegex(@"(?<!\b(?:[Jj]e|[Ii]l|[Ee]lle|[Oo]n|[Nn]ous|[Vv]ous|[Ii]ls|[Ee]lles|[Nn]e|[Qq]ui|[Ll]e|[Ll]a|[Ll]es)\s+)\b(?<t>[Tt])['’](?=(?:entends|écoutes|ecoutes|as\s+entendu)\b)")]
        private static partial Regex TuElide();

        /// <summary>
        /// LES TEMPS ESPAGNOLS FRANCISÉS — retest KO #99 (Adam, 30/11/2026) : « prétérito indefinido » trois fois en trois
        /// tours, malgré la consigne « sans accent français ». « prétérito » / « indéfinido » n'existent dans aucune des deux
        /// langues (français : prétérit ; espagnol : pretérito, indefinido) : réécriture sûre, partout.
        /// </summary>
        [GeneratedRegex(@"(?<!\p{L})(?<p>[Pp])r[ée]t[ée]rito(?!\p{L})")]
        private static partial Regex PreteritoFrancise();

        [GeneratedRegex(@"(?<=(?<!\p{L})[Pp]ret[ée]rito\s+)(?<i>[Ii])nd[ée]f[ií]nido(?!\p{L})")]
        private static partial Regex IndefinidoFrancise();

        public static string Corriger(string? texte)
        {
            if (string.IsNullOrEmpty(texte)) return texte ?? string.Empty;

            if (texte.Contains("rito", StringComparison.Ordinal))
            {
                texte = PreteritoFrancise().Replace(texte, "${p}retérito");
                texte = IndefinidoFrancise().Replace(texte, "${i}ndefinido");
            }

            if (texte.Contains("ça vient", StringComparison.Ordinal)) texte = CaVient().Replace(texte, "qu'est-ce qui vient");
            if (texte.Contains('\'') || texte.Contains('’'))
            {
                texte = MeElide().Replace(texte, m => (m.Groups["m"].Value == "M" ? "Me" : "me") + " ");
                texte = TuElide().Replace(texte, m => (m.Groups["t"].Value == "T" ? "Tu" : "tu") + " ");
            }
            if (!texte.Contains("réécoute", StringComparison.Ordinal)) return texte;

            var corrige = AvecPronom().Replace(texte, "${je} ${a} ${quoi} fais réécouter");
            corrige = AvecComplement().Replace(corrige, "${je} ${a} fais réécouter");
            return SansPronom().Replace(corrige, "${je} te fais réécouter");
        }
    }
}
