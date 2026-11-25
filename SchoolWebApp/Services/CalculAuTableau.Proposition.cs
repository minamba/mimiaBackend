using System.Globalization;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LA QUESTION FERMÉE SUR UN CALCUL, JUGÉE PAR LE CODE — Mins, le 24/11/2026, signalement #78 (Adam, CE1, partage
    /// équitable) : l'élève a proposé « 12 bonbons entre 3 enfants, chacun en a 3 ? ». Nora a demandé « Si chaque enfant a
    /// 3 bonbons, est-ce que 3 + 3 + 3 fait bien 12 ? ». L'élève a répondu « oui » (faux : 3 + 3 + 3 = 9), et elle a écrit
    /// « Oui, exactement, 12 ! Tu as bien vérifié que 3 + 3 + 3 + 3 fait bien 12. Bravo Adam ! » : elle a ajouté un terme à
    /// sa propre question pour pouvoir valider. Le juge ne lisait pas cette question (aucun motif « … fait bien N ? »), et
    /// « oui » ne porte aucun nombre : aucun fait ne partait, le modèle a validé seul (même famille que #70, #71, #76).
    ///
    /// Ce qui est lu, dans une phrase qui finit par « ? » (texte ou tableau) : un calcul, puis le résultat PROPOSÉ —
    /// « est-ce que 3 + 3 + 3 fait bien 12 ? », « 3 × 4, ça fait 12 ? », « 3 + 3 + 3 = 12 ? », « c'est vrai que 4 + 4 font
    /// 8 ? », « 3 + 3 + 3 fait bien 12 bonbons ? », « … fait 12, c'est ça ? » —, ou l'inverse (« 12, c'est 3 + 3 + 3 ? »,
    /// « 12 = 3 × 4 ? »). Une négation (« ne fait pas 12 »), un choix (« 12 ou 9 ? »), une suite après le nombre (« fait 12,
    /// combien… »), une retenue, un calcul qu'on ne sait pas évaluer : pas de lecture, comme avant ce juge.
    ///
    /// La réponse :
    /// <list type="bullet">
    /// <item>« oui » / « non » (« ouais », « je crois que oui », « non, pas 12 ») : JUSTE si la proposition est vraie et
    /// qu'il dit oui, ou fausse et qu'il dit non ; FAUX sinon. Le oui / non ne répond qu'à la DERNIÈRE question du DERNIER
    /// message du professeur : si elle n'est pas cette question fermée, pas de verdict (« … fait bien 12 ? Tu veux qu'on
    /// vérifie ? » → « oui » ne se juge pas) ;</item>
    /// <item>un nombre (« 9 », « non, ça fait 9 », « 3 + 3 + 3 = 9 ») : c'est le calcul qu'on juge, comme « 3 + 3 + 3 = ? ».
    /// « 12 » (le nombre proposé) est donc FAUX si la proposition est fausse.</item>
    /// </list>
    /// Un oui ou un non JUSTE à une proposition FAUSSE ne donne pas le résultat : la valeur (9) reste protégée par
    /// <see cref="ReponseNonDonnee"/> tant qu'il ne l'a pas dite. Branché sans toucher au builder : un « oui » sans nombre
    /// passe par <see cref="FaitSansReponse"/>, un nombre par <see cref="Juger"/>.
    ///
    /// Portée : générique (tous les professeurs, tous les niveaux), comme le reste du juge.
    /// </summary>
    public static partial class CalculAuTableau
    {
        /// <summary>Une proposition posée : le calcul réécrit, sa valeur, le résultat proposé et l'énoncé redit au professeur.</summary>
        private sealed record PropositionPosee(string Expression, decimal Valeur, decimal Proposee, string Enonce, int Position)
        {
            public bool Vraie => Valeur == Proposee;

            /// <summary>
            /// La proposition est la question du message le plus récent (aucune relance traversée). L'élève y répond par oui / non,
            /// par le résultat ou par le nombre proposé ; un AUTRE nombre (« 4 », la part de chacun dans la séance d'Adam) peut
            /// répondre à autre chose : pas de verdict. Après une relance (« ça fait combien ? »), tout nombre se juge.
            /// </summary>
            public bool Directe { get; init; } = true;
        }

        // Entre le calcul et le nombre proposé : « fait », « font », « donne », « égale », « vaut », « = », « c'est », « est égal à »,
        // avec « ça » devant et « bien », « vraiment », « exactement », « donc », « toujours » derrière.
        private const string VerbeDeResultat =
            @"(?:\s*=\s*|\s*,?\s*(?:(?:ça|ca|cela)\s+)?(?:fait|font|donne|donnent|égale|égalent|egale|egalent|vaut|valent|c['’]est|est\s+[ée]gale?\s+à)\s+)"
            + @"(?:(?:bien|vraiment|exactement|donc|toujours|aussi)\s+)?";

        // Après le nombre proposé : au plus un nom (« 12 bonbons »), puis une queue de question fermée (« , c'est ça ? »), puis « ? ».
        private const string FinDeProposition =
            @"(?![\d,]\d)(?:[ \t]+(?!(?:ou|et|plus|moins|fois|divis\p{L}*|que|qu|x|par|pas)(?!\p{L}))\p{L}{2,}){0,2}"
            + @"\s*(?:,\s*(?:non|hein|n['’]est[-\s]ce\s+pas|c['’]est\s+(?:ça|ca|bien\s+ça|vrai|juste|bon)|tu\s+(?:crois|penses|es\s+s[ûu]re?|es\s+d['’]accord))\s*)?\?";

        /// <summary>« 3 + 3 + 3 fait bien 12 ? », « 3 × 4 = 12 ? ».</summary>
        [GeneratedRegex(PasDeSuiteAvant + @"(?<expr>" + ExpressionMotif + @")" + VerbeDeResultat + @"(?<n>" + NombreMotif + @")" + FinDeProposition,
            RegexOptions.IgnoreCase)]
        private static partial Regex CalculPuisResultat();

        /// <summary>
        /// « 12, c'est 3 + 3 + 3 ? », « 12 = 3 × 4 ? », « Et 12, c'est 4 + 4 + 4 ? » : le nombre OUVRE la phrase. Sinon « Chacun en a 3,
        /// c'est 3 + 3 + 3 ? » se lirait « 3 = 3 + 3 + 3 ».
        /// </summary>
        [GeneratedRegex(@"^\s*(?:(?:et|alors|donc|est-ce\s+que|c['’]est\s+vrai\s+que)\s+)?(?<n>" + NombreMotif + @")\s*(?:=|,?\s*(?:c['’]est|ça\s+fait|ca\s+fait|fait)(?:\s+(?:bien|vraiment|exactement))?)\s*"
            + @"(?<expr>" + ExpressionMotif + @")\s*(?:,\s*(?:non|hein|c['’]est\s+(?:ça|ca|vrai|juste))\s*)?\?", RegexOptions.IgnoreCase)]
        private static partial Regex ResultatPuisCalcul();

        // « Tu ne crois pas que 3 + 3 + 3 fait 12 ? » : une question niée, « oui » et « non » n'y répondent pas clairement (« ne fait
        // pas 12 », « fait plus que 12 » ne se lisent déjà pas : le nombre doit suivre le verbe). Une retenue : c'est le juge des
        // calculs qui la lit (#70).
        [GeneratedRegex(@"(?<!\p{L})(?:ne|n['’])\s*\p{L}+\s+pas(?!\p{L})|(?<!\p{L})retenues?(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex PasUneProposition();

        /// <summary>
        /// Les propositions posées dans un message (texte et tableau), une par calcul et résultat proposé ; null si le message en
        /// pose deux différentes (on ne choisit pas). Une phrase qui ne se lit pas est laissée de côté (jamais « illisible ») :
        /// elle ne doit pas couper la relance d'un calcul posé plus haut.
        /// </summary>
        private static List<PropositionPosee>? Propositions(string message)
        {
            var texte = TexteDesQuestions(message);
            var trouvees = new List<PropositionPosee>();
            foreach (Match phrase in Regex.Matches(texte, @"[^.!?\n]*\?"))
            {
                if (LirePropositionDansLaPhrase(phrase.Value, phrase.Index) is not { } p) continue;
                if (trouvees.Any(t => t.Expression != p.Expression || t.Proposee != p.Proposee)) return null;
                if (trouvees.Count == 0) trouvees.Add(p);
            }
            return trouvees;
        }

        /// <summary>
        /// La proposition qui est la DERNIÈRE question du message (la seule à laquelle un « oui » ou un « non » peut répondre),
        /// sinon null.
        /// </summary>
        private static PropositionPosee? PropositionEnDernier(string message)
        {
            var texte = TexteDesQuestions(message);
            var phrases = Regex.Matches(texte, @"[^.!?\n]*\?");
            if (phrases.Count == 0) return null;
            if (Propositions(message) is not { Count: 1 } toutes) return null;
            var derniere = phrases[^1];
            return LirePropositionDansLaPhrase(derniere.Value, derniere.Index) is { } p
                && p.Expression == toutes[0].Expression && p.Proposee == toutes[0].Proposee ? p : null;
        }

        /// <summary>
        /// #78 v2 (contrôle d'Omar) : true si le message pose, APRÈS le « ? » de la proposition, une question que le juge lit (calcul,
        /// décomposition, suite, comparaison) — « Vérifions : 3 + 5 fait bien 8 ? Oui ! Maintenant, [ARDOISE]23 + 15 = ?[/ARDOISE] » ;
        /// false si la proposition est la dernière question lue ; null si on ne retrouve pas sa place dans le message.
        /// </summary>
        private static bool? QuestionApresLaProposition(string message, PropositionPosee p)
        {
            // La position est comptée dans le texte sans balises : on retrouve le même « ? » dans le message par son rang.
            var texte = TexteDesQuestions(message);
            var fin = texte.IndexOf('?', p.Position);
            if (fin < 0 || texte.Count(c => c == '?') != message.Count(c => c == '?')) return null;
            var rang = texte[..(fin + 1)].Count(c => c == '?');
            var i = -1;
            for (var k = 0; k < rang; k++) i = message.IndexOf('?', i + 1);

            var apres = message[(i + 1)..];
            return CalculsLus(apres, out _, out _).Count > 0
                || Decompositions(apres) is not { Count: 0 }
                || Suites(apres) is not { Count: 0 }
                || Comparaisons(apres) is not { Count: 0 };
        }

        /// <summary>La dernière proposition lue dans le message, même s'il en pose plusieurs différentes (#78 v2) ; null s'il n'en pose pas.</summary>
        private static PropositionPosee? DernierePropositionLue(string message)
        {
            var texte = TexteDesQuestions(message);
            PropositionPosee? derniere = null;
            foreach (Match phrase in Regex.Matches(texte, @"[^.!?\n]*\?"))
            {
                if (LirePropositionDansLaPhrase(phrase.Value, phrase.Index) is { } p) derniere = p;
            }
            return derniere;
        }

        /// <summary>Les balises de tableau deviennent des sauts de ligne (chaque ligne du tableau se lit seule), les autres des espaces.</summary>
        private static string TexteDesQuestions(string message)
        {
            var texte = Regex.Replace(message, @"\[/?ARDOISE\]", "\n", RegexOptions.IgnoreCase);
            texte = Regex.Replace(texte, @"\[[^\]]*\]", " ");
            return Regex.Replace(texte, @"\.{2,}", "…");
        }

        private static PropositionPosee? LirePropositionDansLaPhrase(string phrase, int position)
        {
            if (PasUneProposition().IsMatch(phrase)) return null;

            var lues = CalculPuisResultat().Matches(phrase).Concat(ResultatPuisCalcul().Matches(phrase)).ToList();
            if (lues.Count != 1) return null;
            var m = lues[0];

            // Rien après le « ? » de la proposition : elle termine la phrase.
            if (m.Index + m.Length != phrase.Length) return null;

            var expression = m.Groups["expr"].Value;

            // « Question 2 : 6 : 3 = 2 ? » — le « : » d'un intitulé se lirait comme une division.
            if (expression.Contains(':') && Regex.IsMatch(phrase[..m.Groups["expr"].Index], @"[\p{L}°]\s*$")) return null;

            if (Evaluer(expression) is not { } lu || lu.Valeur < 0) return null;
            if (!decimal.TryParse(m.Groups["n"].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var proposee))
                return null;

            var enonce = $"est-ce que {lu.Ecrite} fait {Ecrire(proposee)} ?";
            return new PropositionPosee(lu.Ecrite, lu.Valeur, proposee, enonce, position + m.Index);
        }

        // « oui », « ouais », « je crois que oui », « non », « nan », « c'est faux », avec au plus une petite queue
        // (« oui madame », « non je crois pas », « oui c'est ça ! »).
        [GeneratedRegex(@"^\W*(?:je\s+(?:crois|pense)\s+(?:que\s+)?)?(?:(?<oui>oui|ouais|ouai|voui|yes|exact|exactement|vrai|c['’]est\s+(?:vrai|ça|ca|juste|bon)|bien\s+s[ûu]r)"
            + @"|(?<non>non|nan|nope|no|faux|c['’]est\s+faux|pas\s+du\s+tout))"
            + @"(?:[\s,!.…]+(?:oui|ouais|non|je\s+(?:crois|pense)(?:\s+pas)?|c['’]est\s+(?:ça|ca|vrai|juste|bon|faux)|madame|maîtresse|maitresse|monsieur))*[\s!.…?]*$",
            RegexOptions.IgnoreCase)]
        private static partial Regex OuiOuNonSeul();

        // En tête d'une réponse qui porte aussi un nombre : « oui, 12 », « non, ça fait 9 ».
        [GeneratedRegex(@"^\W*(?:(?<oui>oui|ouais|yes)|(?<non>non|nan))(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex OuiOuNonEnTete();

        /// <summary>true pour un oui, false pour un non, null si la réponse n'est pas un oui ou un non seul (ou dit les deux).</summary>
        private static bool? OuiOuNon(string reponse)
        {
            var m = OuiOuNonSeul().Match(reponse);
            if (!m.Success) return null;
            var mots = reponse.ToLowerInvariant();
            var ditOui = m.Groups["oui"].Success || Regex.IsMatch(mots, @"(?<!\p{L})(?:oui|ouais)(?!\p{L})");
            var ditNon = m.Groups["non"].Success || Regex.IsMatch(mots, @"(?<!\p{L})(?:non|faux|pas)(?!\p{L})");
            return ditOui == ditNon ? null : ditOui;
        }

        /// <summary>
        /// « oui » / « non » sans nombre à la question fermée qui termine le dernier message du professeur. Null si ce n'en est
        /// pas une, ou si la réponse n'est pas un oui ou un non seul.
        /// </summary>
        private static Verdict? JugerOuiNonSeul(IEnumerable<string?> messagesDuProfesseur, string reponse)
        {
            if (OuiOuNon(reponse) is not { } oui) return null;
            var dernier = messagesDuProfesseur.LastOrDefault(m => !string.IsNullOrWhiteSpace(m));
            if (dernier is null || PropositionEnDernier(dernier) is not { } p) return null;
            return VerdictOuiNon(p, oui);
        }

        /// <summary>Une réponse avec un nombre, ou un oui / non suivi du nombre proposé, à une proposition retrouvée par <see cref="DerniereQuestion"/>.</summary>
        private static Verdict? JugerProposition(PropositionPosee p, string reponse)
        {
            // Un oui ou un non seul : jugé seulement quand la proposition termine le DERNIER message (JugerOuiNonSeul). Après une
            // relance (« Compte de 3 en 3 : ça fait combien ? »), « oui » ne répond plus à la proposition.
            if (OuiOuNon(reponse) is not null) return null;

            var attendu = Ecrire(p.Valeur);

            // « 3 + 3 + 3 = 9 », « non, 3 + 3 + 3 = 9 » : le juge des calculs sait le lire.
            if (reponse.Contains('=')) return AvecIndiceDeProposition(p, JugerCalcul(p.Expression, attendu, reponse));

            var enTete = OuiOuNonEnTete().Match(reponse);
            bool? dit = enTete.Success ? enTete.Groups["oui"].Success : null;

            var valeurs = Valeurs(reponse);
            if (valeurs is null) return null;
            var autres = valeurs.Where(v => v != p.Proposee).ToList();
            if (autres.Count > 1) return null;

            var nieLeNombre = Regex.IsMatch(reponse, @"(?<!\p{L})pas(?!\p{L})", RegexOptions.IgnoreCase);
            if (autres.Count == 1)
            {
                // « oui, 9 » : il dit oui ET un autre résultat ; on ne sait pas ce qu'il pense.
                if (dit == true) return null;

                // « 9 ou 12 ? » : il hésite entre son résultat et le nombre proposé. « non, ça fait 9, pas 12 » : il choisit.
                if (valeurs.Contains(p.Proposee) && dit != false && !nieLeNombre) return null;
                // Juste après la question fermée, un autre nombre que le résultat ne se juge pas (voir Directe).
                if (p.Directe && autres[0] != p.Valeur) return null;
                return AvecIndiceDeProposition(p, VerdictDuCalcul(p, autres[0]));
            }

            if (valeurs.Count == 0) return null;

            // Il ne cite que le nombre proposé.
            return dit switch
            {
                true => VerdictOuiNon(p, true),
                // « non, pas 12 », « non, ça fait pas 12 » ; un « non, 12 » seul ne se lit pas.
                false => nieLeNombre ? VerdictOuiNon(p, false) : null,
                _ => AvecIndiceDeProposition(p, VerdictDuCalcul(p, p.Proposee)),
            };
        }

        private static Verdict VerdictDuCalcul(PropositionPosee p, decimal donne)
        {
            var (attendu, dit) = (Ecrire(p.Valeur), Ecrire(donne));
            return new Verdict(p.Expression + " = ?", attendu, dit, attendu == dit ? Jugement.Juste : Jugement.Faux);
        }

        /// <summary>Le nombre proposé (faux) redit par l'élève : il a suivi la question sans refaire le calcul.</summary>
        private static Verdict? AvecIndiceDeProposition(PropositionPosee p, Verdict? v) =>
            v is { Jugement: Jugement.Faux } && !p.Vraie && v.Donne == Ecrire(p.Proposee)
                ? v with { Indice = IndiceDeProposition(p) }
                : v;

        private static string IndiceDeProposition(PropositionPosee p) =>
            $"Son erreur : il a dit {Ecrire(p.Proposee)} sans refaire le calcul. Ne change pas ta question (c'est bien {p.Expression} qui est "
            + "demandé, sans terme en plus ni en moins), et fais-lui calculer lui-même, pas à pas.";

        /// <summary>
        /// Le verdict d'un oui / non. L'attendu est la VALEUR du calcul (9) : le compte des erreurs (<see cref="RangDeLErreur"/>)
        /// voit « oui », puis « 12 », comme deux erreurs sur la même question.
        /// </summary>
        private static Verdict VerdictOuiNon(PropositionPosee p, bool oui)
        {
            var juste = oui == p.Vraie;
            var (calcul, proposee, valeur) = (p.Expression, Ecrire(p.Proposee), Ecrire(p.Valeur));
            var question = $"Est-ce que {calcul} fait {proposee} ?";
            var debut = $"[Vérifié par l'application : ta question était « {question} ». ";
            var dit = oui ? "oui" : "non";

            string fait;
            if (p.Vraie && juste)
            {
                fait = debut + $"C'est vrai : {calcul} = {valeur}. L'élève a répondu « oui » : c'est JUSTE. Ta réponse COMMENCE par « Oui » — "
                    + "jamais « pas tout à fait », « presque », « non » ou « tu es sûr ? ». Ne reprends pas le verdict de tes messages précédents.]";
            }
            else if (p.Vraie)
            {
                fait = debut + $"C'est vrai : {calcul} = {valeur}. L'élève a répondu « non » : c'est FAUX. Ne dis pas qu'il a raison. Dis-lui que "
                    + $"ce n'est pas encore ça et fais-lui calculer {calcul} lui-même, pas à pas, sans lui donner le résultat. "
                    + "N'écris ni ne dis jamais une égalité fausse.]";
            }
            else if (juste)
            {
                fait = debut + $"C'est faux : {calcul} ne fait pas {proposee} (pour toi seul : {calcul} = {valeur}, ne lui donne pas ce "
                    + "résultat). L'élève a répondu « non » : c'est JUSTE, il a raison. Dis-lui qu'il a raison, sans jamais dire ni écrire que "
                    + $"{calcul} fait {proposee}, puis demande-lui combien fait {calcul}, sans lui donner le résultat.]";
            }
            else
            {
                fait = debut + $"C'est faux : {calcul} ne fait pas {proposee} (pour toi seul : {calcul} = {valeur}, ne lui donne pas ce "
                    + "résultat). L'élève a répondu « oui » : c'est FAUX. Ne dis surtout pas « oui », « exactement » ni « bravo », ne le félicite "
                    + $"pas, et ne change pas ta question : c'est bien {calcul} qui est demandé, sans terme en plus ni en moins. N'écris ni ne "
                    + $"dis jamais une égalité fausse. Dis-lui que ce n'est pas encore ça et fais-lui calculer {calcul} lui-même, pas à pas, "
                    + $"sans lui donner le résultat ; quand il l'aura trouvé, demande-lui si ça fait bien {proposee}.]";
            }

            return new Verdict(question, valeur, dit, juste ? Jugement.Juste : Jugement.Faux) { SurOuiNon = true, Consigne = fait };
        }
    }
}
