using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LE TABLEAU MONTRE CE QUE L'ENFANT A ÉCRIT, JAMAIS SA VERSION CORRIGÉE — signalement #89, 4e retour (Adam, retest du
    /// lot 9, 30/11/2026, CE1, rédaction). Les rappels de <see cref="NouvelleVersionDuTexte"/> et le bloc
    /// <see cref="RelectureCachee"/> partaient, et pourtant :
    /// • AVANT que l'élève écrive (« je l'écris et tu m'aides à corriger »), le tableau affichait déjà « Le chat se réveille et
    ///   il mange sa pâtée. Il est content. / Après, il va dormir dans son panier. » : le professeur avait retrouvé, dans la
    ///   fenêtre d'historique (les séances d'avant, même élève), les textes de l'enfant et les avait réécrits propres ;
    /// • « Elle est bien corrigée. » avec cinq fautes, le tableau montrant la version propre ;
    /// • « Alors : « après, il va dormir dans son panier. » » : la phrase corrigée dite à sa place.
    ///
    /// CAUSE PROFONDE : tout reposait sur l'obéissance du modèle à une consigne (« n'écris jamais la version corrigée »), au
    /// milieu d'un long prompt et d'un historique qui CONTIENT déjà des versions corrigées. Le banc du lot 7 tournait sur un
    /// prompt court : il passait, la production non. Rien, dans le code, ne vérifiait ce qui sortait.
    ///
    /// Ici le CODE le garantit, sur les tours où l'élève fait corriger son texte (sa demande dans ce message ou ses
    /// <see cref="NouvelleVersionDuTexte.MessagesDeLaDemandePourUnMot"/> messages d'avant) :
    /// 1. une ligne du tableau, ou une citation « … » de 4 mots ou plus, qui ressemble à l'un de ses textes (60 % de mots
    ///    communs dans les deux sens, à 2 lettres près) SANS être ce qu'il a écrit est remplacée par ce qu'il a écrit,
    ///    mot pour mot (texte récent), ou retirée (texte d'une séance d'avant) ; un tableau vidé disparaît ;
    /// 2. quand le code voit lui-même une faute SÛRE dans le texte qu'il vient d'envoyer (majuscule d'une phrase, point
    ///    final, « il et »), une phrase qui déclare le texte juste (« bien corrigée », « tout est juste », « plus de
    ///    faute », « bien écrit »…) est remplacée par <see cref="PhraseIlResteDesFautes"/>.
    /// Le flux est retenu phrase par phrase (et bloc [ARDOISE] entier) sur ces tours seulement.
    /// </summary>
    public sealed partial class TexteFideleAuTableau
    {
        public const string PhraseIlResteDesFautes = "Tu avances bien, mais il reste encore des fautes dans ton texte.";

        private const string OuvreArdoise = "[ARDOISE]";
        private const string FermeArdoise = "[/ARDOISE]";
        private const int MotsMinCitation = 4;
        private const double Ressemblance = 0.6;

        private readonly List<string> _recents;
        private readonly List<string> _anciens;
        private readonly bool _gardeVerdict;
        private readonly StringBuilder _retenu = new();

        /// <summary>Lignes ou citations remplacées / retirées, phrases de verdict remplacées (pour le journal).</summary>
        public int Remplacements { get; private set; }

        /// <param name="textesRecents">Ses textes du tour et de ses derniers messages : une version fautive est remise mot pour mot.</param>
        /// <param name="textesAnciens">Ses textes plus anciens (séances d'avant) : une version réécrite est retirée.</param>
        /// <param name="gardeVerdict">Le code voit au moins une faute sûre dans le texte du tour (<see cref="FautesSures"/>).</param>
        public TexteFideleAuTableau(IEnumerable<string?> textesRecents, IEnumerable<string?> textesAnciens, bool gardeVerdict)
        {
            _recents = Unites(textesRecents);
            _anciens = Unites(textesAnciens).Where(a => !_recents.Contains(a)).ToList();
            _gardeVerdict = gardeVerdict;
        }

        /// <summary>Le texte entier, corrigé comme le flux (texte enregistré).</summary>
        public string Corriger(string? texte)
        {
            if (string.IsNullOrEmpty(texte)) return texte ?? string.Empty;
            var f = new TexteFideleAuTableau(_recents, _anciens, _gardeVerdict);
            var sortie = f.Passer(texte) + f.Terminer();
            Remplacements += f.Remplacements;
            return sortie;
        }

        public string Passer(string? fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return string.Empty;
            var sortie = new StringBuilder();
            foreach (var c in fragment)
            {
                _retenu.Append(c);
                // Fin de phrase, ou fin d'un tableau (pas un « » » : la phrase continue souvent après une citation).
                var fin = c is '.' or '!' or '?' or '\n'
                    || (c == ']' && _retenu.ToString().EndsWith(FermeArdoise, StringComparison.OrdinalIgnoreCase));
                if (fin && PeutSortir()) sortie.Append(Vider());
            }

            return sortie.ToString();
        }

        public string Terminer() => Vider();

        // On ne lâche le retenu qu'en fin de phrase, hors d'un tableau ou d'une citation ouverts.
        private bool PeutSortir()
        {
            var s = _retenu.ToString();
            if (Compte(s, OuvreArdoise) > Compte(s, FermeArdoise)) return false;
            if (s.Count(ch => ch == '«') > s.Count(ch => ch == '»')) return false;
            if (s.EndsWith('[')) return false;
            // Un « [ARD… » commencé mais pas encore lisible.
            var dernier = s.LastIndexOf('[');
            if (dernier >= 0 && s.IndexOf(']', dernier) < 0) return false;
            return true;
        }

        private string Vider()
        {
            var s = _retenu.ToString();
            _retenu.Clear();
            return s.Length == 0 ? s : Transformer(s);
        }

        private string Transformer(string s)
        {
            s = Tableaux().Replace(s, m =>
            {
                var lignes = m.Groups["c"].Value.Replace("\r\n", "\n").Split('\n');
                var gardees = new List<string>();
                var change = false;
                foreach (var ligne in lignes)
                {
                    var r = Fidele(ligne);
                    if (r is null) { change = true; continue; }
                    if (!ReferenceEquals(r, ligne) && r != ligne) change = true;
                    gardees.Add(r);
                }

                if (!change) return m.Value;
                if (gardees.All(l => l.Trim().Length == 0)) return string.Empty;
                return OuvreArdoise + string.Join("\n", gardees) + FermeArdoise;
            });

            s = Citations().Replace(s, m =>
            {
                var r = Fidele(m.Groups["c"].Value);
                if (r is null) return "ta phrase";
                return r == m.Groups["c"].Value ? m.Value : "« " + r.Trim() + " »";
            });

            if (_gardeVerdict && s.IndexOf(OuvreArdoise, StringComparison.OrdinalIgnoreCase) < 0 && DeclareToutJuste(s))
            {
                Remplacements++;
                var debut = s.Length - s.TrimStart().Length;
                return s[..debut] + PhraseIlResteDesFautes + (s.EndsWith('\n') ? "\n" : " ");
            }

            return s;
        }

        /// <summary>
        /// La ligne telle qu'elle peut sortir : inchangée, remplacée par SON texte (récent), ou null (version réécrite d'un
        /// texte ancien : retirée).
        /// </summary>
        private string? Fidele(string ligne)
        {
            var nette = ligne.Trim();
            var mots = MotsDe(nette);
            if (mots.Count < MotsMinCitation) return ligne;
            if (_recents.Concat(_anciens).Any(u => MemeTexte(nette, u))) return ligne;

            var recent = Ressemble(mots, _recents);
            if (recent is not null)
            {
                Remplacements++;
                return ligne[..(ligne.Length - ligne.TrimStart().Length)] + recent;
            }

            var ancien = Ressemble(mots, _anciens);
            if (ancien is not null)
            {
                Remplacements++;
                return null;
            }

            return ligne;
        }

        private static string Net(string s) => Regex.Replace(s.Trim(), @"\s+", " ");

        // Ce qu'il a écrit, aux blancs près ; le professeur peut ne pas reprendre SA ponctuation finale (il n'en ajoute pas).
        private static bool MemeTexte(string ligne, string sien)
            => Net(ligne) == Net(sien) || Net(ligne) == Net(sien).TrimEnd('.', '!', '?', '…', ' ');

        /// <summary>
        /// La phrase déclare son TEXTE juste. Pas un mot cité (« « dormir » bien écrit », « tu as bien corrigé « jardin » » :
        /// un éloge partiel reste), ni « pour que ce soit tout juste ».
        /// </summary>
        private static bool DeclareToutJuste(string phrase)
        {
            foreach (Match m in VerdictJuste().Matches(phrase))
            {
                var avant = phrase[Math.Max(0, m.Index - 25)..m.Index];
                var apres = phrase[(m.Index + m.Length)..].TrimStart();
                if (apres.StartsWith('«')) continue;
                // « « dormir » bien écrit » : un MOT cité juste avant (3 mots au plus) ; une phrase citée ne compte pas.
                var ferme = avant.LastIndexOf('»');
                if (ferme >= 0)
                {
                    var finCitation = Math.Max(0, m.Index - 25) + ferme;
                    var ouvre = phrase.LastIndexOf('«', finCitation);
                    if (ouvre >= 0 && MotsDe(phrase[(ouvre + 1)..finCitation]).Count <= 3) continue;
                }

                if (Regex.IsMatch(avant, @"\b(?:soit|mots?)\s*$", RegexOptions.IgnoreCase)) continue;
                return true;
            }

            return false;
        }

        private static string? Ressemble(List<string> mots, List<string> unites)
        {
            string? meilleur = null;
            var score = 0.0;
            foreach (var u in unites)
            {
                var motsU = MotsDe(u);
                if (motsU.Count < MotsMinCitation) continue;
                var a = mots.Count(m => motsU.Any(x => Proche(m, x))) / (double)mots.Count;
                var b = motsU.Count(x => mots.Any(m => Proche(m, x))) / (double)motsU.Count;
                var s = Math.Min(a, b);
                if (s >= Ressemblance && s >= score) { score = s; meilleur = u; } // à égalité, le plus récent
            }

            return meilleur;
        }

        private static bool Proche(string a, string b)
            => a == b || (a.Length >= 3 && b.Length >= 3 && NouvelleVersionDuTexte.Ecart(a, b) <= 2);

        private static List<string> MotsDe(string s)
            => Mot().Matches(FaitEntreCrochets().Replace(s, " "))
                .Select(m => NouvelleVersionDuTexte.SansAccent(m.Value.ToLowerInvariant())).ToList();

        /// <summary>Ses textes, entiers et phrase par phrase (une ligne du tableau peut n'en reprendre qu'une phrase).</summary>
        private static List<string> Unites(IEnumerable<string?> textes)
        {
            var unites = new List<string>();
            foreach (var t in textes)
            {
                if (string.IsNullOrWhiteSpace(t)) continue;
                var dit = FaitEntreCrochets().Replace(t, " ").Trim();
                // « Je continue l'histoire : le chat… » : le texte est ce qui suit les deux-points.
                var deuxPoints = dit.IndexOf(':');
                if (deuxPoints >= 0 && MotsDe(dit[(deuxPoints + 1)..]).Count >= MotsMinCitation) dit = dit[(deuxPoints + 1)..].Trim();
                foreach (var u in new[] { dit }.Concat(Phrases().Split(dit)))
                {
                    var n = u.Trim();
                    if (n.Length > 0 && MotsDe(n).Count >= MotsMinCitation && !unites.Contains(n)) unites.Add(n);
                }
            }

            return unites;
        }

        private static int Compte(string s, string balise)
        {
            var n = 0;
            for (var i = s.IndexOf(balise, StringComparison.OrdinalIgnoreCase); i >= 0;
                 i = s.IndexOf(balise, i + balise.Length, StringComparison.OrdinalIgnoreCase)) n++;
            return n;
        }

        // ------------------------------------------------------------------ fautes SÛRES, vues par le code

        /// <summary>
        /// Les fautes que le code voit à coup sûr dans un texte d'élève : une phrase qui commence par une minuscule, pas de
        /// point final, « il / elle / on et » suivi d'autre chose qu'un pronom. Les mots fautifs seulement, jamais la forme
        /// juste (une forme juste donnée dans un fait part au tableau — leçon #95).
        /// </summary>
        public static List<string> FautesSures(string? texte)
        {
            var fautes = new List<string>();
            if (string.IsNullOrWhiteSpace(texte)) return fautes;
            var dit = FaitEntreCrochets().Replace(texte, " ").Trim();
            var deuxPoints = dit.IndexOf(':');
            if (deuxPoints >= 0 && MotsDe(dit[(deuxPoints + 1)..]).Count >= MotsMinCitation) dit = dit[(deuxPoints + 1)..].Trim();
            if (MotsDe(dit).Count < MotsMinCitation) return fautes;

            foreach (var phrase in Phrases().Split(dit))
            {
                var p = phrase.TrimStart(' ', '\t', '\n', '\r', '-', '«', '"', '\'');
                var premier = Mot().Match(p);
                if (premier.Success && premier.Index == 0 && char.IsLower(premier.Value[0]))
                    fautes.Add($"« {premier.Value} » : majuscule en début de phrase");
            }

            if (!".!?…".Contains(dit.TrimEnd('"', '»', ' ', ')')[^1])) fautes.Add("le point à la fin du texte manque");
            foreach (Match m in IlEt().Matches(dit)) fautes.Add($"« {m.Groups["p"].Value} et » : le mot « et » ne va pas");
            return fautes;
        }

        public static string FaitFautesSures(IReadOnlyList<string> fautes)
            => $"[LE CODE VOIT ENCORE AU MOINS {fautes.Count} FAUTE{(fautes.Count > 1 ? "S" : "")} SÛRE{(fautes.Count > 1 ? "S" : "")} "
               + $"DANS SON TEXTE : {string.Join(" ; ", fautes)} — et peut-être d'autres (orthographe, accents, terminaisons) que "
               + "le code ne sait pas voir : vérifie chaque mot. Donc à ce tour : ni « bien corrigé », ni « tout est juste », ni "
               + "« plus de faute », ni « bien écrit ». Montre-lui UNE faute, sans écrire la forme juste, et au tableau seulement "
               + "son texte tel qu'il l'a écrit.]";

        [GeneratedRegex(@"\p{L}+|\d+")]
        private static partial Regex Mot();

        [GeneratedRegex(@"\[(?!/?ARDOISE\])[^\]]*\]", RegexOptions.IgnoreCase)]
        private static partial Regex FaitEntreCrochets();

        [GeneratedRegex(@"(?<=[.!?…])\s+|\n+")]
        private static partial Regex Phrases();

        [GeneratedRegex(@"\[ARDOISE\](?<c>[\s\S]*?)\[/ARDOISE\]", RegexOptions.IgnoreCase)]
        private static partial Regex Tableaux();

        [GeneratedRegex(@"«\s*(?<c>[^«»]*?)\s*»")]
        private static partial Regex Citations();

        [GeneratedRegex(@"\b(?<p>il|elle|on)\s+et\s+(?!(?:il|elle|on|ils|elles|lui|moi|toi|nous|vous|eux)\b)\p{L}", RegexOptions.IgnoreCase)]
        private static partial Regex IlEt();

        // « Elle est bien corrigée », « tout est juste », « c'est tout juste maintenant », « plus de faute », « aucune
        // faute », « sans faute », « bien écrit », « c'est parfait », « tout est bon ».
        [GeneratedRegex(@"\b(?:bien|tout|parfaitement)\s+corrig\w*|\btout\s+(?:est\s+)?juste\b|\bplus\s+(?:aucune\s+|de\s+|une\s+seule\s+)faute"
            + @"|\baucune\s+faute|\bsans\s+(?:aucune\s+)?faute|\b(?:bien|parfaitement)\s+[ée]crit\w*|\bc['’]est\s+parfait|\btout\s+est\s+bon\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex VerdictJuste();
    }
}
