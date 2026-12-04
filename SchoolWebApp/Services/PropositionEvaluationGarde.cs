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
    /// secondes, sur un tour ordinaire, sans évaluation ouverte ni engagée, sans que l'élève la demande et sans que le
    /// professeur l'ait proposée au message précédent (il tient alors parole, voir la consigne), la phrase qui PROPOSE une
    /// évaluation notée maintenant, et tout ce qui la suit, sont retenus. À la fin du message :
    /// - si le texte retenu engage l'évaluation ([SUPPORT_EVALUATION] / [DEBUT_EVALUATION]), il part tel quel (rien à
    ///   proposer : elle a lieu) ;
    /// - sinon, il est remplacé par <see cref="Relance"/> (rendez-vous au prochain cours). Les blocs d'archive restent.
    /// Comme la proposition n'est ni affichée ni enregistrée, il n'y a plus de « oui » à retirer au tour suivant.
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

        public const string RendezVous =
            "On garde l'évaluation notée pour le début du prochain cours, pour la passer tranquillement.";

        public const string Relance = RendezVous + " En attendant, on continue avec un autre exercice ?";

        /// <summary>Une évaluation notée de la séance (« une petite évaluation », « un contrôle noté », « une interro »).</summary>
        [GeneratedRegex(
            @"\b(?:une|un)\s+(?:(?:petite?|courte?|vraie?|rapide|mini)[\s-]+)?(?:[ée]valuation|contr[oô]le|interro\w*|test\s+not[ée])\b"
            + @"|\b[ée]valuation\s+not[ée]e\b|\bcontr[oô]le\s+not[ée]\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex Evaluation();

        /// <summary>Une forme qui propose : question à l'élève, « on peut », « je te propose », ou « maintenant ».</summary>
        [GeneratedRegex(
            @"\btu\s+(?:veux|voudrais|serais|es\s+partant|te\s+sens)\b|\bveux[- ]tu\b|\bça\s+te\s+(?:dit|tente|va)\b"
            + @"|\bon\s+(?:peut|pourrait|fait|fais|passe|lance|tente|essaie)\b|\bje\s+te\s+propose\b|\bque\s+dirais[- ]tu\b"
            + @"|\bpartant\b|\btout\s+de\s+suite\b|\bmaintenant\b|\bdès\s+(?:maintenant|à\s+présent)\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex Propose();

        /// <summary>Un autre moment : ce n'est pas une proposition pour maintenant (rendez-vous, bilan de fin).</summary>
        [GeneratedRegex(
            @"\bprochain(?:e)?\s+(?:cours|s[ée]ance|fois)\b|\bla\s+prochaine\b|\bplus\s+tard\b|\bdemain\b|\bune\s+autre\s+fois\b"
            + @"|\bsemaine\s+prochaine\b|\bau\s+prochain\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex AutreMoment();

        /// <summary>L'élève parle d'une évaluation (il la demande, ou en parle) : la garde se tait, la consigne décide.</summary>
        [GeneratedRegex(@"[ée]valu|contr[oô]le|interro|\btest\b|\bnot[ée]e?\b|\bexamen", RegexOptions.IgnoreCase)]
        private static partial Regex ParleDEvaluation();

        [GeneratedRegex(@"\[(?:SUPPORT_EVALUATION|DEBUT_EVALUATION)\]")]
        private static partial Regex Engage();

        /// <summary>La phrase propose-t-elle une évaluation notée pour maintenant ?</summary>
        public static bool ProposeMaintenant(string? phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return false;
            return Evaluation().IsMatch(phrase) && Propose().IsMatch(phrase) && !AutreMoment().IsMatch(phrase);
        }

        /// <summary>
        /// La garde du tour, ou null : assez de temps, accueil, évaluation ouverte ou engagée, élève qui en parle, ou
        /// proposition faite au message précédent (le professeur tient parole : consigne du minuteur).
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

            var precedent = duProf.LastOrDefault();
            if (precedent is not null && Phrases(precedent).Any(ProposeMaintenant)) return null;

            return new Filtre(restant > FinPrematureeGarde.SeuilSecondes ? Relance : RendezVous);
        }

        private static IEnumerable<string> Phrases(string texte) =>
            Regex.Split(texte, @"(?<=[.!?…\n])");

        public sealed class Filtre
        {
            private readonly string _relance;
            private readonly StringBuilder _phrase = new();
            private readonly StringBuilder _retenu = new();
            private readonly StringBuilder _envoye = new();
            private string? _blocOuvert;

            public Filtre(string relance) => _relance = relance;

            /// <summary>Vrai si une proposition a été remplacée.</summary>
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
                _envoye.Append(sortie);
                if (_retenu.Length == 0) return sortie.ToString();

                var retenu = _retenu.ToString();
                _retenu.Clear();
                if (Engage().IsMatch(retenu)) return sortie.Append(retenu).ToString();

                Remplacee = true;
                var envoye = _envoye.ToString();
                var separateur = envoye.Length == 0 || char.IsWhiteSpace(envoye[^1]) ? string.Empty : " ";
                var fermetures = FinPrematureeGarde.FermeturesManquantes(envoye, retenu);
                if (fermetures.Length > 0)
                {
                    sortie.Append(fermetures);
                    separateur = "\n\n";
                }
                foreach (var bloc in FinPrematureeGarde.BlocsAGarder(retenu))
                {
                    sortie.Append(separateur).Append(bloc).Append("\n\n");
                    separateur = string.Empty;
                }
                return sortie.Append(separateur).Append(_relance).ToString();
            }

            private void Traiter(StringBuilder sortie)
            {
                if (_phrase.Length == 0) return;
                var segment = _phrase.ToString();
                _phrase.Clear();

                var horsBlocs = FinPrematureeGarde.HorsBlocsDArchive(segment, ref _blocOuvert);
                if (_retenu.Length > 0 || ProposeMaintenant(horsBlocs))
                {
                    if (_retenu.Length == 0)
                    {
                        var i = 0;
                        while (i < segment.Length && char.IsWhiteSpace(segment[i])) i++;
                        sortie.Append(segment, 0, i);
                        segment = segment[i..];
                    }
                    _retenu.Append(segment);
                    return;
                }

                sortie.Append(segment);
            }
        }
    }
}
