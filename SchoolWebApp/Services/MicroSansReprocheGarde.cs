using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// #111 KO lot 14 (rouvert) : GARANTIE PAR LE CODE, quel que soit le modèle. Sur un message d'espagnol DIT AU MICRO, la
    /// réponse du professeur ne contient JAMAIS de reproche d'accent (ni ñ, ni ¿) : ni dans le texte, ni dans la voix, ni au
    /// tableau. Règle de Min's : la transcription n'écrit pas les accents, un mot juste mal transcrit n'est jamais compté
    /// faux. Retest d'Adam : « Sí. Hablo un poco espanol y frances. » au micro → « ✗ « frances » : il manque un accent
    /// écrit » + « Il reste juste "frances" à corriger avec son accent… Tu me le réécris ? » (« frances » était une faute
    /// TAPÉE d'avant, encore en attente). Les faits du tour le disaient ; le modèle l'a fait quand même (1 fois sur 3).
    /// <para>
    /// Ce qui est retiré : au tableau ([ARDOISE]), toute ligne ✗ d'accent (indice qui parle d'accent / tilde / ñ / ¿, ou mot
    /// cité qui ne diffère de sa forme juste que par l'accent ou le ñ) ; hors tableau, toute phrase qui reproche un accent
    /// (mot d'accent + « manque / oublié / sans / corrige / réécris / falta / sin / lleva… »), et la demande de réécrire qui
    /// la suit immédiatement (« Tu me le réécris ? »). [FICHE] et [RAPPORT] intacts. Une phrase qui contient une balise non
    /// fermée n'est jamais coupée. La faute en attente n'est pas libérée : la garde ne touche qu'à la sortie.
    /// </para>
    /// Activée seulement pour un cours d'espagnol, hors accueil, quand le message envoyé porte un repère du micro
    /// (<see cref="LangueEtrangereAuTour.MessageVenuDuMicro"/>).
    /// </summary>
    public sealed partial class MicroSansReprocheGarde
    {
        private readonly StringBuilder _attente = new();
        private bool _reprocheRetire;
        private bool _texteGarde;

        /// <summary>Phrases ou lignes de tableau retirées par le code dans ce flux.</summary>
        public int Retraits { get; private set; }

        /// <summary>La garde du tour, ou null : pas d'espagnol, accueil, ou message tapé.</summary>
        public static MicroSansReprocheGarde? Depuis(string? agentSlug, string? messageEnvoye, bool accueil) =>
            !accueil && Prompts.PromptsPedagogiques.LangueDe(agentSlug) == "es" && LangueEtrangereAuTour.MessageVenuDuMicro(messageEnvoye)
                ? new MicroSansReprocheGarde() : null;

        public string Passer(string? fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return string.Empty;
            _attente.Append(fragment);
            var texte = _attente.ToString();
            var sur = FormeJusteGarde.PointSur(texte);
            if (sur <= 0) return string.Empty;
            _attente.Remove(0, sur);
            return Rendre(texte[..sur]);
        }

        public string Terminer()
        {
            var reste = _attente.ToString();
            _attente.Clear();
            var sortie = reste.Length == 0 ? string.Empty : Rendre(reste);
            // Jamais de message muet : si tout le texte hors blocs était un reproche, une phrase neutre le remplace.
            if (Retraits > 0 && !_texteGarde) sortie += "\nTe he entendido.";
            return sortie;
        }

        private static readonly string[] Blocs = ["ARDOISE", "FICHE", "RAPPORT"];

        private string Rendre(string morceau)
        {
            var sortie = new StringBuilder();
            var i = 0;
            while (i < morceau.Length)
            {
                var (o, nom) = ProchainBloc(morceau, i);
                if (o < 0) { sortie.Append(RendreTexte(morceau[i..])); break; }
                sortie.Append(RendreTexte(morceau[i..o]));
                var c = morceau.IndexOf($"[/{nom}]", o, StringComparison.OrdinalIgnoreCase);
                var fin = c < 0 ? morceau.Length : c + nom!.Length + 3;
                var bloc = morceau[o..fin];
                sortie.Append(nom == "ARDOISE" ? Tableau(bloc) : bloc);
                i = fin;
            }
            return sortie.ToString();
        }

        private static (int Indice, string? Nom) ProchainBloc(string texte, int depuis)
        {
            var meilleur = (-1, (string?)null);
            foreach (var nom in Blocs)
            {
                var o = texte.IndexOf($"[{nom}]", depuis, StringComparison.OrdinalIgnoreCase);
                if (o >= 0 && (meilleur.Item1 < 0 || o < meilleur.Item1)) meilleur = (o, nom);
            }
            return meilleur;
        }

        /// <summary>Le tableau sans ses lignes ✗ d'accent.</summary>
        private string Tableau(string bloc)
        {
            var lignes = bloc.Split('\n');
            var gardees = new List<string>();
            foreach (var ligne in lignes)
            {
                if (LigneCroixDAccent(ligne)) { Retraits++; continue; }
                gardees.Add(ligne);
            }
            return string.Join('\n', gardees);
        }

        /// <summary>Une ligne de tableau ✗ (ou ✘, ❌) qui porte sur un accent, un ñ ou un ¿.</summary>
        internal static bool LigneCroixDAccent(string ligne)
        {
            if (ligne.IndexOfAny(['✗', '✘', '❌']) < 0) return false;
            if (MotDAccent().IsMatch(ligne)) return true;
            // « ✗ « frances » » sans indice : le mot cité ne diffère de sa forme juste que par l'accent ou le ñ.
            foreach (Match m in Regex.Matches(ligne, @"[«""“]\s*(?<m>\p{L}+)\s*[»""”]"))
                if (LangueEtrangereAuTour.FautesEspagnol(m.Groups["m"].Value)
                    .Any(f => SansAccents(f.Juste.Trim('¿', '?', ' ')) == SansAccents(f.Tape))) return true;
            return false;
        }

        private string RendreTexte(string texte)
        {
            if (texte.Length == 0) return texte;
            var sortie = new StringBuilder();
            var debut = 0;
            // Une balise de voix fermée (« …frances.[/VOIX] ¿Y tu…? ») termine aussi la phrase : la question qui suit reste.
            var finsDeBalise = Regex.Matches(texte, @"\[/[A-Z_]{2,}\]").Select(m => m.Index + m.Length);
            foreach (var fin in FormeJusteGarde.Fins(texte).Concat(finsDeBalise).Append(texte.Length).Distinct().Order())
            {
                if (fin <= debut) continue;
                sortie.Append(RendrePhrase(texte[debut..fin]));
                debut = fin;
            }
            return sortie.ToString();
        }

        private string RendrePhrase(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return phrase;
            var coupable = BalisesFermees(phrase);
            if (coupable && ReprocheDAccent(phrase))
            {
                Retraits++;
                _reprocheRetire = true;
                return FinDeLigne(phrase);
            }
            // « Tu me le réécris ? » juste après le reproche retiré : il n'a plus d'objet.
            if (coupable && _reprocheRetire && DemandeDeReecrire().IsMatch(phrase) && Regex.Matches(phrase, @"\p{L}+").Count <= 12)
            {
                Retraits++;
                return FinDeLigne(phrase);
            }
            _reprocheRetire = false;
            if (Regex.IsMatch(phrase, @"\p{L}")) _texteGarde = true;
            return phrase;
        }

        /// <summary>Les retours à la ligne de la phrase retirée restent (mise en page).</summary>
        private static string FinDeLigne(string phrase) => phrase.EndsWith('\n') ? "\n" : string.Empty;

        /// <summary>Un reproche d'accent : un mot d'accent ET un mot de faute ou de correction dans la même phrase.</summary>
        internal static bool ReprocheDAccent(string phrase)
        {
            if (!MotDeFaute().IsMatch(phrase)) return false;
            // Corpus (pire cas) : « maintenant tout est correct : l'accent sur "está" » est une VALIDATION : gardée tant
            // qu'aucune marque de faute franche ne l'accompagne.
            if (Valide().IsMatch(phrase) && !FauteFranche().IsMatch(phrase)) return false;
            if (MotDAccent().IsMatch(phrase)) return true;
            // « Il reste juste "frances" à corriger » : un mot cité dont la seule faute est l'accent ou le ñ.
            foreach (Match m in Regex.Matches(phrase, @"[«""“]\s*(?<m>\p{L}+)\s*[»""”]"))
            {
                var mot = m.Groups["m"].Value;
                if (LangueEtrangereAuTour.FautesEspagnol(mot)
                    .Any(f => SansAccents(f.Juste.Trim('¿', '?', ' ')) == SansAccents(f.Tape))) return true;
                // Corpus : « Regarde "español" sur le tableau : il lui manque quelque chose » (forme accentuée montrée).
                if (mot.IndexOfAny(['á', 'é', 'í', 'ó', 'ú', 'ñ', 'Á', 'É', 'Í', 'Ó', 'Ú', 'Ñ']) >= 0 && FauteFranche().IsMatch(phrase)) return true;
            }
            return false;
        }

        [GeneratedRegex(@"(?<!\p{L})(?:bien|bravo|parfait\p{L}*|correct\p{L}*|c['’]est\s+juste|tout\s+juste|exact\p{L}*|perfect\p{L}*|genial|excelente|bonne\s+nouvelle)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex Valide();

        [GeneratedRegex(@"(?<!\p{L})(?:manqu\p{L}*|oubli\p{L}*|falta\p{L}*|olvid\p{L}*|il\s+faut|necesita|lleva|r[ée]?[ée]cri\p{L}*|retape\p{L}*|tape\p{L}*|souci|probl[eè]me|erreur|faute|regarde|mira|attention|presque|mais|pero|reste|[àa]\s+corriger)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex FauteFranche();

        /// <summary>Phrase sans balise ouverte non fermée (sinon on n'y coupe rien).</summary>
        private static bool BalisesFermees(string phrase)
        {
            var ouvertes = Regex.Matches(phrase, @"\[(?<t>[A-Z_]{2,})\]").Select(m => m.Groups["t"].Value).ToList();
            var fermees = Regex.Matches(phrase, @"\[/(?<t>[A-Z_]{2,})\]").Select(m => m.Groups["t"].Value).ToList();
            return ouvertes.Count == fermees.Count && ouvertes.OrderBy(x => x).SequenceEqual(fermees.OrderBy(x => x))
                && !Regex.IsMatch(phrase, @"\[[^\]]*$");
        }

        private static string SansAccents(string s)
        {
            var d = s.Normalize(NormalizationForm.FormD);
            return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
                .ToLowerInvariant();
        }

        [GeneratedRegex(@"(?<!\p{L})(?:accents?|acentos?|tildes?|[ée]ñe|virgulilla)(?!\p{L})|ñ\b|\s[ñ¿](?:\s|[.,;:!?»""”)]|$)|(?:le|el|un|del)\s+[ñ¿]", RegexOptions.IgnoreCase)]
        private static partial Regex MotDAccent();

        [GeneratedRegex(@"(?<!\p{L})(?:manqu\p{L}*|oubli\p{L}*|sans|corrig\p{L}*|r[ée]?[ée]cri\p{L}*|[ée]cri\p{L}*|retape\p{L}*|tape[sz]?|tape-\p{L}+|mets|mettre|ajoute\p{L}*|faute|erreur|reste|souci|probl[eè]me|regarde|mira|f[ií]jate|attention|falta\p{L}*|olvid\p{L}*|sin|lleva|necesita|corrige\p{L}*|escrib\p{L}*|escríbe\p{L}*|ponle|pon|ponerle|n'oublie)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex MotDeFaute();

        [GeneratedRegex(@"(?<!\p{L})(?:r[ée]?[ée]cri\p{L}*|retape\p{L}*|tape\p{L}*|recopie\p{L}*|[ée]cri[st]\p{L}*|reescrib\p{L}*|escr[ií]be\p{L}*|corrige\p{L}*|corr[ií]ge\p{L}*)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex DemandeDeReecrire();
    }
}
