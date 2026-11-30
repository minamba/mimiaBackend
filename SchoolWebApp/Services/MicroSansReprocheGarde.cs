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
    /// la suit immédiatement (« Tu me le réécris ? »). [FICHE] et [RAPPORT] intacts. v2 : les phrases DANS un bloc de voix
    /// ([ES]…[/ES]) sont jugées une à une, balises gardées, bloc vidé retiré. La faute en attente n'est pas libérée : la garde ne touche qu'à la sortie.
    /// </para>
    /// Activée seulement pour un cours d'espagnol, hors accueil, quand le message envoyé porte un repère du micro
    /// (<see cref="LangueEtrangereAuTour.MessageVenuDuMicro"/>).
    /// </summary>
    public sealed partial class MicroSansReprocheGarde
    {
        private readonly StringBuilder _attente = new();
        private readonly HashSet<string> _ditsParLEleve;
        // v2 : mots (sans accents) dont un reproche ou une ✗ a été retiré : la phrase qui y renvoie juste après part aussi.
        private readonly HashSet<string> _motsRetires = [];
        private bool _reprocheRetire;
        private bool _reprocheDeTexteRetire;
        private bool _texteGarde;

        private MicroSansReprocheGarde(string? messageEleve)
        {
            // v2 (🟠 d'Omar n°4) : seul le texte DIT compte, pas les repères ajoutés par le code (« \n\n[DIT AU MICRO…] »).
            var dit = messageEleve ?? string.Empty;
            var repere = dit.IndexOf("\n\n[", StringComparison.Ordinal);
            if (repere >= 0) dit = dit[..repere];
            _ditsParLEleve = Regex.Matches(dit, @"\p{L}+").Select(m => SansAccents(m.Value)).ToHashSet();
        }

        /// <summary>Phrases ou lignes de tableau retirées par le code dans ce flux.</summary>
        public int Retraits { get; private set; }

        /// <summary>La garde du tour, ou null : pas d'espagnol, accueil, ou message tapé.</summary>
        public static MicroSansReprocheGarde? Depuis(string? agentSlug, string? messageEnvoye, bool accueil) =>
            !accueil && Prompts.PromptsPedagogiques.LangueDe(agentSlug) == "es" && LangueEtrangereAuTour.MessageVenuDuMicro(messageEnvoye)
                && !QuestionDEcrit(messageEnvoye)
                ? new MicroSansReprocheGarde(messageEnvoye) : null;

        /// <summary>
        /// v2 (🟠 d'Omar n°4) : l'élève DEMANDE au micro comment s'écrit / se tape un mot (« comment je tape le ñ ? ») : la
        /// réponse est une explication demandée, pas un reproche. La garde ne s'allume pas.
        /// </summary>
        internal static bool QuestionDEcrit(string? messageEnvoye)
        {
            var dit = messageEnvoye ?? string.Empty;
            var repere = dit.IndexOf("\n\n[", StringComparison.Ordinal);
            if (repere >= 0) dit = dit[..repere];
            return QuestionOuComment().IsMatch(dit) && SujetDEcrit().IsMatch(dit);
        }

        [GeneratedRegex(@"\?|(?<!\p{L})(?:comment|c[oó]mo\s+se\s+escribe)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex QuestionOuComment();

        [GeneratedRegex(@"(?<!\p{L})(?:tap\p{L}*|[ée]cri\p{L}*|escrib\p{L}*|clavier|teclado|orthograph\p{L}*|ortograf\p{L}*|accents?|acentos?|tildes?|e[ñn]e)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex SujetDEcrit();

        public string Passer(string? fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return string.Empty;
            _attente.Append(fragment);
            var texte = _attente.ToString();
            // v2 (🔴 d'Omar) : un bloc de voix ([ES]…[/ES]) se juge entier, phrase par phrase : on le retient jusqu'à sa fermeture.
            var sur = HorsDesBlocs(texte, FormeJusteGarde.PointSur(texte));
            if (sur <= 0) return string.Empty;
            _attente.Remove(0, sur);
            return Rendre(texte[..sur]);
        }

        /// <summary>Le point sûr ramené au début du bloc de voix qu'il couperait (bloc ouvert, ou fermé plus loin).</summary>
        private static int HorsDesBlocs(string texte, int sur)
        {
            var ouverts = new List<(string Nom, int Indice)>();
            foreach (Match m in BlocDeVoix().Matches(texte))
            {
                var nom = m.Groups["t"].Value.ToUpperInvariant();
                if (m.Groups["f"].Success)
                {
                    var k = ouverts.FindLastIndex(o => o.Nom == nom);
                    if (k < 0) continue;
                    var debut = ouverts[k].Indice;
                    ouverts.RemoveAt(k);
                    if (debut < sur && sur < m.Index + m.Length) sur = debut;
                }
                else ouverts.Add((nom, m.Index));
            }
            foreach (var o in ouverts) if (o.Indice < sur) sur = o.Indice;
            return sur;
        }

        [GeneratedRegex(@"\[(?<f>/)?(?<t>[A-Za-z_]{2,})\]")]
        private static partial Regex BaliseDeVoix();

        // Les blocs de voix retenus jusqu'à leur fermeture : langue sur 2 lettres ([ES], [EN]…) ou [VOIX]. Pas les balises
        // seules ([TABLEAU_EFFACE], [FIN_SEANCE]) qui ne se ferment jamais.
        [GeneratedRegex(@"\[(?<f>/)?(?<t>[A-Za-z]{2}|VOIX|voix)\]")]
        private static partial Regex BlocDeVoix();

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
                if (LigneCroixDAccent(ligne))
                {
                    Retraits++;
                    foreach (var mot in MotsCites(ligne)) _motsRetires.Add(SansAccents(mot));
                    continue;
                }
                gardees.Add(ligne);
            }
            // Plus aucune ✗ au tableau : la demande de réécrire qui le suit n'a plus d'objet (corpus n°70).
            if (gardees.Count < lignes.Length && !gardees.Any(l => l.IndexOfAny(['✗', '✘', '❌']) >= 0)) _reprocheRetire = true;
            return string.Join('\n', gardees);
        }

        /// <summary>Une ligne de tableau ✗ (ou ✘, ❌) qui porte sur un accent, un ñ ou un ¿.</summary>
        internal static bool LigneCroixDAccent(string ligne)
        {
            if (ligne.IndexOfAny(['✗', '✘', '❌']) < 0) return false;
            if (Prononciation().IsMatch(ligne)) return false;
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
            var avant = Retraits;
            var sortie = new StringBuilder();
            var debut = 0;
            // Une balise de voix fermée (« …frances.[/VOIX] ¿Y tu…? ») termine aussi la phrase : la question qui suit reste.
            // v2 : une balise de voix OUVRANTE aussi (« Casi, Adam. [ES]Te falta… »), pour juger les phrases DANS le bloc.
            var bornes = BaliseDeVoix().Matches(texte).Select(m => m.Groups["f"].Success ? m.Index + m.Length : m.Index);
            foreach (var fin in FormeJusteGarde.Fins(texte).Concat(bornes).Append(texte.Length).Distinct().Order())
            {
                if (fin <= debut) continue;
                sortie.Append(RendrePhrase(texte[debut..fin]));
                debut = fin;
            }
            var rendu = sortie.ToString();
            // Bloc de voix vidé par les retraits (« [ES] [/ES] ») : retiré entier, ni voix muette ni balises orphelines.
            return Retraits > avant ? BlocVide().Replace(rendu, string.Empty) : rendu;
        }

        [GeneratedRegex(@"\[(?<t>[A-Za-z_]{2,})\]\s*\[/\k<t>\]")]
        private static partial Regex BlocVide();

        private string RendrePhrase(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return phrase;
            // v2 (🔴 d'Omar) : les balises de la phrase restent, seul son texte est jugé (et retiré s'il le faut).
            var nu = BaliseDeVoix().Replace(phrase, " ");
            if (string.IsNullOrWhiteSpace(nu)) return phrase;
            if (ReprocheDAccent(nu, _ditsParLEleve))
            {
                Retraits++;
                _reprocheRetire = true;
                _reprocheDeTexteRetire = true;
                foreach (var mot in MotsCites(nu)) _motsRetires.Add(SansAccents(mot));
                return Retire(phrase);
            }
            // « Tu me le réécris ? », « ¿Qué le falta? », « Es la misma palabra que antes, "está" » juste après le reproche
            // retiré (texte ou ✗ du tableau) : ils n'ont plus d'objet.
            if ((_reprocheRetire || _motsRetires.Count > 0) && Suite(nu))
            {
                Retraits++;
                _reprocheRetire = true;
                return Retire(phrase);
            }
            _reprocheRetire = false;
            if (Regex.IsMatch(nu, @"\p{L}")) _texteGarde = true;
            return phrase;
        }

        private bool Suite(string nu)
        {
            if (Regex.Matches(nu, @"\p{L}+").Count > 20) return false;
            if (NouvelleConsigne().IsMatch(nu) && !MotsCites(nu).Any(m => _motsRetires.Contains(SansAccents(m)))) return false;
            if (_reprocheRetire && Regex.Matches(nu, @"\p{L}+").Count <= 12
                && (DemandeDeReecrire().IsMatch(nu) || QuestionDuManque().IsMatch(nu))) return true;
            // v3 : « [ES]Es la misma palabra que antes.[/ES] », « Je te les remets au tableau. » juste après le reproche retiré.
            if (_reprocheRetire && !Valide().IsMatch(nu) && (MemeMot().IsMatch(nu) || RemisAuTableau().IsMatch(nu))) return true;
            // v3 (corpus balisé n°39) : « Tu peux me réécrire tout ça corrigé ? » plus loin dans un message dont un reproche
            // d'accent a été retiré du texte.
            if (_reprocheDeTexteRetire && Regex.Matches(nu, @"\p{L}+").Count <= 12 && DemandeDeReecrire().IsMatch(nu) && ToutCa().IsMatch(nu)) return true;
            // Une phrase qui renvoie à un mot dont le reproche a été retiré (« la misma palabra que antes, "está" »).
            return !Valide().IsMatch(nu) && MotsCites(nu).Any(m => _motsRetires.Contains(SansAccents(m)))
                && (DemandeDeReecrire().IsMatch(nu) || QuestionDuManque().IsMatch(nu) || MemeMot().IsMatch(nu)
                    // « "Está" con acento es el verbo » : l'explication de la graphie du mot dont le reproche est parti.
                    || (MotDAccent().IsMatch(nu) && !Prononciation().IsMatch(nu)));
        }

        /// <summary>La phrase retirée : ses balises et ses retours à la ligne restent (mise en page, blocs fermés).</summary>
        private static string Retire(string phrase) =>
            string.Concat(BaliseDeVoix().Matches(phrase).Select(m => m.Value)) + (phrase.EndsWith('\n') ? "\n" : string.Empty);

        private static IEnumerable<string> MotsCites(string phrase) =>
            Regex.Matches(phrase, @"[«""“]\s*(?<m>\p{L}+)\s*[»""”]").Select(m => m.Groups["m"].Value);

        /// <summary>
        /// Un reproche d'accent sur ce que l'élève vient de DIRE. v2 (🟠 d'Omar n°2-4) : il faut que la phrase parle de la
        /// GRAPHIE (accent écrit, tilde, ñ, ¿, « letra especial ») avec une marque de faute, ou qu'elle cite un mot dont la seule
        /// faute est l'accent. Jamais : la prononciation (accent tonique, « ton accent », r roulé…), un mot manquant, une
        /// conjugaison, ni une nouvelle consigne d'écrit sur un mot que l'élève n'a pas dit.
        /// </summary>
        internal static bool ReprocheDAccent(string phrase, IReadOnlySet<string>? dits = null)
        {
            dits ??= new HashSet<string>();
            // v3 (🟠 d'Omar) : reproche IMPLICITE (« Mais "espanol" a encore le même souci », « Encore "esta", Adam ! »).
            if (RepriseDUnMotDit(phrase, dits)) return true;
            if (!MotDeFaute().IsMatch(phrase)) return false;
            if (Prononciation().IsMatch(phrase)) return false;
            // Corpus (pire cas) : « maintenant tout est correct : l'accent sur "está" » est une VALIDATION : gardée tant
            // qu'aucune marque de faute franche ne l'accompagne.
            if (Valide().IsMatch(phrase) && !FauteFranche().IsMatch(phrase)) return false;
            var cites = MotsCites(phrase).ToList();
            var citeDit = cites.Any(m => dits.Contains(SansAccents(m)));
            // « Maintenant, écris au clavier « mañana », sans oublier le tilde » : une NOUVELLE consigne d'écrit.
            if (NouvelleConsigne().IsMatch(phrase) && !citeDit) return false;
            // « Il manque le verbe « está » », « il manque le mot « años » » : un mot manquant, pas une graphie.
            if (MotManquant().IsMatch(phrase)) return false;
            // « Pour taper le ñ sans clavier espagnol : appui long sur la touche n » : une aide pour écrire, pas un reproche.
            if (AidePourEcrire().IsMatch(phrase)) return false;
            if (MotDAccent().IsMatch(phrase)) return true;
            // Corpus n°49/63 : « Pero falta algo en "esta" », « Regarde "español" : il lui manque quelque chose » : le manque
            // vague (pas un mot manquant) d'UN mot cité, c'est sa graphie.
            if (cites.Count > 0 && ManqueVague().IsMatch(phrase) && !Position().IsMatch(phrase)) return true;
            foreach (var mot in cites)
            {
                // « Il reste juste "frances" à corriger » : un mot cité dont la seule faute est l'accent ou le ñ.
                if (FauteForte().IsMatch(phrase) && LangueEtrangereAuTour.FautesEspagnol(mot)
                    .Any(f => SansAccents(f.Juste.Trim('¿', '?', ' ')) == SansAccents(f.Tape))) return true;
                // Corpus : « Regarde "español" sur le tableau : il lui manque quelque chose » : forme accentuée montrée d'un
                // mot que l'élève vient de DIRE (sans l'accent, transcription), avec une marque de faute forte.
                if (mot.IndexOfAny(['á', 'é', 'í', 'ó', 'ú', 'ñ', 'Á', 'É', 'Í', 'Ó', 'Ú', 'Ñ']) >= 0
                    && dits.Contains(SansAccents(mot)) && FauteForte().IsMatch(phrase)) return true;
            }
            return false;
        }

        /// <summary>
        /// v3 (🟠 d'Omar, reproches implicites) : la phrase cite, SANS son accent, un mot que l'élève vient de DIRE, et TOUS
        /// ses mots cités n'ont pour seule faute que l'accent ou le ñ (« espanol », « esta » ; pas « yamo », vraie faute), avec
        /// une marque de reprise (« encore », « même souci », « misma palabra », « j'ai vu », « attention à l'écrit »,
        /// « réécri… »). Jamais : une validation, la prononciation, une demande de redire à l'oral.
        /// </summary>
        internal static bool RepriseDUnMotDit(string phrase, IReadOnlySet<string> dits)
        {
            if (dits.Count == 0 || !Reprise().IsMatch(phrase)) return false;
            if (Prononciation().IsMatch(phrase) || DemandeOrale().IsMatch(phrase)) return false;
            if (Valide().IsMatch(phrase) && !FauteFranche().IsMatch(phrase)) return false;
            var cites = MotsCites(phrase).ToList();
            return cites.Count > 0 && cites.Any(m => dits.Contains(SansAccents(m))) && cites.All(AccentSeulEnFaute);
        }

        /// <summary>Le mot tel qu'il est cité est faux, et seulement par l'accent ou le ñ (« espanol », « frances », « esta »).</summary>
        private static bool AccentSeulEnFaute(string mot) =>
            SansAccents(mot) == mot.ToLowerInvariant() && mot.ToLowerInvariant() is "esta" or "estas"
            || LangueEtrangereAuTour.FautesEspagnol(mot).Any(f => SansAccents(f.Juste.Trim('¿', '?', ' ')) == SansAccents(f.Tape));

        [GeneratedRegex(@"(?<!\p{L})(?:encore|m[eê]me\s+(?:souci|probl[eè]me|mot|faute|erreur)|mism[oa]\s+(?:palabra|problema|error)|j['’]ai\s+vu|he\s+visto|attention\s+[àa]\s+l['’][ée]crit|r[ée]?[ée]cri\p{L}*|reescrib\p{L}*|comme\s+tout\s+[àa]\s+l['’]heure|como\s+antes)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex Reprise();

        // « Redis-moi encore "está" », « Dilo otra vez » : une demande à l'ORAL, pas un reproche d'écrit.
        [GeneratedRegex(@"(?<!\p{L})(?:r[ée]p[eè]te\p{L}*|redi[st]\p{L}*|dis-(?:le|la|moi)|repite\p{L}*|dilo|dime|prononce\p{L}*|[ée]coute\p{L}*|escucha\p{L}*)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex DemandeOrale();

        // « Tu peux me réécrire tout ça corrigé ? » : la demande globale qui suit un reproche retiré (corpus balisé n°39).
        [GeneratedRegex(@"(?<!\p{L})(?:tout\s+[çc]a|tout\s+cela|todo\s+(?:eso|esto)|tous|toutes|todos|todas)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex ToutCa();

        // « Je te les remets au tableau. » juste après le reproche retiré.
        [GeneratedRegex(@"(?<!\p{L})(?:je\s+te\s+(?:le|la|les)\s+(?:re)?mets|te\s+(?:lo|la|los|las)\s+(?:pongo|escribo))(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex RemisAuTableau();

        [GeneratedRegex(@"(?<!\p{L})(?:prononc\p{L}*|pronunci\p{L}*|accents?\s+toniques?|acentos?\s+t[oó]nicos?|(?:ton|votre|tu)\s+(?:accent|acento)|(?:un|ton)\s+(?:tr[eè]s\s+)?(?:bel|bon|beau|joli|super|excellent)\s+accent|(?:bel|bon|beau|joli|buen)\s+(?:accent|acento)|(?:accent|acento)\s+(?:est|es)\s+(?:tr[eè]s\s+|muy\s+)?(?:bon|bien|presque|parfait|buen\p{L}*)|accent\s+(?:espagnol|anglais|fran[cç]ais)|acento\s+(?:espa[nñ]ol|ingl[eé]s|franc[eé]s)|roul\p{L}*|vibr\p{L}*|la\s+force|syllabe\p{L}*|s[ií]laba\p{L}*|[àa]\s+l['’]oreille)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex Prononciation();

        // Une consigne d'écrire un mot NEUF (impératif sans « ré- » ni « otra vez »).
        [GeneratedRegex(@"(?<!\p{L})(?:[ée]cris|[ée]crivez|escribe|escriba|escribid|tapez|tape(?=\s+(?:au|le|la|sur)\b))(?!\p{L})(?!.*\b(?:otra\s+vez|de\s+nouveau|encore)\b)", RegexOptions.IgnoreCase)]
        private static partial Regex NouvelleConsigne();

        [GeneratedRegex(@"(?:manqu\p{L}*|falta\p{L}*|oubli\p{L}*|olvid\p{L}*)\s+(?:\p{L}+\s+){0,2}(?:le|la|el|un|une|du)\s+(?:mot|verbe|verbo|palabra|article|art[ií]culo|pronom|pronombre|sujet|sujeto)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex MotManquant();

        [GeneratedRegex(@"(?<!\p{L})(?:manqu\p{L}*|oubli\p{L}*|falta\p{L}*|olvid\p{L}*|necesita|lleva|corrig\p{L}*|corregir|r[ée]?[ée]cri\p{L}*|reescrib\p{L}*|[àa]\s+corriger|que\s+corregir)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex FauteForte();

        [GeneratedRegex(@"(?<!\p{L})(?:qu[ée]\s+le\s+falta|qu['’]est-ce\s+qui\s+(?:lui\s+)?manque|tu\s+vois\s+ce\s+qui\s+manque|ce\s+qui\s+manque|lo\s+ves)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex QuestionDuManque();

        [GeneratedRegex(@"(?<!\p{L})(?:misma\s+palabra|m[eê]me\s+mot|como\s+antes|comme\s+tout\s+[àa]\s+l['’]heure|comme\s+avant)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex MemeMot();

        [GeneratedRegex(@"(?<!\p{L})(?:bien|bravo|parfait\p{L}*|correct\p{L}*|c['’]est\s+juste|tout\s+juste|exact\p{L}*|perfect\p{L}*|genial|excelente|bonne\s+nouvelle|tout\s+bons?|tout\s+bonnes?)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex Valide();

        [GeneratedRegex(@"(?<!\p{L})(?:manqu\p{L}*|oubli\p{L}*|falta\p{L}*|olvid\p{L}*|il\s+faut|necesita|lleva|r[ée]?[ée]cri\p{L}*|retape\p{L}*|tape\p{L}*|souci|probl[eè]me|erreur|faute|reste\s+[àa]|[àa]\s+corriger)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex FauteFranche();

        private static string SansAccents(string s)
        {
            var d = s.Normalize(NormalizationForm.FormD);
            return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
                .ToLowerInvariant();
        }

        [GeneratedRegex(@"(?<!\p{L})(?:accents?|acentos?|tildes?|[ée]ñe|virgulilla|letra\s+especial|signe\s+sur\s+une\s+lettre)(?!\p{L})|ñ\b|\s[ñ¿](?:\s|[.,;:!?»""”)]|$)|(?:le|el|un|del)\s+[ñ¿]", RegexOptions.IgnoreCase)]
        private static partial Regex MotDAccent();

        [GeneratedRegex(@"(?<!\p{L})(?:manqu\p{L}*|oubli\p{L}*|sans|corrig\p{L}*|r[ée]?[ée]cri\p{L}*|[ée]crir(?:ais|ait|iez)|escribir[ií]as|retape\p{L}*|tape[sz]?|tape-\p{L}+|mets|mettre|ajoute\p{L}*|faute|erreur|reste|souci|probl[eè]me|regarde|mira|f[ií]jate|attention|falta\p{L}*|olvid\p{L}*|sin|lleva|necesita|corrige\p{L}*|corregir\p{L}*|ponle|pon|ponerle|n'oublie)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex MotDeFaute();

        [GeneratedRegex(@"(?<!\p{L})(?:r[ée]?[ée]cri\p{L}*|retape\p{L}*|tape\p{L}*|recopie\p{L}*|[ée]cri[st]\p{L}*|reescrib\p{L}*|escr[ií]be\p{L}*|corrige\p{L}*|corr[ií]ge\p{L}*|corregir\p{L}*|corr[ií]gel\p{L}*)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex DemandeDeReecrire();

        [GeneratedRegex(@"(?<!\p{L})(?:falta\s+algo|le\s+falta\s+algo|(?:il\s+)?(?:lui\s+)?manque\s+quelque\s+chose)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex ManqueVague();

        // « Il te manque quelque chose AVANT "levanto" » : un mot manquant à une place, pas une graphie.
        [GeneratedRegex(@"(?<!\p{L})(?:avant|apr[eè]s|devant|antes|despu[eé]s|delante)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex Position();

        [GeneratedRegex(@"(?<!\p{L})(?:pour\s+(?:taper|[ée]crire|faire|obtenir)|para\s+(?:escribir|poner)|appui\s+long|clavier|teclado|copi\p{L}*-coll\p{L}*|copier-coller|touche)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex AidePourEcrire();
    }
}
