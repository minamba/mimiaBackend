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
    ///
    /// v2 (contrôle d'Omar, 25/11) : la v1 retirait TOUTE la phrase, donc aussi la bonne réponse dite dans la même phrase
    /// (« Tu me demandes après 10, c'est 11 », « on refait 4 + 3 ça fait 7 ») : JUSTE devenait « Demande » et la réponse
    /// était cachée au professeur. La demande s'arrête maintenant au premier mot qui annonce une réponse suivi d'un nombre
    /// (« c'est », « ça fait », « donc », « égale », « je dirais », « : ») ; ce qui suit se juge comme avant, si la demande ne
    /// cite que des nombres de la question ouverte. « Donne-moi une seconde » n'est pas une demande. Élargi aussi : « tu
    /// peut », « jveux que tu me demandes », « je préférerais revenir », « Nora tu peux me demander » (sans virgule),
    /// « C'est quoi après 80 ? / Après 80 ? Demande-le-moi. ».
    ///
    /// v3 (contrôle d'Omar sur la v2) : une demande qui ne cite aucun nombre de la question ne libère une réponse qu'après
    /// « tu me demandes / tu me poses » (reformulation), jamais après un relatif (qui, que, dont, où) ni « d'avant » :
    /// « pose-moi : 20 + 1 », « Donne-moi un calcul où ça fait 10 », « On revient à celui d'avant c'est 80 » redeviennent des
    /// demandes (la v2 les jugeait FAUX). « Fais-moi confiance, c'est 11 » n'est pas une demande.
    /// </summary>
    public static partial class CalculAuTableau
    {
        // Ce qui peut précéder la demande en tête de phrase : « et », « alors », « s'il te plaît », « Nora, »… Une apostrophe
        // (un mot suivi d'une virgule) reste dans la réponse : « Onze, tu peux me demander un autre ? » garde « Onze ».
        private const string TeteDeDemande =
            @"^(?<tete>\s*(?:(?:et|alors|bon|ok|okay|oh|euh|mais|maintenant|non|oui|s['’]il\s+te\s+pla[iî]t|stp|svp)(?!\p{L})\s*,?\s*|\p{L}+\s*,\s*|\p{L}+\s+(?=tu\s+(?:peux|peut|pourrais|pourrait|veux|veut|voudrais|voudrait|vas)\s+me\s))*)";

        private const string Pronom = @"(?:le|la|les|l['’])";

        // v2 (sonde S10 d'Omar) : « donne-moi une seconde », « donne moi 2 secondes » demandent du temps, pas une question.
        private const string PasUneDuree =
            @"(?![-\s]+(?:(?:encore\s+)?(?:une|un|deux|trois|\d+|du|un\s+peu\s+de|le)\s+)?(?:secondes?|minutes?|instant|moment|temps)(?!\p{L}))";

        // v3 (sonde S5 d'Omar) : « fais-moi confiance, c'est 11 » est une réponse, pas une demande.
        private const string PasLaConfiance = @"(?![-\s]+confiance(?!\p{L}))";

        /// <summary>v3 (sonde W d'Omar) : un relatif (« un calcul qui égale 10 », « où ça fait 10 », « une question dont la
        /// réponse c'est 20 », « ce que c'est 10 + 1 ») ou « d'avant » (« la question d'avant : 80 ») : ce qui suit décrit
        /// l'objet demandé, ce n'est pas une réponse. v4 (contrôle d'Omar, sonde Z) : le relatif ne compte que dans la même
        /// proposition que le mot d'arrêt (aucune virgule jusqu'à lui) : « tu me demandes ce qui vient après, c'est 11 » reste
        /// une réponse ; « d'avant » compte partout.</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:(?:(?:qui|que|dont|où)(?!\p{L})|qu['’])[^,]*$|d['’]\s*avant(?!\p{L}))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex DecritLObjetDemande();

        /// <summary>v2 (sonde S d'Omar) : un mot qui annonce une réponse, dans la phrase de la demande (« Tu me demandes après
        /// 10, c'est 11 », « ok tu me demandes apres 10 donc 11 », « revenons à 4 + 3 : 7 »). La virgule seule ne compte
        /// pas : « Donne-moi des nombres plus grands, entre 20 et 30 » (corpus) reste une demande.</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:c['’\s]?est|[çcs]a\s+fait|donc|[ée]gale?s?|je\s+dirais|j['’]?\s*dirais|:)(?!\p{L})(?:\s*(?:bien|juste)(?!\p{L}))?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex AnnonceDeReponse();

        /// <summary>La demande en tête de phrase ; le groupe « renvoi » porte un pronom (« demande-le-moi », « tu peux me le
        /// demander ») qui peut renvoyer à la phrase d'avant.</summary>
        [GeneratedRegex(TeteDeDemande + @"(?<demande>"
            // « (re)demande(-le)-moi », « pose-la-moi », « donne-moi », « interroge-moi », « fais-moi » ; pas « demande-moi pas ».
            + @"(?:re)?(?:demande|pose|donne|interroge|fais)s?(?:[-\s]+(?<renvoi>" + Pronom + @"))?[-\s]+moi(?!\p{L})(?!\s*pas(?!\p{L}))" + PasUneDuree + PasLaConfiance
            // « tu peux me (le) demander », « est-ce que tu pourrais me poser », « tu veux bien me donner ».
            + @"|(?:est[-\s]ce\s+(?:que|qu['’])\s*)?tu\s+(?:peux|peut|pourrais|pourrait|veux(?:\s+bien)?|veut(?:\s+bien)?|voudrais|voudrait|vas)\s+me\s+(?:(?<renvoi>" + Pronom + @")\s*)?(?:re)?(?:demander|poser|donner|faire|interroger)(?!\p{L})"
            // « peux-tu me poser », « pourrais-tu me demander ».
            + @"|(?:peux|peut|pourrais|pourrait|veux)[-\s]tu\s+me\s+(?:(?<renvoi>" + Pronom + @")\s*)?(?:re)?(?:demander|poser|donner|faire|interroger)(?!\p{L})"
            // « tu me (re)demandes … ? » ; v3 : « tu me demandes / tu me poses » reformule la question ouverte (groupe « reformule »).
            + @"|(?<reformule>tu\s+me\s+(?:(?<renvoi>" + Pronom + @")\s*)?(?:re)?(?:demandes|poses))(?!\p{L})"
            + @"|tu\s+me\s+(?:(?<renvoi>" + Pronom + @")\s*)?(?:re)?(?:donnes|interroges)(?!\p{L})"
            // « je voudrais que tu me demandes », « j'aimerais bien que tu me poses ».
            + @"|(?:je\s+|j['’]?\s*)(?:veux|voudrais|aimerais|pr[ée]f[èée]re(?:rais)?)\s+(?:bien\s+)?(?:que|qu['’])\s*tu\s+me\s+(?:(?<renvoi>" + Pronom + @")\s*)?(?:re)?(?:demandes|poses|donnes|interroges|fasses)(?!\p{L})"
            // « je veux revenir à 80 » (pas « je veux dire 11 »).
            + @"|(?:je\s+|j['’]?\s*)(?:veux|voudrais|aimerais|pr[ée]f[èée]re(?:rais)?)\s+(?:bien\s+)?(?:revenir|retourner|refaire)(?!\p{L})"
            // #63 rouvert (retest lot 16) : « Je voudrais (plutôt) faire la suite après 9 » demande une ACTIVITÉ (pas « je veux dire 11 »).
            + @"|(?:je\s+|j['’]?\s*)(?:veux|voudrais|aimerais|pr[ée]f[èée]re(?:rais)?)\s+(?:(?:bien|plut[oô]t)\s+)*(?:faire|travailler|jouer|continuer|passer|commencer|recommencer)(?!\p{L})"
            // « on revient au nombre… », « on peut revenir à », « on refait 4 + 3 ? » (pas « on passe à 11 ? », pas « on dit 11 »).
            + @"|on\s+(?:(?:peut|pourrait|va|doit)\s+)?(?:revient|revenir|retourne|retourner|refait|refaire)(?!\p{L})"
            // « et si on revenait à 80 ? », « revenons à 80 ».
            + @"|si\s+on\s+(?:revenait|retournait|refaisait)(?!\p{L})"
            + @"|(?:revenons|retournons|refaisons)(?!\p{L})"
            + @")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex DemandeEnTete();

        /// <summary>
        /// #63 ROUVERT — Minsu, le 04/12/2026 (retest lot 16, Adam, CP, Nora) : « Je voudrais faire la suite des nombres,
        /// qu'est-ce qui vient après 9 ? » et « Je voudrais plutôt faire la suite après 9, qu'est-ce qui vient après 9 ? »
        /// n'étaient lus ni comme une demande ni comme une réponse : aucun verdict, et le rappel « SA RÉPONSE CONTIENT UN
        /// RÉSULTAT » est parti → « Oui, bravo Adam, c'est bien 81 ! », « Oui, 63, c'est bien ça » (nombres jamais écrits).
        /// Une phrase de l'élève qui finit par « ? » et qui DEMANDE un nombre (« qu'est-ce qui / que », « c'est quoi »,
        /// « quel nombre », « combien », « on dit quoi », « quoi après ») est une question, pas une réponse : on la retire,
        /// comme une demande. Sauf si elle finit par une réponse proposée (« Après 10, qu'est-ce qui vient, 11 ? »,
        /// « … c'est 11 ? ») : là le nombre reste à juger. « Est-ce que c'est 81 ? » et « C'est 81 ? » ne sont pas visés.
        /// </summary>
        [GeneratedRegex(@"^(?=.*\?\s*$)(?=.*(?<!\p{L})(?:qu['’]est[-\s]ce\s+(?:qui|que|qu['’])|c['’\s]?est\s+quoi|quel(?:le)?s?\s+(?:nombre|chiffre|est|vient)|combien|on\s+dit\s+quoi|(?:vient|fait|donne)\s+quoi|quoi\s+(?:apr[eè]s|avant))(?!\p{L}))(?!.*(?:,|c['’\s]?est|[çcs]a\s+fait|[ée]gale?s?|=)\s*\d+\s*\?\s*$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
        private static partial Regex QuestionDeLEleve();

        /// <summary>Le premier mot interrogatif d'une <see cref="QuestionDeLEleve"/> (mêmes formes).</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:qu['’]est[-\s]ce\s+(?:qui|que|qu['’])|c['’\s]?est\s+quoi|quel(?:le)?s?\s+(?:nombre|chiffre|est|vient)|combien|on\s+dit\s+quoi|(?:vient|fait|donne)\s+quoi|quoi\s+(?:apr[eè]s|avant))(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex MotInterrogatifDeLaQuestion();

        /// <summary>
        /// #63 rouvert, CORRIGER d'Ismail (04/12/2026) : le texte AVANT le mot interrogatif d'une question de l'élève, quand
        /// il porte un nombre autre que le N de « après / avant N » (« 81, et après qu'est-ce qui vient ? », « C'est 81, et
        /// après c'est quoi ? », « Je crois que c'est 81 mais c'est quoi après ? ») : c'est une réponse, elle reste à juger
        /// (comme la tête de <see cref="DemandeEnTete"/>). null sinon (« Après 80, qu'est-ce qui vient ? », « Je voudrais
        /// plutôt faire la suite après 9, qu'est-ce qui vient après 9 ? » : toute la phrase est une demande).
        /// </summary>
        private static string? ReponseAvantLaQuestion(string phrase)
        {
            var m = MotInterrogatifDeLaQuestion().Match(phrase);
            if (!m.Success) return null;
            var avant = phrase[..m.Index];
            var sansReperes = Regex.Replace(EnChiffres(VirgulesQuiSeparent(avant)), @"(?<!\p{L})(?:juste\s+)?(?:apr[eè]s|avant)\s+\d+", " ",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return Regex.IsMatch(sansReperes, @"\d") ? avant.Trim() : null;
        }

        /// <summary>La phrase d'avant, quand « demande-le-moi » y renvoie : une question qui nomme ce qu'il faut demander
        /// (« Le nombre juste après 80 ? », « Et après 80 ? », « Un calcul avec 80 ? »). v2 : « C'est quoi après 80 ? » et
        /// « Après 80 ? » (un seul mot après « après » / « avant » : « Après 10, c'est 11 ? » reste une réponse).</summary>
        [GeneratedRegex(@"^\s*(?:(?:le|la|les|l['’]|un|une|ce|cette|quel|quelle|et|c['’\s]?est\s+quoi|qu['’]est[-\s]ce)(?!\p{L})[^?]*"
            + @"|(?:juste\s+)?(?:apr[eè]s|avant)\s+[^\s?,.;:!]+\s*)\?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex QuestionRenvoyee();

        /// <summary>
        /// Les phrases de demande retirées du message de l'élève : (ce qui reste à juger, true) quand au moins une phrase est
        /// une demande ; (message, false) sinon. v2 : la demande s'arrête au premier mot qui annonce une réponse suivi d'un
        /// nombre (<see cref="AnnonceDeReponse"/>) ; ce qui suit se juge comme avant, si la demande ne cite que des nombres de
        /// la question ouverte (« On revient à 10, après c'est 11 ») : « Tu peux me demander après 80, c'est 81 ? » répond à
        /// SA demande, pas à la question, et reste une demande.
        /// </summary>
        private static (string Reste, bool Demande) SansLesDemandes(string reponse, Question? ouverte)
        {
            var nombresDeLaQuestion = ouverte is { } q ? NombresEcrits(EnonceDe(q) ?? "") : [];
            var phrases = Regex.Split(reponse.Trim(), @"(?<=[.!?…;\n])\s+").Where(p => p.Length > 0).ToList();
            var gardees = new List<string>();
            var demande = false;

            foreach (var phraseDuMessage in phrases)
            {
                var phrase = phraseDuMessage;
                // #63 rouvert : une QUESTION de l'élève (« qu'est-ce qui vient après 9 ? ») n'est pas une réponse.
                if (QuestionDeLEleve().IsMatch(phrase) && !phrase.Contains('='))
                {
                    demande = true;
                    // CORRIGER Ismail : la réponse dite AVANT la question (« 81, et après qu'est-ce qui vient ? ») reste à juger.
                    if (ReponseAvantLaQuestion(phrase) is not { } avant) continue;
                    phrase = avant;
                }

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

                // Ce qui précède la demande (« Onze, … ») reste une réponse possible ; la demande part.
                if (tete.Trim().Length > 0) gardees.Add(tete);

                // v2 : la réponse dite dans la même phrase (« … c'est 11 », « … ça fait 7 », « … : 7 ») reste une réponse.
                if (ReponseDansLaDemande(reste, nombresDeLaQuestion, m.Groups["reformule"].Success) is { } dite) gardees.Add(dite);
            }

            return demande ? (string.Join(" ", gardees).Trim(), true) : (reponse, false);
        }

        /// <summary>v2 : ce qui suit le premier mot qui annonce une réponse suivi d'un nombre, quand la demande avant lui ne
        /// cite que des nombres de la question ouverte ; null sinon (la phrase entière est une demande).
        /// v3 (contrôle d'Omar, sonde W) : une demande qui ne cite AUCUN nombre de la question (ensemble vide, toujours inclus)
        /// ne libère plus rien (« pose-moi : 20 + 1 », « On revient à celui d'avant c'est 80 », « donne-moi un plus grand
        /// nombre, genre c'est 100 » étaient jugés FAUX), sauf après « tu me demandes / tu me poses », qui reformule la
        /// question ouverte (« tu me demandes lequel est le plus grand c'est 820 »), et jamais après un relatif ou « d'avant »
        /// (<see cref="DecritLObjetDemande"/> : « tu me demandes ce que c'est 10 + 1 ? »).</summary>
        private static string? ReponseDansLaDemande(string apresLeVerbe, HashSet<string> nombresDeLaQuestion, bool reformule)
        {
            foreach (Match a in AnnonceDeReponse().Matches(apresLeVerbe))
            {
                var suite = apresLeVerbe[(a.Index + a.Length)..];
                if (!Regex.IsMatch(EnChiffres(VirgulesQuiSeparent(suite)), @"^\s*\d")) continue;
                var avant = apresLeVerbe[..a.Index];
                var cites = NombresEcrits(avant);
                if (!cites.IsSubsetOf(nombresDeLaQuestion)) return null;
                if (cites.Count == 0 && (!reformule || DecritLObjetDemande().IsMatch(avant))) return null;
                return a.Value.TrimStart().StartsWith(':') ? suite.Trim() : apresLeVerbe[a.Index..].Trim();
            }
            return null;
        }

        /// <summary>Les nombres écrits (chiffres, ou lettres sauf « un » / « une » seuls) d'un texte.</summary>
        private static HashSet<string> NombresEcrits(string texte) =>
            Regex.Matches(EnChiffres(VirgulesQuiSeparent(texte)), @"\d+").Select(n => n.Value).ToHashSet();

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
