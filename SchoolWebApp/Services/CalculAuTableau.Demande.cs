using System.Globalization;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// UNE DEMANDE N'EST PAS UNE RÉPONSE — Mins, le 25/11/2026, signalement #63 (Adam, CP, Maths, Nora, suite des nombres).
    /// Nora a demandé « Et après 10, qu'est-ce qui vient ? ». L'élève a écrit « On revient au nombre juste après 80 ?
    /// Demande-le-moi. ». Nora : « Pas encore, Adam, mais tu y es presque. On relit tout ensemble : 8, 9, 10... ». Le juge
    /// lisait le seul nombre du message (80) comme la réponse à « après 10 » et rendait FAUX, avec l'indice calculé et
    /// « PREMIÈRE erreur sur cette question » : l'enfant était jugé et perdait un essai. Toutes les formes de demande
    /// étaient jugées (« Tu peux me demander le nombre juste après 80 ? » aussi, et « … après 11 ? » était même JUSTE).
    ///
    /// Une PHRASE de l'élève qui COMMENCE par une demande adressée au professeur (« demande-moi », « pose-moi »,
    /// « tu peux me demander », « je voudrais que tu me demandes », « on revient à », « revenons à »…) n'est pas une
    /// réponse : on la retire. S'il reste un nombre, c'est lui la réponse, jugée comme avant (« 11. Tu peux me demander un
    /// autre nombre ? »). Sinon, verdict <see cref="Jugement.Demande"/> : ni juste ni faux, pas un essai, et le fait dit au
    /// professeur d'accepter la demande ou de la remettre à juste après, puis de reposer sa question. « Demande-le-moi »
    /// (pronom, sans nombre) renvoie à la question qui le précède (« Le nombre juste après 80 ? Demande-le-moi. »).
    ///
    /// La demande doit être en TÊTE de phrase (après « et », « alors », « bon », « s'il te plaît »… ou une apostrophe
    /// « Nora, ») : « C'est 11, redemande-moi si je me trompe. » reste la réponse 11. Une phrase avec « = » dit un résultat
    /// (« On refait : 4 + 3 = 7 »), et « demande-moi pas » n'est pas une demande. Commun à tous les professeurs (portée
    /// générique) : c'est le juge commun qui se trompait, pour tous les types de question.
    /// </summary>
    public static partial class CalculAuTableau
    {
        // Ce qui peut précéder la demande en tête de phrase : « et », « alors », « s'il te plaît », « Nora, »… Une apostrophe
        // (un mot suivi d'une virgule) reste dans la réponse : « Onze, tu peux me demander un autre ? » garde « Onze ».
        private const string TeteDeDemande =
            @"^(?<tete>\s*(?:(?:et|alors|bon|ok|okay|oh|euh|mais|maintenant|non|oui|s['’]il\s+te\s+pla[iî]t|stp|svp)(?!\p{L})\s*,?\s*|\p{L}+\s*,\s*)*)";

        private const string Pronom = @"(?:le|la|les|l['’])";

        /// <summary>La demande en tête de phrase ; le groupe « renvoi » porte un pronom (« demande-le-moi », « tu peux me le
        /// demander ») qui peut renvoyer à la phrase d'avant.</summary>
        [GeneratedRegex(TeteDeDemande + @"(?<demande>"
            // « (re)demande(-le)-moi », « pose-la-moi », « donne-moi », « interroge-moi », « fais-moi » ; pas « demande-moi pas ».
            + @"(?:re)?(?:demande|pose|donne|interroge|fais)s?(?:[-\s]+(?<renvoi>" + Pronom + @"))?[-\s]+moi(?!\p{L})(?!\s*pas(?!\p{L}))"
            // « tu peux me (le) demander », « est-ce que tu pourrais me poser », « tu veux bien me donner ».
            + @"|(?:est[-\s]ce\s+(?:que|qu['’])\s*)?tu\s+(?:peux|pourrais|veux(?:\s+bien)?|voudrais|vas)\s+me\s+(?:(?<renvoi>" + Pronom + @")\s*)?(?:re)?(?:demander|poser|donner|faire|interroger)(?!\p{L})"
            // « peux-tu me poser », « pourrais-tu me demander ».
            + @"|(?:peux|pourrais|veux)[-\s]tu\s+me\s+(?:(?<renvoi>" + Pronom + @")\s*)?(?:re)?(?:demander|poser|donner|faire|interroger)(?!\p{L})"
            // « tu me (re)demandes … ? ».
            + @"|tu\s+me\s+(?:(?<renvoi>" + Pronom + @")\s*)?(?:re)?(?:demandes|poses|donnes|interroges)(?!\p{L})"
            // « je voudrais que tu me demandes », « j'aimerais bien que tu me poses ».
            + @"|(?:je\s+|j['’]\s*)(?:veux|voudrais|aimerais|pr[ée]f[èe]re(?:rais)?)\s+(?:bien\s+)?(?:que|qu['’])\s*tu\s+me\s+(?:(?<renvoi>" + Pronom + @")\s*)?(?:re)?(?:demandes|poses|donnes|interroges|fasses)(?!\p{L})"
            // « je veux revenir à 80 » (pas « je veux dire 11 »).
            + @"|(?:je\s+|j['’]\s*)(?:veux|voudrais|aimerais|pr[ée]f[èe]re(?:rais)?)\s+(?:bien\s+)?(?:revenir|retourner|refaire)(?!\p{L})"
            // « on revient au nombre… », « on peut revenir à », « on refait 4 + 3 ? » (pas « on passe à 11 ? », pas « on dit 11 »).
            + @"|on\s+(?:(?:peut|pourrait|va|doit)\s+)?(?:revient|revenir|retourne|retourner|refait|refaire)(?!\p{L})"
            // « et si on revenait à 80 ? », « revenons à 80 ».
            + @"|si\s+on\s+(?:revenait|retournait|refaisait)(?!\p{L})"
            + @"|(?:revenons|retournons|refaisons)(?!\p{L})"
            + @")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex DemandeEnTete();

        /// <summary>La phrase d'avant, quand « demande-le-moi » y renvoie : une question qui nomme ce qu'il faut demander
        /// (« Le nombre juste après 80 ? », « Et après 80 ? », « Un calcul avec 80 ? »).</summary>
        [GeneratedRegex(@"^\s*(?:le|la|les|l['’]|un|une|ce|cette|quel|quelle|et)(?!\p{L})[^?]*\?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex QuestionRenvoyee();

        /// <summary>
        /// Les phrases de demande retirées du message de l'élève : (ce qui reste à juger, true) quand au moins une phrase est
        /// une demande ; (message, false) sinon.
        /// </summary>
        private static (string Reste, bool Demande) SansLesDemandes(string reponse)
        {
            var phrases = Regex.Split(reponse.Trim(), @"(?<=[.!?…;\n])\s+").Where(p => p.Length > 0).ToList();
            var gardees = new List<string>();
            var demande = false;

            foreach (var phrase in phrases)
            {
                var m = DemandeEnTete().Match(phrase);
                if (!m.Success || phrase.Contains('='))
                {
                    gardees.Add(phrase);
                    continue;
                }

                demande = true;
                var tete = m.Groups["tete"].Value;

                // « Le nombre juste après 80 ? Demande-le-moi. » : la question d'avant est la demande, pas une réponse.
                var reste = phrase[(m.Groups["demande"].Index + m.Groups["demande"].Length)..];
                if (m.Groups["renvoi"].Success && !Regex.IsMatch(tete + reste, @"\d") && gardees.Count > 0
                    && QuestionRenvoyee().IsMatch(gardees[^1]))
                {
                    gardees.RemoveAt(gardees.Count - 1);
                }

                // Ce qui précède la demande (« Onze, … ») reste une réponse possible ; la demande et sa suite partent.
                if (tete.Trim().Length > 0) gardees.Add(tete);
            }

            return demande ? (string.Join(" ", gardees).Trim(), true) : (reponse, false);
        }

        /// <summary>La question ouverte, pour le fait d'une demande (jamais sa réponse).</summary>
        private static string? EnonceDe(Question q) =>
            q.Suite?.Enonce ?? q.Decomposition?.Enonce ?? q.Comparaison?.Enonce ?? q.Proposition?.Enonce
            ?? (q.Expression is null ? null : q.Expression + " = ?");

        /// <summary>Le verdict d'une demande : ni juste ni faux, pas un essai.</summary>
        private static Verdict VerdictDeDemande(string demande, Question? ouverte)
        {
            var enonce = ouverte is { } q ? EnonceDe(q) : null;
            var attendu = ouverte is { } o ? o.Suite is { } s ? s.Attendu.ToString(CultureInfo.InvariantCulture) : o.Resultat : "";
            var fait = enonce is null
                ? "[Vérifié par l'application : ce message de l'élève est une DEMANDE (« " + demande + " »), pas une réponse. "
                  + "Ne le juge pas : ni juste, ni faux, ni « bravo », ni « pas encore ». Réponds à sa demande.]"
                : "[Vérifié par l'application : ce message de l'élève est une DEMANDE (« " + demande + " »), pas une réponse à "
                  + "ta question « " + enonce + " ». Ne le juge pas : ni juste, ni faux, ni « bravo », ni « presque », ni « pas "
                  + "encore ». Ça ne compte pas comme un essai. Accepte sa demande, ou dis-lui gentiment que vous la ferez juste "
                  + "après ; dans ce cas, repose ta question, sans en donner la réponse.]";
            return new Verdict(enonce ?? "", attendu, demande, Jugement.Demande) { Consigne = fait };
        }
    }
}
