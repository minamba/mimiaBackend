using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LE PROFESSEUR NE CLÔT PAS LA SÉANCE TANT QU'IL RESTE DU TEMPS — signalement #124 (Adam, 30/11/2026, CE1 / Français,
    /// lot 16, 2 séances sur 4). Élève « noir » avec 302 s au compteur → « Bien lu, « noir » ! On arrête ici pour
    /// aujourd'hui, Adam… À bientôt ! » + [FICHE] + [RAPPORT] + [FIN_SEANCE] ; même chose à 614 s (« On s'arrête là pour
    /// aujourd'hui »). Le minuteur du tour (<see cref="Prompts.PromptsPedagogiques.MarqueurTempsDuTour"/>) dit déjà « Tu NE
    /// conclus PAS » : la consigne ne suffit pas. Le front refuse l'au revoir (la séance reste ouverte), mais l'enfant a lu
    /// et entendu « À bientôt », le bilan du parent est écrit trop tôt, et le professeur repart ensuite.
    ///
    /// GARANTIE DU CODE, en sortie (flux ET texte enregistré) : quand il reste plus de <see cref="SeuilSecondes"/> secondes,
    /// sur un tour ordinaire (pas d'accueil), et que l'élève n'a pas demandé à partir, la phrase qui CONCLUT (« on arrête »,
    /// « à bientôt », « au revoir », « pour aujourd'hui »…) et tout ce qui la suit sont retenus, de même qu'un bloc
    /// [FICHE] / [RAPPORT] / [FIN_SEANCE]. À la fin du message :
    /// - si [FIN_SEANCE] est dans le texte retenu, c'est une clôture prématurée : le texte retenu (adieux, fiche, bilan,
    ///   balise) est remplacé par <see cref="Relance"/> — rien n'est archivé, la séance continue ;
    /// - sinon, tout le texte retenu part tel quel (une phrase qui parlait seulement de « la prochaine fois »).
    /// Le texte d'avant la conclusion (le verdict « Bien lu, « noir » ! ») part normalement, phrase par phrase.
    ///
    /// PORTÉE GÉNÉRIQUE : tous les professeurs, toutes les matières (le minuteur est commun).
    /// </summary>
    public static partial class FinPrematureeGarde
    {
        /// <summary>Au-dessus, une clôture est prématurée (le minuteur demande le bilan à 90 s ; marge d'un tour).</summary>
        public const int SeuilSecondes = 120;

        public const string Relance =
            "Il nous reste encore du temps ensemble, on continue ! Tu veux continuer ce qu'on faisait, ou faire autre chose ?";

        /// <summary>Une phrase qui conclut la séance.</summary>
        [GeneratedRegex(
            @"\b(?:on|je)\s+(?:va\s+)?(?:s['’]\s*)?arr[eê]te(?:r)?\b|\bon\s+(?:va\s+)?s['’]\s*arr[eê]ter?\b"
            + @"|\b[àa]\s+bient[oô]t\b|\bau\s+revoir\b|\b[àa]\s+la\s+prochaine\b|\bpour\s+aujourd['’]\s*hui\b"
            + @"|\bc['’]\s*est\s+(?:tout|fini|termin[ée])\b|\bfin\s+de\s+(?:la|notre|cette)\s+s[ée]ance\b"
            + @"|\bon\s+se\s+(?:retrouve|revoit|dit)\b|\bbonne\s+(?:soir[ée]e|journ[ée]e|nuit|fin\s+de\s+journ[ée]e)\b"
            // Les langues des cours (corpus : « ¡Se acabó el tiempo, Adam! … ¡Hasta pronto! », « Hasta la próxima »).
            + @"|\bhasta\s+(?:pronto|luego|ma[ñn]ana|la\s+pr[oó]xima)\b|\badi[oó]s\b|\bnos\s+vemos\b|\bse\s+acab[oó]\b"
            + @"|\bgood\s*bye\b|\bsee\s+you\b|\btime\s+is\s+up\b|\bthat['’]?s\s+all\s+for\s+today\b"
            + @"|\bauf\s+wiedersehen\b|\bbis\s+(?:bald|morgen|zum\s+n[äa]chsten)\b|\btsch[üu]ss\b"
            + @"|\barrivederci\b|\ba\s+presto\b|\bci\s+vediamo\b|再见",
            RegexOptions.IgnoreCase)]
        private static partial Regex Conclut();

        [GeneratedRegex(@"\[(?:FICHE|RAPPORT|FIN_SEANCE)\]")]
        private static partial Regex BlocDeFin();

        /// <summary>Un bloc d'archive (compréhension orale, dictée, évaluation…) : il garde le travail fait, il reste.</summary>
        [GeneratedRegex(@"\[(?<nom>[A-Z_]{4,})\][\s\S]*?\[/\k<nom>\]")]
        private static partial Regex BlocDArchive();

        /// <summary>Les blocs d'archive du texte retenu, sauf la fiche et le bilan de fin (écrits à la vraie fin).</summary>
        public static IEnumerable<string> BlocsAGarder(string retenu) =>
            BlocDArchive().Matches(retenu)
                .Where(m => BalisesMalEcrites.Connues.Contains(m.Groups["nom"].Value)
                    && m.Groups["nom"].Value is not ("FICHE" or "RAPPORT"))
                .Select(m => m.Value);

        [GeneratedRegex(@"\[(?<nom>[A-Z_]{4,})\]")]
        private static partial Regex OuvertureDeBloc();

        private static bool EstBlocDArchive(string nom) =>
            BalisesMalEcrites.Connues.Contains(nom) && nom is not ("FICHE" or "RAPPORT");

        /// <summary>
        /// Le segment sans le texte des blocs d'archive (« [COMPREHENSION_ORALE]…[/COMPREHENSION_ORALE] ») ;
        /// <paramref name="ouvert"/> porte le bloc resté ouvert d'un segment au suivant.
        /// </summary>
        public static string HorsBlocsDArchive(string segment, ref string? ouvert)
        {
            var visible = new StringBuilder();
            var i = 0;
            while (i < segment.Length)
            {
                if (ouvert is not null)
                {
                    var fin = "[/" + ouvert + "]";
                    var j = segment.IndexOf(fin, i, StringComparison.Ordinal);
                    if (j < 0) break;
                    i = j + fin.Length;
                    ouvert = null;
                    continue;
                }
                var m = OuvertureDeBloc().Match(segment, i);
                while (m.Success && !EstBlocDArchive(m.Groups["nom"].Value)) m = m.NextMatch();
                if (!m.Success)
                {
                    visible.Append(segment, i, segment.Length - i);
                    break;
                }
                visible.Append(segment, i, m.Index - i);
                ouvert = m.Groups["nom"].Value;
                i = m.Index + m.Length;
            }
            return visible.ToString();
        }

        [GeneratedRegex(@"\[/(?<nom>[A-Za-z_]{2,})\]")]
        private static partial Regex FermetureDeBloc();

        /// <summary>
        /// Les fermetures (« [/ES] ») des blocs ouverts dans le texte parti et fermés seulement dans le texte retenu, qui
        /// va être remplacé. Sans elles, la relance tomberait dans le bloc (lue en espagnol, ou cachée).
        /// </summary>
        public static string FermeturesManquantes(string envoye, string retenu)
        {
            var sb = new StringBuilder();
            foreach (Match f in FermetureDeBloc().Matches(retenu))
            {
                var nom = f.Groups["nom"].Value;
                var ouvre = "[" + nom + "]";
                var ferme = "[/" + nom + "]";
                // Ouvert dans le texte retenu lui-même, avant cette fermeture : le bloc est entier dans le retenu.
                if (retenu.LastIndexOf(ouvre, f.Index, StringComparison.Ordinal) >= 0) continue;
                if (Compter(envoye, ouvre) > Compter(envoye, ferme) + Compter(sb.ToString(), ferme)) sb.Append(ferme);
            }
            return sb.ToString();
        }

        private static int Compter(string texte, string motif)
        {
            var n = 0;
            for (var i = texte.IndexOf(motif, StringComparison.Ordinal); i >= 0;
                 i = texte.IndexOf(motif, i + motif.Length, StringComparison.Ordinal)) n++;
            return n;
        }

        /// <summary>L'élève demande à partir ou à arrêter : sa clôture est voulue.</summary>
        [GeneratedRegex(@"\barr[eê]t|\bstop\b|\bj['’]\s*ai\s+fini\b|\bje\s+(?:dois|vais|veux)\s+(?:partir|y\s+aller|m['’]en\s+aller)\b|\bfini\s+pour\s+aujourd",
            RegexOptions.IgnoreCase)]
        private static partial Regex DemandeDArret();

        /// <summary>La garde du tour, ou null (temps presque écoulé, accueil, élève qui part).</summary>
        public static Filtre? Depuis(string? messageEleve, int? secondesRestantes, TypeAccueil accueil)
        {
            if (secondesRestantes is not int restant || restant <= SeuilSecondes) return null;
            if (accueil != TypeAccueil.Aucun) return null;
            var parole = ProcheDe.ParoleDeLEleve(messageEleve ?? string.Empty);
            // #124 (CORRIGER d'Ismail) : la MÊME liste que le front (« je suis fatigué », « je pars », « merci beaucoup »…) ;
            // le motif « arrêt » d'origine reste en plus (prudent : « Le chat s'arrête » éteint aussi la garde).
            if (LecteurAuRevoir.DitAuRevoir(parole) || DemandeDArret().IsMatch(parole)
                || DepartsDeLEleve.DemandeArret(parole)) return null;
            return new Filtre();
        }

        public sealed class Filtre
        {
            private readonly StringBuilder _phrase = new();
            private readonly StringBuilder _retenu = new();

            /// <summary>Vrai si une clôture prématurée a été remplacée.</summary>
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
                Noter(sortie);
                return sortie.ToString();
            }

            public string Terminer()
            {
                var sortie = new StringBuilder();
                Traiter(sortie);
                if (_retenu.Length == 0) return sortie.ToString();

                var retenu = _retenu.ToString();
                _retenu.Clear();
                if (retenu.Contains("[FIN_SEANCE]", StringComparison.Ordinal))
                {
                    Remplacee = true;
                    // Les blancs qui précèdent la conclusion sont déjà partis ; la relance prend sa place.
                    Noter(sortie);
                    var separateur = _rienEnvoye || char.IsWhiteSpace(_finEnvoyee) ? string.Empty : "\n\n";
                    // #124 (CORRIGER d'Ismail) : un bloc ouvert dans le texte déjà parti et fermé dans le texte retenu
                    // (« [ES]¡Muy bien, Adam! … ¡Hasta pronto![/ES] ») est refermé ici : la relance française n'y tombe pas.
                    var fermetures = FermeturesManquantes(_envoye.ToString(), retenu);
                    if (fermetures.Length > 0)
                    {
                        sortie.Append(fermetures);
                        separateur = "\n\n";
                    }
                    // Les blocs d'archive (invisibles) restent, avant la relance : le travail fait est archivé.
                    foreach (var bloc in BlocsAGarder(retenu))
                    {
                        sortie.Append(separateur).Append(bloc).Append("\n\n");
                        separateur = string.Empty;
                    }
                    return sortie.Append(separateur).Append(Relance).ToString();
                }

                return sortie.Append(retenu).ToString();
            }

            private bool _rienEnvoye = true;
            private char _finEnvoyee;

            /// <summary>Tout le texte déjà parti (une sortie neuve par appel de Noter), pour refermer un bloc ouvert.</summary>
            private readonly StringBuilder _envoye = new();

            private void Noter(StringBuilder sortie)
            {
                if (sortie.Length == 0) return;
                _rienEnvoye = false;
                _finEnvoyee = sortie[^1];
                _envoye.Append(sortie);
            }

            /// <summary>Le bloc d'archive ouvert (nom), à la fin du texte déjà traité ; null hors bloc.</summary>
            private string? _blocOuvert;

            private void Traiter(StringBuilder sortie)
            {
                if (_phrase.Length == 0) return;
                var segment = _phrase.ToString();
                _phrase.Clear();

                // #124 (CORRIGER d'Ismail) : un mot d'adieu DANS un bloc d'archive (« passage: Ana dijo adiós… ») ne
                // conclut rien : le texte des blocs d'archive est ignoré pour reconnaître une conclusion.
                var horsBlocs = HorsBlocsDArchive(segment, ref _blocOuvert);
                if (_retenu.Length > 0 || Conclut().IsMatch(horsBlocs) || BlocDeFin().IsMatch(segment))
                {
                    // Les blancs de tête (« \n\n » avant la conclusion) restent dans la sortie, pas dans le retenu.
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
