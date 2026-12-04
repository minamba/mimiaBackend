using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LE PROFESSEUR NE PROPOSE PAS UNE ÉVALUATION NOTÉE QU'IL N'A PLUS LE TEMPS DE MENER — signalement #68 (Adam,
    /// 23/11/2026, bac blanc, Terminale, Yann). À ≈ 10 min de la fin : « On peut vérifier ça tout de suite avec une petite
    /// évaluation notée … Tu veux qu'on la fasse maintenant ? », puis, au « oui », « il ne me reste pas tout à fait assez de
    /// temps ». Retest du 24/11 (KO 2) : la consigne du minuteur (« ne PROPOSE PLUS d'évaluation » sous 12 min,
    /// <see cref="Prompts.PromptsPedagogiques.MarqueurTempsDuTour"/>) ne suffit pas : proposition spontanée à 9 min 02.
    ///
    /// GARANTIE DU CODE, en sortie (flux ET texte enregistré) : quand il reste moins de <see cref="SeuilSecondes"/>
    /// secondes, sur un tour ordinaire, sans évaluation ouverte ou engagée, sans que l'élève en
    /// parle et sans que le message PRÉCÉDENT du professeur en parle (il tient alors parole, quelle que soit la tournure),
    /// la phrase qui PROPOSE une évaluation notée pour maintenant (et son amorce « Voici ce que je te propose : ») est
    /// retirée avec le texte qui la suit, jusqu'à la première balise. Les balises ([RAPPORT], [FIN_SEANCE], [ARDOISE]…)
    /// et tout ce qui les suit passent TOUJOURS tels quels (rendus en fin de message). Si une balise engage l'évaluation
    /// ([SUPPORT_EVALUATION] / [DEBUT_EVALUATION]) N'IMPORTE OÙ dans la suite du message, même après une [ARDOISE], tout
    /// part tel quel (elle a lieu). Une évaluation déjà rendue plus tôt dans le fil ne fait pas taire la garde (v3).
    /// À la place : <see cref="Relance"/> (plus de 2 min), rien si le texte envoyé finit déjà par une question, et
    /// <see cref="Cloture"/> seulement si rien n'a été envoyé sous 2 min. Aucune promesse (pas de « au prochain cours »
    /// sans [EVALUATION_PREVUE]) : la proposition n'a jamais été vue.
    ///
    /// PORTÉE GÉNÉRIQUE : tous les professeurs (le minuteur et l'évaluation notée sont communs).
    /// </summary>
    public static partial class PropositionEvaluationGarde
    {
        /// <summary>
        /// Dix minutes d'évaluation plus deux pour lire la proposition et y répondre : le même seuil que la consigne du
        /// minuteur (<c>PromptsPedagogiques.SeuilPropositionEvaluation</c>).
        /// </summary>
        public const int SeuilSecondes = 720;

        public const string Relance = "On continue avec un autre exercice ?";

        public const string Cloture = "Bravo pour ton travail aujourd'hui !";

        /// <summary>
        /// Une évaluation notée de la séance, introduite par « un / une » : « une (petite) évaluation (notée) », « un contrôle
        /// noté », « une interro », « un test noté ». Jamais « un contrôle (de …) » seul, « une évaluation de … »,
        /// « interrogation / interrogative », ni « ton contrôle noté », « de l'évaluation notée ».
        /// </summary>
        [GeneratedRegex(
            @"\b(?:une|un)\s+(?:(?:petite?|courte?|vraie?|rapide|mini|nouvelle|derni[èe]re)[\s-]+){0,2}"
            + @"(?:[ée]valuation(?:\s+not[ée]e)?\b(?:(?=\s+(?:de|d['’])\s*" + Duree + @")|(?!\s+(?:de|du|des|d['’])))"
            + @"|[ée]valuation\s+not[ée]e\b|contr[oô]le\s+not[ée]\b|interro\b|test\s+not[ée]\b)",
            RegexOptions.IgnoreCase)]
        private static partial Regex Evaluation();

        /// <summary>
        /// v3 (Ismail) : « une évaluation de trois questions / de dix minutes / d'une dizaine de minutes » est bien une
        /// évaluation de la séance (la taille de l'évaluation, pas son sujet).
        /// </summary>
        private const string Duree =
            @"(?:\d+|un|une|deux|trois|quatre|cinq|six|sept|huit|neuf|dix|douze|quinze|vingt|trente|quelques"
            + @"|une\s+(?:dizaine|quinzaine|vingtaine))\s+(?:de\s+)?(?:questions?|minutes?|min|exercices?)\b";

        /// <summary>Une forme qui propose : question, « on peut », « je te propose », « prêt », « pour finir », « maintenant ».</summary>
        [GeneratedRegex(
            @"\?|\btu\s+(?:veux|voudrais|serais|es\s+partant|te\s+sens)\b|\bveux[- ]tu\b|\bça\s+te\s+(?:dit|tente|va)\b"
            + @"|\bon\s+(?:peut|pourrait|fait|fais|passe|lance|tente|essaie|termine|finit|s['’]y\s+met|y\s+va)\b"
            + @"|\bje\s+te\s+propose\b|\bque\s+dirais[- ]tu\b|\bet\s+si\s+on\b|\bpartante?\b|\bpr[êe]te?\b"
            + @"|\bpour\s+(?:finir|terminer)\b|\btout\s+de\s+suite\b|\bmaintenant\b|\bdès\s+(?:maintenant|à\s+présent)\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex Propose();

        /// <summary>Un autre moment : ce n'est pas une proposition pour maintenant (rendez-vous, jour, futur).</summary>
        [GeneratedRegex(
            @"\bprochaine?s?\b|\b(?:s[ée]ance|cours|fois|rendez-vous|semaine|le[çc]on|jour)\s+suivante?\b|\bplus\s+tard\b|\bdemain\b|\bune\s+autre\s+fois\b|\bbient[ôo]t\b"
            + @"|\b(?:lundi|mardi|mercredi|jeudi|vendredi|samedi|dimanche|week-?end)\b|\brentr[ée]e\b|\bvacances\b"
            + @"|\bfois\s+d['’]apr[èe]s\b|\bon\s+(?:la\s+)?(?:fera|passera|gardera|verra|programmera)\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex AutreMoment();

        /// <summary>
        /// Une évaluation passée : « tu as eu / fait / passé », « déjà » ou « dernière » qui portent sur l'évaluation
        /// elle-même (« déjà une évaluation », « ta / la dernière évaluation »). v3 (Ismail) : « Tu as déjà bien progressé »
        /// ou « une dernière petite évaluation » ne sont pas des évaluations passées.
        /// </summary>
        [GeneratedRegex(
            @"\b(?:as|a|avons|avez|ont|avais|avait|aviez|avions)\s+(?:(?:d[ée]j[àa]|bien|tr[èe]s)\s+)*"
            + @"(?:eu|fait|pass[ée]|rendu|termin[ée]|fini|r[ée]ussi|rat[ée]|obtenu)\b"
            + @"|\bd[ée]j[àa]\s+(?:\S+\s+){0,3}?(?:[ée]valuation|contr[oô]le|interro|test)"
            + @"|\b(?:la|ta|ma|notre|votre|cette|l['’]avant)[\s-]+derni[èe]re\s+(?:\S+\s+){0,2}?(?:[ée]valuation|interro)"
            + @"|\b(?:le|ton|mon|notre|votre|ce)\s+dernier\s+(?:\S+\s+){0,2}?(?:contr[oô]le|test)",
            RegexOptions.IgnoreCase)]
        private static partial Regex Passe();

        /// <summary>L'élève parle d'une évaluation (il la demande, ou en parle) : la garde se tait, la consigne décide.</summary>
        [GeneratedRegex(@"[ée]valu|contr[oô]le|interro|\btest\b|\bnot[ée]e?\b|\bexamen", RegexOptions.IgnoreCase)]
        private static partial Regex ParleDEvaluation();

        /// <summary>
        /// Le message précédent du professeur parle d'une évaluation, quelle que soit la tournure (« On termine par une
        /// évaluation notée ? », « Prêt pour… ? ») : il tient parole, la garde se tait.
        /// </summary>
        [GeneratedRegex(@"[ée]valuation|contr[oô]le\s+not|\binterro\b|\btest\s+not", RegexOptions.IgnoreCase)]
        private static partial Regex MentionneEvaluation();

        /// <summary>Une balise ([RAPPORT], [/RAPPORT], [FIN_SEANCE], [ARDOISE]…) : jamais retenue.</summary>
        [GeneratedRegex(@"\[/?[A-Z][A-Z_]{2,}\]")]
        private static partial Regex Balise();

        [GeneratedRegex(@"\[(?:SUPPORT_EVALUATION|DEBUT_EVALUATION)\]")]
        private static partial Regex Engage();

        /// <summary>La phrase propose-t-elle une évaluation notée pour maintenant ?</summary>
        public static bool ProposeMaintenant(string? phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return false;
            return Evaluation().IsMatch(phrase) && Propose().IsMatch(phrase)
                && !AutreMoment().IsMatch(phrase) && !Passe().IsMatch(phrase);
        }

        /// <summary>
        /// La garde du tour, ou null : assez de temps, accueil, évaluation ouverte ou engagée, élève qui en
        /// parle, ou message précédent du professeur qui en parle (il tient parole : consigne du minuteur).
        /// </summary>
        public static Filtre? Depuis(string? messageEleve, int? secondesRestantes, TypeAccueil accueil,
            IEnumerable<(string? Role, string? Contenu)> historique)
        {
            if (secondesRestantes is not int restant || restant <= 0 || restant >= SeuilSecondes) return null;
            if (accueil != TypeAccueil.Aucun) return null;
            if (ParleDEvaluation().IsMatch(ProcheDe.ParoleDeLEleve(messageEleve ?? string.Empty))) return null;

            var fil = historique.ToList();
            var duProf = fil.Where(m => m.Role == "assistant").Select(m => m.Contenu).ToList();
            if (LecteurEvaluation.EstOuvert(duProf)) return null;
            if (LecteurEvaluation.EstEngagee(fil.Select(m => m.Contenu).Append(messageEleve))) return null;
            // v3 (Ismail) : une évaluation déjà rendue dans le fil ne fait PLUS taire la garde (conversation 57 : la
            // proposition fautive de 22:48 suit l'évaluation de 22:43, et le fil couvre plusieurs séances). Une évaluation
            // passée citée dans la phrase (« de l'évaluation notée ») reste écartée par Evaluation() / Passe().

            var precedent = duProf.LastOrDefault();
            if (precedent is not null && MentionneEvaluation().IsMatch(precedent)) return null;

            return new Filtre(restant > FinPrematureeGarde.SeuilSecondes);
        }

        public sealed class Filtre
        {
            private readonly bool _relancer;
            private readonly StringBuilder _phrase = new();
            private readonly StringBuilder _amorce = new();
            private readonly StringBuilder _retenu = new();
            private readonly StringBuilder _envoye = new();
            private string? _blocOuvert;
            private bool _fini;
            private int _debutBalise = -1;

            public Filtre(bool relancer) => _relancer = relancer;

            /// <summary>Vrai si une proposition a été retirée.</summary>
            public bool Remplacee { get; private set; }

            public string Passer(string? fragment)
            {
                if (string.IsNullOrEmpty(fragment)) return string.Empty;
                var sortie = new StringBuilder();
                foreach (var c in fragment)
                {
                    _phrase.Append(c);
                    if (c is '.' or '!' or '?' or '…' or '\n') Traiter(sortie);
                }
                _envoye.Append(sortie);
                return sortie.ToString();
            }

            public string Terminer()
            {
                var sortie = new StringBuilder();
                Traiter(sortie);
                if (_amorce.Length > 0)
                {
                    sortie.Append(_amorce);
                    _amorce.Clear();
                }
                if (_retenu.Length > 0)
                {
                    var retenu = _retenu.ToString();
                    _retenu.Clear();
                    if (_debutBalise < 0)
                    {
                        Remplacer(sortie, string.Empty);
                    }
                    else
                    {
                        // Les balises (bilan, fin de séance, ardoise…) et ce qui les suit ne sont jamais retirées.
                        var avant = retenu[.._debutBalise];
                        var suite = retenu[_debutBalise..];
                        var blanc = avant[(avant.TrimEnd().Length)..];
                        if (blanc.Length == 0 && !char.IsWhiteSpace(suite[0])) blanc = "\n";
                        Remplacer(sortie, blanc);
                        sortie.Append(suite);
                    }
                }
                _envoye.Append(sortie);
                return sortie.ToString();
            }

            private void Traiter(StringBuilder sortie)
            {
                if (_phrase.Length == 0) return;
                var segment = _phrase.ToString();
                _phrase.Clear();

                if (_fini)
                {
                    sortie.Append(segment);
                    return;
                }

                var horsBlocs = FinPrematureeGarde.HorsBlocsDArchive(segment, ref _blocOuvert);

                if (_retenu.Length > 0)
                {
                    if (Engage().IsMatch(segment))
                    {
                        // L'évaluation a lieu : rien n'est retiré.
                        sortie.Append(_retenu).Append(segment);
                        _retenu.Clear();
                        _fini = true;
                        return;
                    }
                    // v3 (Ismail) : la SUITE du message peut encore engager l'évaluation après une balise
                    // (« … [ARDOISE]Q1[/ARDOISE] … [DEBUT_EVALUATION] ») : on retient jusqu'à la fin du message. Sans
                    // engagement, la première balise et tout ce qui la suit repartent tels quels (Terminer).
                    if (_debutBalise < 0 && Balise().IsMatch(segment)) _debutBalise = _retenu.Length;
                    _retenu.Append(segment);
                    return;
                }

                if (_amorce.Length > 0 && string.IsNullOrWhiteSpace(segment))
                {
                    _amorce.Append(segment);
                    return;
                }

                if (!Balise().IsMatch(segment) && ProposeMaintenant(horsBlocs))
                {
                    // L'amorce en attente (« Voici ce que je te propose : ») part avec la proposition.
                    var aRetenir = _amorce.Length > 0 ? _amorce.ToString() + segment : segment;
                    _amorce.Clear();
                    var i = 0;
                    while (i < aRetenir.Length && char.IsWhiteSpace(aRetenir[i])) i++;
                    sortie.Append(aRetenir, 0, i);
                    _retenu.Append(aRetenir, i, aRetenir.Length - i);
                    return;
                }

                if (_amorce.Length > 0)
                {
                    sortie.Append(_amorce);
                    _amorce.Clear();
                }

                if (_blocOuvert is null && !Balise().IsMatch(segment) && segment.TrimEnd().EndsWith(':'))
                {
                    _amorce.Append(segment);
                    return;
                }

                sortie.Append(segment);
            }

            /// <summary>
            /// Ce qui remplace la proposition retirée : la relance (plus de 2 min), rien si le texte envoyé finit par une
            /// question (elle attend sa réponse), un mot de clôture si rien n'a été envoyé sous 2 min.
            /// </summary>
            private void Remplacer(StringBuilder sortie, string blancFinal)
            {
                Remplacee = true;
                _fini = true;
                var envoye = (_envoye.ToString() + sortie).TrimEnd();
                string? phrase =
                    envoye.EndsWith('?') ? null
                    : _relancer ? Relance
                    : envoye.Length == 0 ? Cloture
                    : null;
                if (phrase is not null)
                {
                    var dejaEnvoye = _envoye.ToString() + sortie;
                    var separateur = dejaEnvoye.Length == 0 || char.IsWhiteSpace(dejaEnvoye[^1]) ? string.Empty : " ";
                    sortie.Append(separateur).Append(phrase);
                }
                sortie.Append(blancFinal);
            }
        }
    }
}
