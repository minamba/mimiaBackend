using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LES FORMULATIONS PAR LESQUELLES UN ÉLÈVE ANNONCE QU'IL S'EN VA — copie conforme, motif par motif, de la liste
    /// <c>DEPARTS</c> du front (school_ia, <c>src/lib/storage/ardoise.js</c>, fonction <c>demandeArret</c>), avec la même
    /// normalisation (<c>normaliserPourDeparts</c> : accents retirés, apostrophes et traits d'union ramenés à l'espace,
    /// minuscules). Le front accepte [FIN_SEANCE] quand l'élève a écrit l'une d'elles ; le back
    /// (<see cref="FinPrematureeGarde"/>) doit laisser passer la MÊME clôture (#124, CORRIGER d'Ismail : « je suis
    /// fatigué », « j'en ai marre », « je pars »… étaient acceptés par le front mais coupés par le back).
    ///
    /// SOURCE UNIQUE : les deux dépôts ne partagent pas de fichier. Toute ligne ajoutée à DEPARTS (ardoise.js) doit être
    /// recopiée ici, dans le même ordre ; les tests <c>Signalement124DepartsDuFrontTests</c> rejouent chaque phrase.
    /// </summary>
    public static partial class DepartsDeLEleve
    {
        // Même ordre que DEPARTS (ardoise.js). Les \b du front (ASCII) et ceux de .NET se valent ici : le texte est
        // normalisé sans accents avant le test.
        [GeneratedRegex(
            @"\bj ?arrete\b|\bon arrete\b|\barretons\b"
            + @"|\b(arreter|quitter) (le cours|la seance|la lecon|ici|maintenant)\b"
            + @"|\bje (quitte|m arrete)\b"
            + @"|\bje (veux|vais|voudrais|prefere|souhaite) (bien )?(m ?arreter|arreter|quitter)(?! (de|d )) ?"
            + @"|\b(au revoir|a bientot|a plus|a demain|a la prochaine|bye|salut|ciao|tchao)\b"
            + @"|\bbonne (soiree|journee|nuit|fin de journee)\b|\bbon week ?end\b"
            + @"|\bbon (lundi|mardi|mercredi|jeudi|vendredi|samedi|dimanche|apres midi)\b|\bbonne (semaine|fin de semaine)\b|\bbonnes vacances\b"
            + @"|\bj ?ai (fini|termine|assez)\b|\bc ?est (fini|bon pour (moi|aujourd ?hui))\b"
            + @"|\bje (dois )?(y vais|pars|m ?en vais|dois partir|y aller)\b"
            + @"|\bon (continue|reprend|verra|se voit) (demain|la prochaine fois|plus tard)\b"
            + @"|\bje suis (fatigue|creve)\b|\bj ?en ai marre\b|\bstop\b"
            + @"|\bmerci (pour tout|beaucoup)\b",
            RegexOptions.CultureInvariant)]
        private static partial Regex Departs();

        /// <summary>Même résultat que <c>demandeArret(texte)</c> du front.</summary>
        public static bool DemandeArret(string? texte) =>
            !string.IsNullOrEmpty(texte) && Departs().IsMatch(Normaliser(texte));

        /// <summary>Même transformation que <c>normaliserPourDeparts</c> du front.</summary>
        public static string Normaliser(string texte)
        {
            var nfd = texte.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(nfd.Length);
            foreach (var c in nfd)
            {
                if (c >= '̀' && c <= 'ͯ') continue;
                sb.Append(c is '\'' or '’' or '`' or '-' ? ' ' : c);
            }
            return sb.ToString().ToLowerInvariant();
        }
    }
}
