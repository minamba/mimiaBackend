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
        private readonly List<string> _modeles;
        private readonly bool _gardeVerdict;
        private readonly StringBuilder _retenu = new();
        // Fin de ce qui est déjà sorti : la phrase qui annonce un tableau (« Voici ton texte corrigé : ») part avant lui.
        private string _dejaSorti = string.Empty;

        /// <summary>Lignes ou citations remplacées / retirées, phrases de verdict remplacées (pour le journal).</summary>
        public int Remplacements { get; private set; }

        /// <param name="textesRecents">Ses textes du tour et de ses derniers messages : une version fautive est remise mot pour mot.</param>
        /// <param name="textesAnciens">Ses textes plus anciens (séances d'avant) : une version réécrite est retirée.</param>
        /// <param name="gardeVerdict">Le code voit au moins une faute sûre dans le texte du tour (<see cref="FautesSures"/>).</param>
        /// <param name="modelesDuProf">#89 lot 9 v2 (Omar) : les textes dont le PROFESSEUR est la source (modèle à recopier,
        /// exemple), voir <see cref="ModelesDuProf"/>. Une ligne ou une citation qui leur ressemble n'est jamais touchée.</param>
        public TexteFideleAuTableau(IEnumerable<string?> textesRecents, IEnumerable<string?> textesAnciens, bool gardeVerdict,
            IEnumerable<string?>? modelesDuProf = null)
        {
            _recents = Unites(textesRecents);
            _anciens = Unites(textesAnciens).Where(a => !_recents.Contains(a)).ToList();
            _modeles = Unites(modelesDuProf ?? []);
            _gardeVerdict = gardeVerdict;
        }

        /// <summary>Le texte entier, corrigé comme le flux (texte enregistré).</summary>
        public string Corriger(string? texte)
        {
            if (string.IsNullOrEmpty(texte)) return texte ?? string.Empty;
            var f = new TexteFideleAuTableau(_recents, _anciens, _gardeVerdict, _modeles);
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
            if (s.Length == 0) return s;
            var sortie = Transformer(s);
            _dejaSorti = (_dejaSorti + sortie)[Math.Max(0, _dejaSorti.Length + sortie.Length - 200)..];
            return sortie;
        }

        /// <summary>
        /// #89 lot 9 v2 (Omar) : la phrase juste avant (« Voici ton texte corrigé : », « la bonne version : ») annonce une
        /// correction. Son texte FAUTIF ne doit jamais apparaître sous cette annonce : la ligne est retirée, pas remplacée.
        /// </summary>
        private bool AnnonceUneCorrection(string avant)
        {
            var contexte = _dejaSorti + avant;
            var fin = contexte.LastIndexOfAny(['.', '!', '?']);
            var phrase = contexte[(fin + 1)..];
            if (phrase.Length > 120) phrase = phrase[^120..];
            return AnnonceCorrection().IsMatch(phrase);
        }

        private string Transformer(string s)
        {
            s = Tableaux().Replace(s, m =>
            {
                var lignes = m.Groups["c"].Value.Replace("\r\n", "\n").Split('\n');
                var gardees = new List<string>();
                var change = false;
                var annonce = AnnonceUneCorrection(s[..m.Index]);
                foreach (var ligne in lignes)
                {
                    var r = Fidele(ligne, annonce);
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
                var r = Fidele(m.Groups["c"].Value, AnnonceUneCorrection(s[..m.Index]));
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
        private string? Fidele(string ligne, bool annonceUneCorrection)
        {
            var nette = ligne.Trim();
            var mots = MotsDe(nette);
            if (mots.Count < MotsMinCitation) return ligne;
            if (_recents.Concat(_anciens).Any(u => MemeTexte(nette, u))) return ligne;
            // Le PROFESSEUR en est la source (modèle à recopier, exemple) : jamais touché (#89 lot 9 v2).
            if (_modeles.Any(u => MemeTexte(nette, u)) || Ressemble(mots, _modeles) is not null) return ligne;

            var recent = Ressemble(mots, _recents);
            if (recent is not null)
            {
                Remplacements++;
                // Sous « Voici ton texte corrigé : », son texte fautif passerait pour la version juste : retiré.
                if (annonceUneCorrection) return null;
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

        // ------------------------------------------------------------------ #89 lot 9 v2 (Omar) : quand le prof est la source

        /// <summary>
        /// Les textes dont le PROFESSEUR est la source : une ligne de tableau ou une citation « … » de 4 mots ou plus qu'il a
        /// écrite AVANT que l'élève écrive quoi que ce soit qui lui ressemble (modèle à recopier : « Le chat mange des
        /// croquettes. », puis sa copie fautive). À l'inverse, une version propre écrite APRÈS son texte (les séances d'avant
        /// d'Adam) n'est pas un modèle : c'est la correction, que le filtre continue de retirer.
        /// <paramref name="messages"/> : l'historique dans l'ordre (prof ou élève, contenu).
        /// </summary>
        public static List<string> ModelesDuProf(IEnumerable<(bool DuProf, string? Contenu)> messages)
        {
            var modeles = new List<string>();
            var deLEleve = new List<string>();
            string? dernierDeLEleve = null;
            foreach (var (duProf, contenu) in messages)
            {
                if (string.IsNullOrWhiteSpace(contenu)) continue;
                if (!duProf) { deLEleve.AddRange(Unites([contenu])); dernierDeLEleve = contenu; continue; }
                // #89 KO lot 11 : un modèle est ANNONCÉ (« je te l'écris pour que tu la recopies », « voici une phrase à
                // recopier ») ou DEMANDÉ juste avant (« écris-moi une phrase au tableau, je vais la recopier »). Sinon ce
                // n'est jamais un modèle : la fenêtre d'historique est coupée (elle glisse par paliers), donc « écrit avant
                // tout texte de l'élève » ne se vérifie pas — la version propre d'une séance d'avant, dont le texte de
                // l'enfant est sorti de la fenêtre, ou celle écrite au 1er tour avant qu'il écrive, passait pour un modèle
                // et protégeait la pollution pour toute la séance.
                if (!ModeleAnnonce().IsMatch(contenu) && !DemandeUnModele(dernierDeLEleve)) continue;
                var ecrits = Tableaux().Matches(contenu).SelectMany(m => m.Groups["c"].Value.Split('\n'))
                    .Concat(Citations().Matches(contenu).Select(m => m.Groups["c"].Value));
                foreach (var e in ecrits)
                {
                    var n = e.Trim();
                    var mots = MotsDe(n);
                    if (mots.Count < MotsMinCitation || modeles.Contains(n)) continue;
                    if (deLEleve.Any(u => MemeTexte(n, u)) || Ressemble(mots, deLEleve) is not null) continue;
                    modeles.Add(n);
                }
            }

            return modeles;
        }

        /// <summary>
        /// Où commencent ses textes « récents » pour le filtre (<see cref="NouvelleVersionDuTexte.DebutDeLaCorrection"/>), ou
        /// -1 = pas de filtre. #89 lot 9 v2 (Omar) : -1 aussi quand le PROFESSEUR est la source de ce qu'il va écrire (l'élève
        /// demande un modèle à recopier, depuis sa demande), et quand l'élève, après au moins un essai, demande lui-même la
        /// version juste. <paramref name="messagesDeLEleve"/> : du plus ancien au plus récent, le message du tour en DERNIER.
        /// </summary>
        public static int DebutDuFiltre(IReadOnlyList<string?> messagesDeLEleve)
        {
            var debut = NouvelleVersionDuTexte.DebutDeLaCorrection(messagesDeLEleve);
            if (debut < 0) return -1;
            if (messagesDeLEleve.Skip(debut).Any(DemandeUnModele)) return -1;
            if (DemandeLaBonneVersion(messagesDeLEleve[^1]))
            {
                // Sa demande d'aide d'avant (« donne-moi la correction » en est une aussi), puis au moins un essai depuis.
                var avant = messagesDeLEleve.SkipLast(1).ToList();
                var debutAvant = NouvelleVersionDuTexte.DebutDeLaCorrection(avant);
                if (debutAvant >= 0 && avant.Skip(debutAvant + 1).Any(m => !string.IsNullOrWhiteSpace(m))) return -1;
            }

            return debut;
        }

        /// <summary>
        /// Il demande un modèle à recopier (« écris-moi une petite phrase au tableau, je vais la recopier ») : ce que le
        /// professeur écrit alors au tableau est SA phrase, jamais une version de celle de l'élève.
        /// </summary>
        public static bool DemandeUnModele(string? message)
            => !string.IsNullOrWhiteSpace(message) && DemandeModele().IsMatch(message);

        /// <summary>
        /// Après au moins un essai, il demande lui-même la version juste (« montre-moi la bonne version », « je n'y arrive
        /// pas ») : le professeur peut la montrer, le filtre la laisse passer.
        /// </summary>
        public static bool DemandeLaBonneVersion(string? message)
            => !string.IsNullOrWhiteSpace(message) && BonneVersion().IsMatch(message);

        [GeneratedRegex(@"\brecopi\w*|[ée]cris[- ]moi\b[^.!?\n]{0,40}\btableau|\bun\s+mod[èe]le\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex DemandeModele();

        // #89 KO lot 11 : le professeur ANNONCE un modèle à recopier (« pour que tu la recopies », « recopie-la », « voici
        // une phrase à copier », « le modèle »).
        [GeneratedRegex(@"\b(?:re)?copi(?:e|es|er|ez|e-la|e-le)\b|\bmod[èe]le\b", RegexOptions.IgnoreCase)]
        private static partial Regex ModeleAnnonce();

        [GeneratedRegex(@"\b(?:la|ta)\s+(?:bonne|vraie)\s+(?:version|phrase|r[ée]ponse|orthographe)|\bversion\s+(?:juste|corrig[ée]e)"
            + @"|\bje\s+n['’]?\s*y\s+arrive\s+pas|\bj['’]y\s+arrive\s+pas|\b(?:donne[- ]moi|me\s+donnes?|me\s+donner)\s+la\s+(?:r[ée]ponse|correction)"
            + @"|\bmontre[- ]moi\s+(?:la\s+correction|comment\s+(?:on\s+)?l['’]?[ée]cri)|\bcorrige[- ]l[ae][- ]toi",
            RegexOptions.IgnoreCase)]
        private static partial Regex BonneVersion();

        // « Voici ton texte corrigé : », « la bonne version : », « la version juste », « sans faute, ça donne : ».
        [GeneratedRegex(@"\bcorrig[ée]e?s?\b|\bcorrection\b|\b(?:bonne|vraie)\s+(?:version|phrase|orthographe)|\bversion\s+juste|\bsans\s+(?:aucune\s+)?faute|\bça\s+donne\b|\bil\s+faut\s+[ée]crire|\bon\s+[ée]crit\s*:",
            RegexOptions.IgnoreCase)]
        private static partial Regex AnnonceCorrection();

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
