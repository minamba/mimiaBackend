using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// « OUI » N'EST JAMAIS LA RÉPONSE AU MOT DONNÉ — GARANTIE DU CODE — KO retest #72 lot 10 (Adam, 30/11/2026, CE1,
    /// Adrien, contraires). « Un autre contraire : joyeux. » → « oui » → « Oui, « joyeux » et « triste » vont ensemble ! »
    /// + tableau « joyeux → triste », puis le rapport « a trouvé seul le contraire de « joyeux » ». 3e retour du même bug :
    /// au lot 8, le fait du code partait et le modèle l'a ignoré (il reprend l'ouverture « Oui, … ! » de son propre
    /// message). Une consigne de plus ne tiendrait pas : le code garde la sortie.
    ///
    /// Actif SEULEMENT quand le fait nommé de <see cref="CalculAuTableau.MotDonneDuFait"/> est parti (l'élève n'a écrit
    /// qu'un acquiescement, le dernier message du prof donnait un mot sans rien demander). La réponse est retenue en
    /// entier (réponse courte, rare), puis :
    ///   - elle VALIDE (ouverture « Oui / Bravo / Super… », « vont ensemble », le contraire donné entre guillemets à côté
    ///     du mot, ou le mot rempli au tableau « joyeux → triste ») → remplacée par le message du code, qui redemande ;
    ///   - sinon elle passe telle quelle, avec la question du code à la fin si elle n'en posait aucune.
    ///
    /// KO retest #72 lot 13 (Adam, 30/11/2026, 4e retour) : « Chaud, c'est le contraire de quoi ? » → « oui » → « Oui,
    /// « froid » est bien le contraire de « chaud » ! » ; « Rapide, c'est le contraire de quoi ? » → « ouais » → « Bien !
    /// Ouais, le contraire de rapide, c'est « lent ». » + tableau « rapide → lent ». CAUSE : le garde ne s'allumait que si
    /// le FAIT partait, et le fait exige un message du prof SANS question ; ici le prof posait une vraie question ouverte,
    /// donc ni fait ni garde. Et même allumé, le garde laissait passer une réponse qu'il ne reconnaissait pas comme une
    /// validation (« Bien ! Ouais, … c'est « lent » »). GARANTIE PAR L'ÉTAT, plus par la formulation (<see cref="Depuis"/>) :
    /// l'élève n'a écrit qu'un acquiescement ET un mot attend sa réponse (donné sans question, ou demandé par une question
    /// OUVERTE « X, c'est le contraire de quoi ? / le contraire de X, c'est quoi ? / quel est le contraire de X ? ») → le
    /// code répond, quelle que soit la phrase du modèle (seuls les blocs de clôture sont gardés). Une question FERMÉE
    /// (« Lent, c'est bien le contraire de rapide ? », « est-ce que… ? », « prête ? » en dernier) n'allume rien : « oui » y
    /// répond.
    /// </summary>
    public sealed partial class OuiSansReponseGarde(string cite, string mot, bool contraires)
    {
        private readonly StringBuilder _tampon = new();

        /// <summary>Le message du code, si la réponse du modèle a été remplacée.</summary>
        public string? Remplacement { get; private set; }

        /// <summary>Vrai si la réponse du modèle validait le « oui » ou donnait la réponse (pour le journal seulement).</summary>
        public bool ModeleValidait { get; private set; }

        public string Passer(string? fragment)
        {
            if (!string.IsNullOrEmpty(fragment)) _tampon.Append(fragment);
            return string.Empty;
        }

        public string Terminer()
        {
            var texte = _tampon.ToString();
            _tampon.Clear();
            // KO #72 lot 13 : le code répond TOUJOURS (une relance du modèle peut donner le mot sans guillemets ni
            // tableau : « le contraire de rapide, c'est lent »). Valide ne sert plus qu'au journal.
            ModeleValidait = Valide(texte, mot);
            // Contrôle d'Ismail (v2) : les blocs de clôture ([RAPPORT], [FICHE], [FIN_SEANCE]) sont recopiés après le
            // message du code (sinon le compte rendu de fin de séance serait perdu). Jamais l'[ARDOISE] (la réponse).
            Remplacement = MessageDuCode(cite, mot, contraires);
            var cloture = string.Concat(Cloture().Matches(texte).Select(c => "\n\n" + c.Value.Trim()));
            return Remplacement + cloture;
        }

        /// <summary>
        /// KO #72 lot 13 : le garde du tour, ou null. Allumé quand l'élève n'a écrit qu'un acquiescement ET qu'un mot attend
        /// sa réponse : le mot nommé par le fait (mot donné sans question, jeu des contraires en cours), ou le mot d'une
        /// question OUVERTE sur un contraire, la dernière question dite du dernier message du prof.
        /// </summary>
        public static OuiSansReponseGarde? Depuis(string? messageEleve, IReadOnlyList<string?> derniersMessagesDuProf)
        {
            if (CalculAuTableau.MotDonneDuFait(messageEleve) is { } fait && JeuDesContraires(derniersMessagesDuProf))
                return new OuiSansReponseGarde(fait.Cite, fait.Mot, contraires: true);
            if (CalculAuTableau.AcquiescementDeLEleve(messageEleve) is not { } cite) return null;
            if (MotDeLaQuestionOuverte(derniersMessagesDuProf.LastOrDefault()) is not { } mot) return null;
            // « Oui, c'est le contraire de quoi ? » : là, « non » est la réponse ; « oui » au contraire de « non » aussi.
            if (Normaliser(mot) is "oui" or "non") return null;
            return new OuiSansReponseGarde(cite, mot, contraires: true);
        }

        /// <summary>
        /// Le mot demandé par la DERNIÈRE question dite du message (hors blocs [BALISE]), si c'est une question OUVERTE sur
        /// son contraire ; null sinon (question fermée, question d'attente, autre sujet). Sans mot dans la question
        /// (« Et celui-là, c'est le contraire de quoi ? »), la seule case à trouver du tableau (« chaud → ? »).
        /// </summary>
        public static string? MotDeLaQuestionOuverte(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;
            var dit = Dit(message).Replace('\u00A0', ' ').Replace('\u202F', ' ').Replace("*", "");
            var fin = dit.LastIndexOf('?');
            if (fin < 0) return null;
            var debut = dit.LastIndexOfAny(['.', '!', '?', '…', ':', '\n'], Math.Max(0, fin - 1)) + 1;
            var q = Regex.Replace(dit[debut..(fin + 1)].Replace("«", " ").Replace("»", " ").Replace('’', '\'').Replace('"', ' '),
                @"\s+", " ").Trim().ToLower(CultureInfo.GetCultureInfo("fr-FR"));
            if (q.Length > 120 || Normaliser(q).StartsWith("est ce qu", StringComparison.Ordinal)) return null;

            foreach (var motif in QuestionsOuvertes)
            {
                var m = motif.Match(q);
                // « Et celui-là, c'est le contraire de quoi ? » : « celui-là » n'est pas le mot, le motif sans mot suit.
                if (!m.Success || (m.Groups["mot"].Success && PasUnMot.Contains(m.Groups["mot"].Value))) continue;
                if (m.Groups["mot"].Success) return m.Groups["mot"].Value;
                // Pas de mot dans la question : la seule case à trouver du tableau.
                var cases = Blocs().Matches(message).SelectMany(b => CaseDuTableau().Matches(b.Value))
                    .Select(c => c.Groups["g"].Value.Trim().Trim('«', '»', '"', ' ')).Distinct().ToList();
                return cases.Count == 1 && cases[0].Length > 0 ? cases[0].ToLower(CultureInfo.GetCultureInfo("fr-FR")) : null;
            }
            return null;
        }

        private const string MotCherche = @"(?<mot>\p{L}[\p{L}\-]*)";

        private static readonly Regex[] QuestionsOuvertes =
        [
            // « Chaud, c'est le contraire de quoi ? », « Et rapide, c'est le contraire de quoi ? »
            new(@"^(?:et\s+)?" + MotCherche + @"\s*,?\s*c'est\s+(?:le\s+)?contraire\s+de\s+quoi\s*\?$"),
            // « Rapide, le contraire de rapide, c'est quoi ? », « Le contraire de rapide, ce serait quoi ? »
            new(@"contraire\s+(?:de\s+|d')" + MotCherche + @"\s*,?\s*(?:c'est|ce\s+serait|ça\s+fait|ça\s+donne)\s+quoi\s*\?$"),
            // « Quel est le contraire de chaud ? », « Et quel serait le contraire de grand ? »
            new(@"^(?:et\s+|alors\s+|donc\s+)?quel(?:le)?\s+(?:est|serait)\s+(?:donc\s+|alors\s+)?le\s+contraire\s+(?:de\s+|d')" + MotCherche + @"\s*\?$"),
            // Corpus réel : « qu'est-ce qui est le contraire de « chaud » ? » ; « c'est quoi le contraire de grand ? »,
            // « quel mot est le contraire de lent ? »
            new(@"^(?:et\s+|alors\s+|donc\s+)?(?:qu'est-ce\s+qui\s+est|c'est\s+quoi|quel\s+mot\s+(?:est|serait|veut\s+dire))\s+(?:donc\s+)?le\s+contraire\s+(?:de\s+|d')" + MotCherche + @"\s*\?$"),
            // « Et le contraire de grand ? », « Le contraire de lent ? »
            new(@"^(?:et\s+)?(?:le\s+)?contraire\s+(?:de\s+|d')" + MotCherche + @"\s*\?$"),
            // Sans mot : « Et celui-là, c'est le contraire de quoi ? », « C'est le contraire de quoi ? », « Quel est son contraire ? »
            new(@"^(?:et\s+)?(?:(?:celui-ci|celui-là|ce\s+mot(?:-là)?|le\s+suivant|lui)\s*,?\s*)?c'est\s+le\s+contraire\s+de\s+quoi\s*\?$"),
            new(@"^(?:et\s+)?quel(?:le)?\s+est\s+(?:donc\s+)?son\s+contraire\s*\?$"),
        ];

        private static readonly HashSet<string> PasUnMot = ["quoi", "ça", "cela", "lui", "ce", "cette", "son", "celui-ci", "celui-là"];

        /// <summary>Une case à trouver au tableau : « chaud → ? ».</summary>
        [GeneratedRegex(@"(?m)^[ \t]*[«""]?[ \t]*(?<g>[^→=:<>\r\n\[\]?]+?)[ \t]*[»""]?[ \t]*(?:→|->|=>)[ \t]*[?？]+[ \t]*\r?$")]
        private static partial Regex CaseDuTableau();

        /// <summary>Le jeu des contraires est-il en cours (« contraire » dans les derniers messages du prof) ?</summary>
        public static bool JeuDesContraires(IEnumerable<string?> derniersMessagesDuProf) =>
            derniersMessagesDuProf.Any(m => m is not null && Normaliser(m).Contains("contraire"));

        public static string Question(string mot, bool contraires)
        {
            var m = mot.ToLower(CultureInfo.GetCultureInfo("fr-FR"));
            return contraires ? $"Quel est le contraire {De(m)}« {m} » ?" : $"Quelle est ta réponse pour « {m} » ?";
        }

        // 🟡 Ismail (#72 lot 13) : « le contraire d'« ajouter » », « d'« heureux » », mais « de « haut » », « de « oui » ».
        private static readonly string[] HAspire =
            ["hach", "hai", "hal", "ham", "hanc", "hand", "hang", "hant", "harc", "hard", "hare", "harg", "hari",
             "harp", "has", "hat", "hau", "hav", "heri", "hero", "het", "heu", "hib", "hid", "hie", "hoc", "hol", "hom",
             "hon", "hor", "hot", "hou", "hub", "hue", "hui", "hur", "hus", "hut"];
        private static readonly string[] HMuetMalgreLePrefixe = ["heroi", "heure", "heureu", "horizon", "horaire", "horloge", "horreur", "horribl", "hospital", "hote", "hotel", "huile", "huitre", "humai", "humbl", "humeur", "humid", "honnet", "honneur", "honor", "homme", "homonym", "homogen", "holistiq", "hormon"];
        private static readonly string[] SansElision = ["oui", "onze", "onzieme", "ouistiti", "ouate"];
        private static readonly string[] HMuetMots = ["hier"]; // « hie » est aspiré (hibou… hiérarchie) mais « hier » est muet : mot exact, pas préfixe (sinon « hiérarchie »).

        /// <summary>« de » ou « d' » devant le mot (voyelle ou h muet ; h aspiré, « oui », « onze », y : « de »).</summary>
        public static string De(string mot)
        {
            var n = Normaliser(mot.Trim());
            if (n.Length == 0 || SansElision.Any(s => n == s)) return "de ";
            if ("aeiouœæ".Contains(n[0]) || HMuetMots.Any(s => n == s)) return "d'";
            if (n[0] != 'h') return "de ";
            if (HMuetMalgreLePrefixe.Any(n.StartsWith)) return "d'";
            return HAspire.Any(n.StartsWith) ? "de " : "d'";
        }

        public static string MessageDuCode(string cite, string mot, bool contraires)
        {
            var c = string.IsNullOrWhiteSpace(cite) ? "Oui" : char.ToUpper(cite.Trim()[0], CultureInfo.GetCultureInfo("fr-FR")) + cite.Trim()[1..];
            var m = mot.ToLower(CultureInfo.GetCultureInfo("fr-FR"));
            return $"« {c} », ce n'est pas encore une réponse pour « {m} ». {Question(mot, contraires)}";
        }

        /// <summary>La réponse valide-t-elle le « oui », ou donne-t-elle la réponse pour <paramref name="mot"/> ?</summary>
        public static bool Valide(string texte, string mot)
        {
            var dit = Dit(texte);
            var n = Normaliser(dit);
            if (Ouverture().IsMatch(n) || Eloge().IsMatch(n)) return true;

            var motN = Normaliser(mot);
            // Le contraire donné à côté du mot : une phrase dite qui cite le mot ET un autre mot entre guillemets.
            foreach (var phrase in Regex.Split(dit, @"(?<=[.!?…])\s+|\n+"))
            {
                var cites = Regex.Matches(phrase, "«\\s*([^»]+?)\\s*»").Select(x => Normaliser(x.Groups[1].Value)).ToList();
                if (cites.Contains(motN) && cites.Any(x => x.Length > 0 && x != motN)) return true;
            }

            // Le mot rempli au tableau : « joyeux → triste » (une case encore à trouver, « joyeux → ? », ne compte pas).
            foreach (Match bloc in Blocs().Matches(texte))
            {
                foreach (var ligne in bloc.Value.Split('\n'))
                {
                    var l = Regex.Match(ligne, @"^\s*[«""]?\s*(?<g>[^→=:\-<>]+?)\s*[»""]?\s*(?:→|->|=>|=|:|–|—)\s*(?<d>.*?)\s*$");
                    if (!l.Success || Normaliser(l.Groups["g"].Value) != motN) continue;
                    var droite = Regex.Replace(l.Groups["d"].Value, @"\[/?[A-Z][A-Z_]*[^\]]*\]", "");
                    if (Regex.Replace(droite, @"[?？…_.\s]", "").Length > 0) return true;
                }
            }
            return false;
        }

        /// <summary>Le texte dit : sans les blocs [BALISE]…[/BALISE] (tableau compris) ni les balises seules.</summary>
        private static string Dit(string texte) => Regex.Replace(Blocs().Replace(texte, "\n"), @"\[[^\]]*\]", " ");

        [GeneratedRegex(@"\[(?<b>[A-Z][A-Z_]*)[^\]]*\][\s\S]*?\[/\k<b>\]")]
        private static partial Regex Blocs();

        [GeneratedRegex(@"\[(?<b>RAPPORT|FICHE)\b[^\]]*\][\s\S]*?\[/\k<b>\]|\[FIN_SEANCE\]")]
        private static partial Regex Cloture();

        [GeneratedRegex(@"^(?:oh\s+)?(?:oui|ouais|bravo|super|exact|exactement|parfait|tres bien|bien joue|genial|c est ca|bonne reponse|voila|excellent|magnifique|bien vu|tout a fait|absolument|yes|top|impeccable|felicitations|waouh|wahou|formidable|incroyable)(?![a-z])")]
        private static partial Regex Ouverture();

        [GeneratedRegex(@"(?<![a-z])(?:vont (?:bien |tres bien )?ensemble|va (?:bien )?avec|bonne reponse|bien trouve|tu as trouve|tu l as trouve|c est (?:bien |tout a fait )?(?:ca|juste|exact)|bravo)(?![a-z])")]
        private static partial Regex Eloge();

        /// <summary>Minuscules, sans accents ; apostrophes, tirets et ponctuation en espaces.</summary>
        private static string Normaliser(string texte)
        {
            var sansAccents = new string(texte.Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                .ToArray());
            var espaces = Regex.Replace(sansAccents.ToLowerInvariant(), @"['’\-–—,;:!?.…«»""*]", " ");
            return Regex.Replace(espaces, @"\s+", " ").Trim();
        }
    }
}
