using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// #118 (audit espagnol 2, D8) : GARANTIE PAR LE CODE, quel que soit le modèle. Quand le message TAPÉ de l'élève contient
    /// des fautes sûres (<see cref="LangueEtrangereAuTour.FautesTapees"/>), aucune phrase de la réponse ne s'OUVRE sur un
    /// compliment global (« ¡Muy bien! », « Muy bien contado, … », « ¡Bien! », « Bravo », « Perfecto », « Très bien »…).
    /// Retest d'Adam (lot 15) : 2 ✗ au tableau, puis « [ES]Muy bien contado, me gusta tu fin de semana. Pero hay dos
    /// palabras… » : le fait « pas de Oui » (<see cref="LangueEtrangereAuTour.PasDeOuiSurUneFaute"/>) était parti, le modèle
    /// a validé quand même.
    /// <para>
    /// Décision du coordinateur : seule l'OUVERTURE est retirée ; le compliment ciblé sur le sens qui suit reste
    /// (« Muy bien contado, me gusta tu fin de semana. » → « Me gusta tu fin de semana. »). Une exclamation qui n'est qu'un
    /// compliment (« ¡Muy bien, Léa! ») part entière ; un bloc de voix vidé ([ES][/ES]) est retiré. Tous les blocs
    /// techniques ([ARDOISE], [FICHE], [RAPPORT], [DICTEE], [COMPREHENSION_ORALE]…) sont intacts (v2). « Muy bien » au milieu d'une phrase, dans une question (« ¿Muy bien? ») ou suivi
    /// d'autre chose qu'une ponctuation (« Bien que… », « Muy bien que preguntes ») n'est pas touché.
    /// </para>
    /// Activée seulement hors accueil, pour un message tapé (pas au micro) où le code voit des fautes d'espagnol.
    /// </summary>
    public sealed partial class OuvertureSansComplimentGarde
    {
        private readonly StringBuilder _attente = new();
        private string _report = string.Empty;
        private string? _blocOuvert;

        private OuvertureSansComplimentGarde() { }

        /// <summary>Ouvertures retirées par le code dans ce flux.</summary>
        public int Retraits { get; private set; }

        /// <summary>La garde du tour, ou null : accueil, message venu du micro, ou aucune faute tapée vue par le code.</summary>
        public static OuvertureSansComplimentGarde? Depuis(string? agentSlug, string? messageEnvoye, bool accueil)
        {
            if (accueil || string.IsNullOrWhiteSpace(messageEnvoye)) return null;
            // Seul le texte TAPÉ compte, pas les faits ajoutés par le code (« \n\n[ÉCRIT DE L'ÉLÈVE…] »).
            var tape = messageEnvoye;
            var repere = tape.IndexOf("\n\n[", StringComparison.Ordinal);
            if (repere >= 0) tape = tape[..repere];
            return LangueEtrangereAuTour.FautesTapees(agentSlug, tape, LangueEtrangereAuTour.MessageVenuDuMicro(messageEnvoye))
                ? new OuvertureSansComplimentGarde() : null;
        }

        public string Passer(string? fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return string.Empty;
            _attente.Append(fragment);
            var texte = _attente.ToString();
            // Retenue jusqu'à une fin de phrase (ou un bloc fermé) : une ouverture se juge sur le début de phrase entier.
            var sur = FormeJusteGarde.PointSur(texte);
            if (sur <= 0) return string.Empty;
            _attente.Remove(0, sur);
            return Rendre(texte[..sur], false);
        }

        public string Terminer()
        {
            var reste = _attente.ToString();
            _attente.Clear();
            return Rendre(reste, true);
        }

        // #118 v2 (🟠 d'Ismail) : TOUS les blocs techniques [NOM]…[/NOM] sont intacts ([COMPREHENSION_ORALE], [CONTROLE_NOTIONS],
        // [EVALUATION…], [RELECTURE]…), pas seulement les 4 premiers. Les balises de langue ([ES], [EN]…) et [VOIX] restent
        // traitées. Les balises SEULES (sans fermeture) ne protègent rien : elles sont listées ici ; une balise inconnue
        // protège jusqu'à sa fermeture ou la fin du message (sens sûr : rien n'est retiré).
        private static readonly HashSet<string> BalisesSeules = new(StringComparer.OrdinalIgnoreCase)
        {
            "VOIX", "FIN_SEANCE", "TABLEAU_EFFACE", "DEMANDE_DOCUMENT", "DEBUT_EVALUATION", "SUPPORT_EVALUATION",
            "RETRAIT_PROPOSE", "TYPE_DICTEE", "CORRECTION_TERMINEE", "CONVERSATION", "EXERCICE_LECTURE", "DICTEE_ABANDONNEE",
            "EVALUATION_ABANDONNEE", "CHOIX_EXERCICE_SONS", "ALERTE_ADULTE", "TYPE_SUPPORT", "SUPPORT_SON", "SUPPORT_ECRIT",
            "LU_A_VOIX_HAUTE", "MAJUSCULES",
        };

        private string Rendre(string morceau, bool dernier)
        {
            // Le bloc de voix retenu au morceau d'avant (déjà rendu) se recolle DEVANT la sortie, pas devant le texte à juger.
            var sortie = new StringBuilder(_report);
            _report = string.Empty;
            var i = 0;
            while (i < morceau.Length)
            {
                if (_blocOuvert is not null)
                {
                    var c = morceau.IndexOf($"[/{_blocOuvert}]", i, StringComparison.OrdinalIgnoreCase);
                    var fin = c < 0 ? morceau.Length : c + _blocOuvert.Length + 3;
                    sortie.Append(morceau, i, fin - i);
                    // #118 v3 : la fermeture d'un bloc technique vaut début de phrase pour la suite.
                    if (c >= 0) { _blocOuvert = null; _debutDePhrase = true; }
                    i = fin;
                    continue;
                }
                var (o, nom) = ProchainBloc(morceau, i);
                if (o < 0) { sortie.Append(Neutraliser(morceau[i..])); break; }
                sortie.Append(Neutraliser(morceau[i..o]));
                if (_espaceAvantLaSuite == true) sortie.Append(' ');
                _espaceAvantLaSuite = null;
                _dernier = ']';
                sortie.Append(morceau, o, nom!.Length + 2);
                _blocOuvert = nom;
                i = o + nom.Length + 2;
            }
            var rendu = BlocDeVoixVide().Replace(sortie.ToString(), "");
            // Un bloc de voix ouvert dont tout le texte vient d'être retiré : on attend la suite (sinon « [ES] » orphelin).
            if (!dernier && Retraits > 0 && BaliseOuverteEnFin().Match(rendu) is { Success: true } m)
            {
                _report = rendu[m.Index..];
                rendu = rendu[..m.Index];
            }
            return rendu;
        }

        private static (int Indice, string? Nom) ProchainBloc(string texte, int depuis)
        {
            for (var m = BaliseDeBloc().Match(texte, depuis); m.Success; m = m.NextMatch())
            {
                var nom = m.Groups["n"].Value;
                if (!BalisesSeules.Contains(nom)) return (m.Index, nom);
            }
            return (-1, null);
        }

        // Balise de bloc technique : nom en MAJUSCULES de 3 caractères ou plus (les balises de langue en ont 2) ; les 4
        // blocs historiques restent reconnus quelle que soit la casse.
        [GeneratedRegex(@"\[(?<n>(?-i:[A-Z][A-Z0-9_]{2,})|(?i:ARDOISE|FICHE|RAPPORT|DICTEE))\]")]
        private static partial Regex BaliseDeBloc();

        /// <summary>Retire les ouvertures de compliment d'un texte hors blocs (plusieurs à la suite : « ¡Muy bien! ¡Bravo! »).</summary>
        internal string Neutraliser(string texte)
        {
            if (texte.Length == 0) return texte;
            // #118 v3 : état de fin jugé sur le texte REÇU (avant retrait), pour le morceau suivant du flux.
            var debutApres = DebutDePhrase(texte, texte.Length);
            for (var passe = 0; passe < 3; passe++)
            {
                var avant = texte;
                var courant = texte;
                texte = Ouverture().Replace(texte, m =>
                {
                    if (!DebutDePhrase(courant, m.Index)) return m.Value;
                    Retraits++;
                    var finDePhrase = m.Groups["fin"].Value.Trim() is var f && (f.StartsWith('!') || f == ".");
                    // Exclamation qui n'est qu'un compliment : elle part entière (marque \u0002, espaces réglés par Espaces).
                    // Sinon, la suite de la phrase reste, avec son « ¡ » d'ouverture et une majuscule (voir Majuscule).
                    return finDePhrase ? "\u0002" : m.Groups["ex"].Success ? "¡\u0001" : "\u0001";
                });
                texte = Majuscule(texte);
                if (texte == avant) break;
            }
            _debutDePhrase = debutApres;
            return Espaces(texte);
        }

        // #118 v3 (🟠 d'Ismail) : la position juste avant une ouverture est-elle un début de phrase ? On remonte en sautant
        // les espaces et les balises de LANGUE ([ES], [/ES], [VOIX]…), qui ne sont pas des débuts de phrase par elles-mêmes
        // (« on dit [ES]Bien.[/ES] » n'est pas une ouverture). Début de phrase : . ! … fin de ligne, une autre balise
        // (balise seule, fermeture de bloc technique), une exclamation déjà retirée, ou — au début du morceau — l'état laissé
        // par le morceau précédent (_debutDePhrase) : « après ? » se juge ainsi à l'identique en flux et d'un coup.
        private bool _debutDePhrase = true;

        private bool DebutDePhrase(string texte, int position)
        {
            var k = position - 1;
            while (k >= 0)
            {
                var c = texte[k];
                if (c is ' ' or '\t') { k--; continue; }
                if (c == ']')
                {
                    var o = texte.LastIndexOf('[', k);
                    if (o >= 0 && BaliseDeLangue().IsMatch(texte.AsSpan(o, k - o + 1))) { k = o - 1; continue; }
                }
                return c is '.' or '!' or '…' or '\n' or '\r' or ']' or '\u0002';
            }
            return _debutDePhrase;
        }

        [GeneratedRegex(@"^\[/?(?:[A-Za-z]{2}|VOIX|voix)\]$")]
        private static partial Regex BaliseDeLangue();

        // Espaces autour d'une exclamation retirée, d'un morceau du flux à l'autre : rien après une balise, une fin de ligne
        // ou le début ; une seule espace entre deux phrases gardées.
        private char _dernier = '\n';
        private bool? _espaceAvantLaSuite;

        private string Espaces(string texte)
        {
            if (_espaceAvantLaSuite is { } espace && texte.Length > 0)
            {
                texte = texte.TrimStart(' ', '\t');
                if (texte.Length == 0) return texte;
                if (espace && texte[0] is not '[' and not '\n' and not '\u0002') texte = " " + texte;
                _espaceAvantLaSuite = null;
            }
            texte = RetraitEtEspaces().Replace(texte, m =>
            {
                var gauche = m.Index == 0 ? _dernier : texte[m.Index - 1];
                var colle = gauche is ']' or '\n' or ' ' or '\t';
                if (m.Index + m.Length == texte.Length) { _espaceAvantLaSuite = !colle; return ""; }
                var droite = texte[m.Index + m.Length];
                return colle || droite is '[' or '\n' ? "" : " ";
            });
            if (texte.Length > 0) _dernier = texte[^1];
            return texte;
        }

        [GeneratedRegex("[ \t]*\u0002[ \t\u0002]*")]
        private static partial Regex RetraitEtEspaces();

        /// <summary>La première lettre après la marque \u0001 passe en majuscule ; la marque disparaît.</summary>
        private static string Majuscule(string texte)
        {
            var k = texte.IndexOf('\u0001');
            while (k >= 0)
            {
                texte = texte.Remove(k, 1);
                var j = k;
                while (j < texte.Length && char.IsWhiteSpace(texte[j])) j++;
                if (j < texte.Length && char.IsLetter(texte[j]))
                    texte = texte[..j] + char.ToUpperInvariant(texte[j]) + texte[(j + 1)..];
                k = texte.IndexOf('\u0001');
            }
            return texte;
        }

        // Début de phrase : début du texte, après . ! … une fin de ligne ou une balise. Le compliment, un participe éventuel
        // (« Muy bien contado »), un prénom éventuel (« ¡Muy bien, Léa! »), puis OBLIGATOIREMENT une ponctuation (! . , : —) :
        // « Bien que… », « Muy bien que preguntes », « ¿Muy bien? » ne sont pas des ouvertures.
        // #118 v2 (🟠 d'Ismail) : un « (Muy) bien » qui RÉPOND est de l'espagnol modèle, pas un compliment : jamais après
        // « : », « ? » ou un guillemet (« ¿Cómo estás? Bien, gracias. », « respondes: Bien, gracias »), jamais suivi de
        // « gracias » ou de « ¿y tú? / ¿y usted? » (« ¡Hola! Bien, gracias, ¿y tú? »). Les adjectifs (genial, super,
        // fantástico, estupendo, fenomenal, excelente) ne partent que suivis de « ! » ou de « , » + prénom : « Genial, la
        // película. » parle du film.
        // #118 v3 : le début de phrase n'est plus jugé ici (lookbehind) mais par DebutDePhrase, qui voit le morceau précédent.
        [GeneratedRegex(@"(?<!\p{L})(?<ex>¡[ \t]*)?(?:(?:muy\s+bien|bien\s+hecho|qu[eé]\s+bien|buen\s+trabajo|tr[eè]s\s+bien|bien\s+jou[eé]|bon\s+travail|bravo|bien|perfect[oa]|parfait)" + Participe + "(?:" + Prenom + ")?" + Fin
            + @"|(?:excelente|excellent|genial|g[eé]nial|estupend[oa]|fenomenal|fant[aá]stic[oa]|fantastique|super)" + Participe + "(?:" + Prenom + Fin + @"|(?<fin>[ \t]*!+[ \t]*)))"
            + @"(?![ \t]*(?:muchas\s+)?gracias(?!\p{L})|[ \t]*¿?[ \t]*y\s+(?:t[uú]|usted|ustedes|vos)(?!\p{L}))", RegexOptions.IgnoreCase)]
        private static partial Regex Ouverture();

        private const string Participe = @"(?:\s+(?:contado|dicho|escrito|hecho|pensado|visto|intentado|trabajado|redactado|explicado|jou[eé]|[eé]crit|racont[eé]))?";
        private const string Prenom = @"[ \t]*,[ \t]*(?-i:\p{Lu})[\p{L}-]*";
        private const string Fin = @"(?<fin>[ \t]*(?:!+|\.(?!\.)|,|:|—|–)[ \t]*)";

        [GeneratedRegex(@"\[(?<t>[A-Za-z]{2}|VOIX|voix)\][ \t]*\[/\k<t>\][ \t]*")]
        private static partial Regex BlocDeVoixVide();

        [GeneratedRegex(@"\[(?:[A-Za-z]{2}|VOIX|voix)\][ \t]*$")]
        private static partial Regex BaliseOuverteEnFin();
    }
}
