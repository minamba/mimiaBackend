using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// L'ÉLÈVE VIENT DE DONNER UN RÉSULTAT — relevé par Camara le 19/09/2026 :
    /// « il arrive même pas à faire des calculs simples, je lui donne la réponse
    /// et il me dit que c'est faux alors qu'il se trompe ».
    ///
    /// CE QUI S'EST PASSÉ, EN BASE. « Si je te donne 3 dans la machine qui
    /// multiplie par 2 ? » — « six ». Réponse : « Presque ! 3 fois 2, ça donne
    /// quoi ? ». Puis « dix » pour 5 × 2 : « tu es sûr que c'est 10 ? ». Les deux
    /// réponses du professeur tiennent en 47 et 86 jetons, réflexion comprise :
    /// il n'a RIEN vérifié. En effort moyen, la réflexion adaptative saute ce que
    /// le modèle croit trivial — et c'est précisément là qu'il répond de travers.
    ///
    /// LA RÈGLE EXISTAIT : « Avant de dire que c'est faux, vérifie que c'est
    /// faux », dans le noyau, avec un exemple presque identique. Mais à des
    /// milliers de lignes du message qu'il est en train de lire. Le serveur, lui,
    /// voit qu'un nombre vient d'arriver : il le dit au tour même, juste à côté
    /// de la réponse — la dernière chose lue avant d'écrire.
    /// </summary>
    public static partial class ReponseChiffree
    {
        /// <summary>
        /// Un chiffre, ou un nombre écrit en toutes lettres par la reconnaissance
        /// vocale — « six », « dix », « trois quarts ». « un » et « une » sont
        /// exclus : trop fréquents comme articles pour signaler un résultat.
        /// </summary>
        [GeneratedRegex(
            @"\d|(?<!\p{L})(?:z[ée]ro|deux|trois|quatre|cinq|six|sept|huit|neuf|dix|onze|douze|treize"
            + @"|quatorze|quinze|seize|vingt|trente|quarante|cinquante|soixante|cent|mille|million"
            + @"|moiti[ée]|demi|tiers|quarts?)(?!\p{L})",
            RegexOptions.IgnoreCase)]
        private static partial Regex Nombre();

        /// <summary>
        /// Vrai quand le message de l'élève porte un nombre. Les faits entre
        /// crochets que l'application accroche au message sont écartés : un
        /// « [Nous sommes le 19 septembre] » n'est pas une réponse.
        /// </summary>
        public static bool Contient(string? messageEleve)
        {
            if (string.IsNullOrWhiteSpace(messageEleve)) return false;

            var dit = Regex.Replace(messageEleve, @"\[[^\]]*\]", " ");
            return Nombre().IsMatch(dit);
        }

        /// <summary>
        /// Le rappel, en cours ordinaire. Court : il part non mis en cache à
        /// chaque réponse chiffrée, soit une fraction de centime.
        /// </summary>
        public const string Rappel =
            "[SA RÉPONSE CONTIENT UN RÉSULTAT. AVANT de dire si c'est juste ou faux, "
            + "refais le calcul toi-même, étape par étape. Un « presque », un « tu es sûr ? » "
            + "ou un « vérifions » posé sur une réponse JUSTE lui apprend à douter de ce qu'il "
            + "sait. Si c'est juste, dis-le franchement : « oui, c'est ça ».]";

        /// <summary>
        /// LE MÊME RAPPEL, AVEC LA VALEUR DES NOMBRES DITS EN LETTRES — Camara, le 11/11/2026, voir
        /// <c>NombresEnLettres</c>. Le 09/11, « Soixante-treize. », juste, a reçu « Pas tout à fait ! Après
        /// soixante-douze, on dit soixante-treize… Oh pardon, en fait tu as raison » : le professeur plaquait la
        /// formule de ses tours précédents avant de comparer. Il a ici le nombre en chiffres, et l'ordre : comparer,
        /// PUIS seulement choisir son premier mot. Sans nombre en lettres, c'est le rappel d'avant, inchangé.
        /// </summary>
        public static string RappelPour(string? messageEleve)
        {
            var valeurs = NombresEnLettres.Valeurs(Regex.Replace(messageEleve ?? string.Empty, @"\[[^\]]*\]", " "));
            if (valeurs is null) return Rappel;

            return "[SA RÉPONSE CONTIENT UN RÉSULTAT. Il a dit : " + valeurs + ". AVANT ton premier mot, "
                + "compare ce nombre à la réponse que TU attends, calcul refait étape par étape. S'il est juste, "
                + "ta réponse COMMENCE par « Oui » — jamais « pas tout à fait », « presque », « non » ou « tu es "
                + "sûr ? » devant une réponse juste, et ne reprends pas la formule de tes messages précédents : "
                + "chaque réponse se juge à neuf.]";
        }

        /// <summary>
        /// SA RÉPONSE, PUIS UNE DEMANDE — signalement #85 (Adam, CE1, 25/11/2026). « 10. Maintenant donne-moi un petit
        /// problème » : Nora a posé le problème sans valider le 10 (le juge avait pourtant dit JUSTE). Puis « 7. Tu peux
        /// m'en donner un plus dur, en deux étapes ? » au problème des billes (4 + 3) : « Oui, 10 c'est tout bon, bravo ! ».
        /// Aucun verdict du code sur un problème en mots, et le rappel ne disait pas QUELLE question juger : elle a repris
        /// le 10 jamais validé du calcul resté au tableau. Même chose le même jour : « Ça fait 2 euros 50. Question : un
        /// cube, ça a bien 4 faces ? » → réponse sur le cube, le 2 euros 50 (juste) jamais validé.
        /// Une demande ou une question ajoutée : un « ? », un verbe de demande à l'impératif (« donne-moi », « pose-moi »),
        /// « tu peux / tu pourrais / tu veux », « un autre », « encore un », « plus dur », « question ».
        /// </summary>
        [GeneratedRegex(
            @"\?|(?<!\p{L})(?:donne|pose|propose|montre|explique|dis|fais|passe|redonne)[- ]?(?:moi|nous)(?!\p{L})"
            + @"|(?<!\p{L})tu (?:peux|pourrais|veux|voudrais)(?!\p{L})"
            + @"|(?<!\p{L})(?:un autre|une autre|encore une?|plus dur|plus difficile|question)(?!\p{L})",
            RegexOptions.IgnoreCase)]
        private static partial Regex Demande();

        /// <summary>
        /// Le complément du rappel (ou du verdict du code) quand l'élève ajoute une demande ou une question à sa réponse ;
        /// vide sinon (aucun jeton de plus sur une réponse seule). Jamais pendant un contrôle : il n'y a pas de verdict.
        /// <paramref name="avecVerdict"/> : le code a déjà jugé la réponse (fait « Vérifié par l'application » juste avant).
        /// </summary>
        public static string SiDemande(string? messageEleve, bool avecVerdict)
        {
            if (!Contient(messageEleve)) return string.Empty;
            var dit = Regex.Replace(messageEleve!, @"\[[^\]]*\]", " ");
            if (!Demande().IsMatch(dit)) return string.Empty;

            return avecVerdict
                ? "\n\n[IL A AUSSI DEMANDÉ OU POSÉ AUTRE CHOSE dans ce message. Ton message COMMENCE par le verdict "
                    + "ci-dessus sur sa réponse ; ENSUITE seulement, réponds à sa demande ou à sa question. Ne saute "
                    + "jamais le verdict.]"
                : "\n\n[IL A AUSSI DEMANDÉ OU POSÉ AUTRE CHOSE dans ce message. Si ce message répond à ta dernière "
                    + "question, donne D'ABORD ton verdict sur la réponse qu'il vient de donner ICI, jugée sur la question "
                    + "de TON DERNIER message — pas sur un exercice d'avant, ni sur ce qui reste au tableau. Si elle est "
                    + "juste, dis « Oui » en reprenant SA réponse de ce message, jamais celle d'un tour précédent. ENSUITE "
                    + "seulement, réponds à sa demande ou à sa question. Ne saute jamais le verdict.]";
        }

        /// <summary>
        /// Pendant un contrôle, le professeur ne dit ni juste ni faux : il note.
        /// Il doit pourtant noter juste — le même calcul, sans verdict prononcé.
        /// </summary>
        public const string RappelExerciceType =
            "[SA RÉPONSE CONTIENT UN RÉSULTAT. SI c'est une réponse à l'EXERCICE TYPE au tableau, tapée au lieu "
            + "d'être envoyée en photo : tu ne dis NI juste NI faux — aucun « oui », « c'est ça », « exact », « juste », "
            + "« bravo », ni « non » ou « presque » — même si elle te semble juste, même pour une seule des questions. "
            + "Elle se corrige sur la photo de son cahier, avec le barème : demande-la-lui, avec [DEMANDE_DOCUMENT]. "
            + "SINON (pas d'exercice type en cours) : refais le calcul toi-même, étape par étape, avant de juger.]";

        /// <summary>
        /// Pendant un contrôle, le professeur ne dit ni juste ni faux : il note.
        /// Il doit pourtant noter juste — le même calcul, sans verdict prononcé.
        /// </summary>
        public const string RappelControle =
            "[SA RÉPONSE CONTIENT UN RÉSULTAT : refais le calcul toi-même avant de "
            + "le noter. Tu ne lui dis toujours pas si c'est juste.]";
    }
}
