using System.Text;
using System.Text.RegularExpressions;
using DomainMessage = SchoolWebApp.Domain.Models.Message;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// #95 KO lot 11 (5e réouverture) : GARANTIE PAR LE CODE, quel que soit le modèle. Aucune forme juste d'un mot
    /// encore à corriger par l'élève ne sort : ni dans le texte, ni au tableau, ni dans la voix. Retest d'Adam :
    /// « Es la misma palabra que "estáis" » (estais pas encore corrigé) et, à l'accueil, « On repart sur "llamo",
    /// "español" et "francés" ? ». Les consignes (faits) le disaient déjà depuis le lot 7 ; le modèle les a enfreintes.
    /// <para>
    /// Mots gardés : les mots ✗ du tableau affiché (<see cref="LangueEtrangereAuTour.TableauAffiche"/>) que l'élève n'a
    /// pas réécrits justes depuis (<see cref="LangueEtrangereAuTour.MotsEncoreACorriger"/>, sa réponse du tour comprise),
    /// et les fautes qu'il vient de taper (<see cref="LangueEtrangereAuTour.FautesEspagnol"/>). Un mot qu'il vient de
    /// corriger n'est pas gardé : le professeur peut valider avec sa forme juste.
    /// </para>
    /// Hors tableau, une phrase qui contient une forme juste gardée est remplacée par un indice sans la réponse
    /// (« Regarde encore « estais » : il manque un accent écrit. ») ; au tableau et dans une balise, la forme juste est
    /// remplacée par la forme tapée (le tableau montre sa phrase telle qu'il l'a écrite). Cours d'espagnol tapé
    /// seulement : une réponse venue du micro se juge au son (Min's), la garde ne s'active pas.
    /// </summary>
    public sealed partial class FormeJusteGarde
    {
        private readonly List<(string Tape, string Juste, string Indice)> _gardes;
        private readonly StringBuilder _attente = new();
        private readonly HashSet<string> _indicesDonnes = new(StringComparer.OrdinalIgnoreCase);
        private readonly IReadOnlyList<string> _textesEleve;
        private string? _reponse;
        // Audit espagnol 2 (D12) : accueil « retour » (pas de réponse de l'élève à ce tour).
        private bool _accueil;
        // D12 v2 : une [DICTEE] ouverte dans un morceau précédent du flux (texte du prof, jamais réécrit à l'accueil).
        private bool _dansDictee;
        // #127 : un [ES] ouvert dans une phrase précédente du flux ; la phrase précédente du paragraphe parlait de SA phrase.
        private bool _dansEs;
        private bool _saPhrase;
        // Audit espagnol 2 (D10) : formes gardées SANS exiger EnCorrection (« yo me », « me ducho » : jamais utiles tant que
        // le ✗ du pronom attend), leur remplacement dans une question / balise / au tableau (« yo __ »), et le ✗ de pronom
        // en attente (pour reconnaître la série « tú te…, él se… »).
        private readonly HashSet<string> _toujours = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _remplacement = new(StringComparer.OrdinalIgnoreCase);
        private (string Tape, string Indice)? _pronom;

        /// <summary>Nombre de phrases ou de mots remplacés par le code dans ce flux.</summary>
        public int Remplacements { get; private set; }

        /// <summary>Les mots tapés gardés (pour le journal et les tests).</summary>
        public IReadOnlyList<string> MotsGardes => _gardes.Select(g => g.Tape).Distinct().ToList();

        /// <summary>Essais ratés sur un mot ✗ après lesquels la forme juste peut être donnée (prompt : « deux essais ratés »).</summary>
        public const int EssaisAvantLaReponse = 2;

        internal FormeJusteGarde(IReadOnlyList<(string Tape, string Juste, string Indice)> gardes, IReadOnlyList<string>? textesEleve = null)
        {
            _gardes = gardes.ToList();
            _textesEleve = textesEleve ?? [];
        }

        /// <summary>
        /// La garde du tour, ou null (rien à garder). <paramref name="messageEnvoye"/> = le message du tour envoyé au modèle
        /// (réponse de l'élève puis faits du code, séparés par une ligne vide) ; <paramref name="accueil"/> : pas de réponse.
        /// </summary>
        public static FormeJusteGarde? Depuis(string? agentSlug, IEnumerable<DomainMessage>? historique, string? messageEnvoye, bool accueil)
        {
            if (Prompts.PromptsPedagogiques.LangueDe(agentSlug) != "es") return null;
            // #111 KO lot 14 : tous les repères du micro (le fait 5 « redit au micro » seul n'était pas vu : la garde jugeait
            // alors la transcription comme un écrit tapé et sortait « Regarde encore « frances » : il manque un accent »).
            if (LangueEtrangereAuTour.MessageVenuDuMicro(messageEnvoye)) return null;
            var reponse = accueil ? null : ReponseDeLEleve(messageEnvoye);
            return Pour(historique?.Select(m => (m.Role ?? string.Empty, (string?)m.Contenu)) ?? [], reponse, accueil);
        }

        /// <summary>Le cœur testable : fil d'avant (rôle, contenu) + réponse tapée du tour (null à l'accueil).</summary>
        internal static FormeJusteGarde? Pour(IEnumerable<(string Role, string? Contenu)> historique, string? reponse, bool accueil = false)
        {
            var gardes = new List<(string, string, string)>();
            var fil = historique.ToList();
            // v2 : deux essais ratés sur un mot (règle du prompt) → libéré, le professeur donne enfin la forme juste. Pas à
            // l'accueil : une nouvelle séance fait chercher à nouveau.
            var attente = LangueEtrangereAuTour.MotsEnAttente(fil, reponse, reponse is null ? null : EssaisAvantLaReponse);
            var liberes = LangueEtrangereAuTour.MotsEnAttente(fil, reponse).Select(m => m.Tape)
                .Except(attente.Select(m => m.Tape), StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (tape, justes, indice) in attente)
                foreach (var j in justes) Ajouter(gardes, tape, j, indice);
            // Audit 2 (D8) : le mot cité dans une question en français (« C'est quoi un medico ? ») n'est pas gardé.
            foreach (var f in LangueEtrangereAuTour.FautesTapeesEspagnol(reponse))
                if (!f.Pourquoi.StartsWith("il manque le ¿") && !f.Pourquoi.StartsWith("pronom") && !liberes.Contains(f.Tape))
                    Ajouter(gardes, f.Tape, f.Juste, LangueEtrangereAuTour.IndiceSansReponse(f));
            // Ce qu'il a écrit (pour reconnaître SA phrase corrigée dans une citation de plusieurs mots).
            var textes = fil.Where(m => m.Role == "user" && !string.IsNullOrWhiteSpace(m.Contenu)).Select(m => m.Contenu!)
                .Append(reponse ?? string.Empty).Where(t => t.Length > 0).ToList();
            // Audit 1105 (B1) : même sans mot gardé au départ, la garde suit le flux : un ✗ posé par le professeur DANS ce
            // message (« ✗ « es » ») garde la forme juste pour la suite du message (« ¿Tu madre está cansada…? »).
            var garde = new FormeJusteGarde(gardes, textes) { _reponse = reponse, _accueil = accueil };
            // Audit espagnol 2 (D10) : ✗ de pronom réfléchi au tableau affiché, puis tapé à ce tour.
            var (porteur, depuis) = LangueEtrangereAuTour.TableauAffiche(fil);
            var pronomsLiberes = garde.GarderLesPronoms(LangueEtrangereAuTour.DernierTableau(porteur), depuis.Append(reponse).ToList());
            foreach (var (personne, pronom, verbe) in LangueEtrangereAuTour.PronomsReflechisFaux(reponse))
                if (!pronomsLiberes.Contains($"{pronom} {verbe}"))
                    garde.GarderPronom(personne, pronom, verbe, $"ce pronom ne va pas avec « {personne} »");
            return garde;
        }

        /// <summary>
        /// Audit espagnol 2 (D10, « como "yo me llamo", "tú te llamas"… ») : un ✗ de pronom réfléchi (« Yo se ducho », ✗ « se »)
        /// n'a pas de forme juste d'un seul mot (« me » est un mot de tous les jours) : on garde « yo me » et « me ducho ». Même
        /// règle que les autres mots : corrigé par l'élève (« me ducho » dans sa dernière réponse qui en parle) ou deux essais
        /// ratés (hors accueil) → libéré. Renvoie les fautes libérées (« se ducho »).
        /// </summary>
        private HashSet<string> GarderLesPronoms(string? tableau, IReadOnlyList<string?> reponses)
        {
            var liberes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(tableau)) return liberes;
            var croix = LangueEtrangereAuTour.CroixDuTableau(tableau);
            var phrases = string.Join("\n", tableau.Split('\n').Where(l => !l.Contains('✗')));
            const RegexOptions o = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            foreach (var (personne, pronom, verbe) in LangueEtrangereAuTour.PronomsReflechisFaux(phrases))
            {
                var c = croix.FirstOrDefault(x => string.Equals(x.Tape, pronom, StringComparison.OrdinalIgnoreCase));
                if (c.Tape is null) continue;
                var juste = new Regex($@"(?<!\p{{L}}){(personne == "yo" ? "me" : "te")}\s+{Regex.Escape(verbe)}(?!\p{{L}})", o);
                var faux = new Regex($@"(?<!\p{{L}}){Regex.Escape(pronom)}\s+{Regex.Escape(verbe)}(?!\p{{L}})", o);
                var reflechi = personne == "yo" ? "me" : "te";
                // D10 v2 (🟠 d'Ismail) : la question du prof (« ¿Qué pronombre va con « yo »? ») appelle une réponse courte.
                // Juste : « yo me… » (« tú te… », avec accent : « tu te » est du français) ou la réponse réduite au pronom
                // (« me », « Me ? », « c'est me »). Essai raté : réduite à un autre pronom (« te », « le ? ») ou « yo te ducho ».
                var personneJuste = new Regex($@"(?<!\p{{L}}){(personne == "yo" ? "yo" : "tú")}\s+{reflechi}(?!\p{{L}})", o);
                var personneFausse = new Regex($@"(?<!\p{{L}}){(personne == "yo" ? "yo" : "tú")}\s+(?!{reflechi}(?!\p{{L}}))(?:me|te|se|le|lo|la|nos|os)\s+\p{{L}}", o);
                var corrige = false;
                var rates = 0;
                foreach (var r in reponses.Where(r => !string.IsNullOrWhiteSpace(r)))
                {
                    var seul = PronomSeul(r!);
                    if (faux.IsMatch(r!) || personneFausse.IsMatch(r!) || (seul is not null && seul != reflechi)) { corrige = false; rates++; }
                    else if (juste.IsMatch(r!) || personneJuste.IsMatch(r!) || seul == reflechi) corrige = true;
                }
                if (corrige || (_reponse is not null && rates >= EssaisAvantLaReponse)) { liberes.Add($"{pronom} {verbe}"); continue; }
                GarderPronom(personne, pronom, verbe, c.Indice);
            }
            return liberes;
        }

        /// <summary>
        /// D10 v2 : la réponse réduite à un seul pronom réfléchi (« me », « Te ? », « c'est me », « el pronombre es se »),
        /// sinon null (« me ou te ? », « Tu peux me dire ? », « je sais pas »).
        /// </summary>
        private static string? PronomSeul(string reponse)
        {
            var n = Normal(reponse);
            n = Regex.Replace(n, @"^(?:c est|el pronombre es|es|le pronom c est|le pronom est)\s+", string.Empty);
            return n is "me" or "te" or "se" or "le" or "lo" or "nos" or "os" ? n : null;
        }

        private void GarderPronom(string personne, string pronom, string verbe, string indice)
        {
            var reflechi = personne == "yo" ? "me" : "te";
            // « tu te » sans accent n'est pas gardé : c'est aussi du français (« tu te souviens ? »).
            foreach (var (juste, blanc) in new[] { ($"{personne} {reflechi}", $"{personne} __"), ($"{reflechi} {verbe}", $"__ {verbe}") })
            {
                Ajouter(_gardes, pronom, juste, indice);
                _toujours.Add(juste);
                _remplacement[juste] = blanc;
            }
            _pronom ??= (pronom, string.IsNullOrWhiteSpace(indice) ? "ce pronom ne va pas avec cette personne" : indice);
        }

        /// <summary>Audit espagnol 2 (D10) : la série des pronoms réfléchis (« tú te llamas, él se llama ») donne la réponse.</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:yo\s+me|tú\s+te|(?:él|ella|usted)\s+se|nosotr[oa]s\s+nos|vosotr[oa]s\s+os|(?:ellos|ellas|ustedes)\s+se)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex SeriePronoms();

        /// <summary>
        /// Audit espagnol 2 (D12) : à l'accueil, une forme juste en attente sort dans une phrase de l'élève REFORMULÉE (« tu
        /// padre que comió en casa ») que <see cref="EnCorrection"/> ne reconnaît pas. À l'accueil, toute forme juste en
        /// attente est donc remise telle qu'il l'avait écrite, SAUF ces mots de tous les jours d'un cours d'espagnol (« ¿Cómo
        /// está tu familia? », « seguimos con el español »), qui restent jugés par EnCorrection.
        /// </summary>
        private static readonly HashSet<string> MotsCourants = new(StringComparer.OrdinalIgnoreCase)
        {
            "está", "estás", "están", "estáis", "español", "española", "francés", "inglés", "alemán", "España", "también",
            "después", "además", "todavía", "jamás", "aquí", "allí", "ahí", "mañana", "días", "año", "años", "fácil", "difícil",
            "último", "próximo", "lección", "sábado", "miércoles", "llama", "llamas",
        };

        /// <summary>
        /// D12 v2 (lot 15) : la phrase du prof parle-t-elle de la phrase / de la faute de l'élève (« la última vez », « te
        /// quedó… por corregir », « tu avais écrit », « ta phrase », « hablamos de »…) ? Sinon (« [ES]Hola, me llamo
        /// Marta…[/ES] » à écouter, un exemple, une lecture), la forme juste passe telle quelle à l'accueil.
        /// </summary>
        [GeneratedRegex(@"(?<!\p{L})(?:la\s+(?:última|ultima|otra)\s+vez|el\s+otro\s+día|la\s+semana\s+pasada|la\s+(?:dernière|derniere)\s+fois|"
            + @"l['’]autre\s+(?:jour|fois)|la\s+(?:séance|seance)\s+(?:dernière|derniere|précédente|precedente)|(?:por|à|a)\s+(?:corregir|corriger)|"
            + @"te\s+(?:quedó|quedo|faltó|falto)|(?:il\s+)?te\s+restait|(?:tu\s+)?(?:avais|as)\s+écrit|(?:escribiste|habías\s+escrito|pusiste)|"
            + @"tu\s+(?:frase|error|errores|palabra|palabrita|oración|fallo)|tes\s+(?:phrases|fautes|mots)|ta\s+(?:phrase|faute)|ton\s+mot|"
            + @"palabrita|hablamos\s+de|on\s+(?:a|avait)\s+parlé|nos\s+(?:quedamos|habíamos\s+quedado)|on\s+s['’](?:était|est)\s+arrêtés?)(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ParleDeSaPhrase();

        /// <summary>
        /// D12 v3 : annonce d'un passage à écouter ou d'un texte modèle (« Escucha », « Voy a leerte », « Te leo », « je te
        /// lis », « écoute bien », « réécoute », « comprensión oral », « texte modèle », [A_ECOUTER], [COMPREHENSION_ORALE]).
        /// « je t'écoute » n'en est pas une.
        /// </summary>
        [GeneratedRegex(@"(?<!\p{L})(?<!t['’])(?:escuch(?:a|ad|ar)|voy\s+a\s+leer(?:te|os)?|(?:te|os)\s+(?:l[oa]s?\s+)?(?:leo|vuelvo\s+a\s+leer)|vuelvo\s+a\s+leer|"
            + @"comprensi[óo]n\s+(?:oral|auditiva)|r?[ée]?[ée]coute(?:z)?|je\s+(?:te\s+)?(?:re)?lis|texte\s+mod[èe]le|texto\s+modelo|"
            + @"lis\s+ce\s+(?:petit\s+)?texte|lee\s+(?:este|el)\s+texto)(?!\p{L})|\[A_ECOUTER\]|\[COMPREHENSION_ORALE\]|"
            // #95 v2 (🟠 1c d'Omar) : le modèle de répétition imposé par D7 (« Répète après moi : [ES]…[/ES] », « Repite
            // (después de mí) : [ES]…[/ES] ») est une cible à dire, comme une écoute.
            + @"(?<!\p{L})(?:r[ée]p[èée]te(?:z)?|repit(?:e|a|an|ad))(?:\s+(?:apr[èe]s\s+moi|despu[ée]s\s+de\s+m[íi]|conmigo))?\s*:\s*\[(?:ES|VOIX)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex AnnonceEcoute();

        /// <summary>D12 v3 : balise de voix / d'écoute qui ouvre ou ferme le passage (« [ES] », « [/ES] », « [VOIX] »…).</summary>
        [GeneratedRegex(@"\[(?<f>/)?(?:ES|VOIX|A_ECOUTER|COMPREHENSION_ORALE)\b[^\]]*\]", RegexOptions.IgnoreCase)]
        private static partial Regex BaliseEcoute();

        // D12 v3 : 0 = pas d'écoute, 1 = écoute annoncée (passage en texte), 2 = passage dans une balise ouverte,
        // 3 (#95 v2) = balise refermée : le [ES] SUIVANT est encore le passage (annonce dans son propre [ES], format réel).
        private int _ecoute;

        /// <summary>
        /// D12 v3 : cette phrase fait-elle partie d'un passage à écouter annoncé ? Le passage court de l'annonce jusqu'à la
        /// balise fermante ([/ES]…), ou, sans balise, jusqu'à la fin du paragraphe / la 1re question. Une phrase qui parle de
        /// SA phrase (« la última vez… por corregir ») n'est jamais exemptée et clôt l'écoute.
        /// </summary>
        private bool PassageAEcouter(string phrase)
        {
            var annonce = AnnonceEcoute().IsMatch(phrase);
            if (annonce && _ecoute != 2) _ecoute = 1;
            if (_ecoute == 0) return false;
            if (ParleDeSaPhrase().IsMatch(phrase)) { if (_ecoute != 2) _ecoute = 0; return false; }
            var balises = BaliseEcoute().Matches(phrase);
            // #95 v2 (🟠 1b d'Omar) : Lucía annonce dans un [ES] et lit le texte dans le [ES] SUIVANT. Une balise refermée
            // garde l'écoute pour le [ES] suivant (3), jusqu'à la 1re question ou phrase HORS balise.
            if (balises.Count > 0)
            {
                var derniere = balises[^1];
                var apres = phrase[(derniere.Index + derniere.Length)..];
                _ecoute = !derniere.Groups["f"].Success ? 2 : apres.Contains('?') || apres.Contains('¿') ? 0 : 3;
            }
            else if (_ecoute == 3 && !annonce && phrase.Any(char.IsLetter)) { _ecoute = 0; return false; }
            else if (_ecoute == 1 && !annonce && phrase.Any(char.IsLetter)
                && (phrase.Contains('?') || phrase.Contains('¿') || phrase.TrimEnd(' ', '\t').EndsWith("\n\n"))) _ecoute = 0;
            return true;
        }

        /// <summary>
        /// #127 : mots qui n'existent qu'en français (« tu », « le », « me », « de », « que », « en », « a » écartés : ils sont
        /// aussi espagnols, « mira tu frase », « ¿qué le falta? »).
        /// </summary>
        [GeneratedRegex(@"(?<!\p{L})(?:je|j['’]|il|ils|elle|elles|n['’]|pas|les|des|du|est|c['’]est|mon|ma|mes|ton|ta|tes|sa|ses|sur|avec|pour|dans|"
            + @"ai|as|suis|comment|quoi|et|qui|ce|cette|ces|donc|mais|ou|où|au|aux|on|nous|vous|très|aussi|puis|quand|car|sans|chez|"
            + @"leur|leurs|mot|mots|phrase|regarde|écris|écrit|bon|bonne|bravo|oui|non|alors|voici|voilà|encore|toi|moi)(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex MotSeulementFrancais();

        [GeneratedRegex(@"\[(?<f>/)?ES\]", RegexOptions.IgnoreCase)]
        private static partial Regex BaliseEs();

        /// <summary>#127 : un [ES] reste-t-il ouvert à la fin de cette phrase ?</summary>
        private static bool EsOuvertApres(string phrase, bool ouvert)
        {
            foreach (Match b in BaliseEs().Matches(phrase)) ouvert = !b.Groups["f"].Success;
            return ouvert;
        }

        /// <summary>
        /// #127 : la forme juste est-elle dite EN ESPAGNOL par le professeur ? Oui si chacune de ses occurrences est dans un
        /// [ES]…[/ES], ou si la phrase (balises ôtées) n'a aucun mot seulement français (<see cref="MotSeulementFrancais"/>).
        /// « Je te la redis : [ES]Mi padre habla español…[/ES] » : oui ; « "Hablo un poco español" avec le ñ » : non.
        /// </summary>
        internal static bool PhraseEspagnole(string phrase, string juste, bool esAuDebut = false)
        {
            var texte = Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
            // Signes du français aussi : lettres à è ê ç ù, espace avant « ? ! : ; » (« Que penses-tu de sábado ? »), « -tu ».
            if (!MotSeulementFrancais().IsMatch(texte) && texte.IndexOfAny(['à', 'è', 'ê', 'ç', 'ù', 'À']) < 0
                && !Regex.IsMatch(texte, @"\p{L}[   ][?!:;]|\p{L}-(?:tu|vous|il|elle|on|je)(?!\p{L})", RegexOptions.IgnoreCase)) return true;
            var balises = BaliseEs().Matches(phrase);
            var occurrences = MotEntier(juste).Matches(phrase);
            if (occurrences.Count == 0) return false;
            foreach (Match m in occurrences)
            {
                var dedans = esAuDebut;
                foreach (Match b in balises)
                    if (b.Index < m.Index) dedans = !b.Groups["f"].Success;
                if (!dedans) return false;
            }
            return true;
        }

        /// <summary>Une [DICTEE] reste-t-elle ouverte à la fin de cette phrase ?</summary>
        private static bool DicteeOuverteApres(string phrase, bool ouverte)
        {
            var o = phrase.LastIndexOf("[DICTEE]", StringComparison.OrdinalIgnoreCase);
            var f = phrase.LastIndexOf("[/DICTEE]", StringComparison.OrdinalIgnoreCase);
            return o >= 0 || f >= 0 ? o > f : ouverte;
        }

        /// <summary>
        /// Audit 1105 (B1) : ser à la place d'estar, la faute la plus courante que le code ne voit pas seul (« Mi madre es
        /// cansada »). Seulement dans ce sens : « es » est un mot de tous les jours, il n'est jamais gardé.
        /// </summary>
        private static readonly Dictionary<string, string> SerVersEstar = new(StringComparer.OrdinalIgnoreCase)
        {
            ["es"] = "está", ["eres"] = "estás", ["soy"] = "estoy", ["son"] = "están", ["somos"] = "estamos", ["sois"] = "estáis",
        };

        /// <summary>
        /// Les mots ✗ que le professeur vient de poser au tableau de CE message : leur forme juste (connue du code, ou ser →
        /// estar) est gardée pour la suite du message.
        /// </summary>
        private void GarderLesCroixDe(string bloc)
        {
            var contenu = LangueEtrangereAuTour.DernierTableau(bloc) ?? bloc;
            foreach (var (tape, justes, indice) in LangueEtrangereAuTour.CroixDuTableau(contenu))
            {
                var formes = justes.Count > 0 ? justes
                    : SerVersEstar.TryGetValue(tape, out var estar) ? [estar] : (IReadOnlyList<string>)[];
                // Un ✗ redessiné sur un mot qu'il vient de réécrire juste n'est pas gardé : le professeur peut valider.
                foreach (var j in formes)
                    if (_reponse is null || !MotEntier(j).IsMatch(_reponse) || MotEntier(tape).IsMatch(_reponse))
                        Ajouter(_gardes, tape, j, indice);
            }
            GarderLesPronoms(contenu, [_reponse]);
        }

        private static void Ajouter(List<(string, string, string)> gardes, string tape, string juste, string indice)
        {
            if (string.IsNullOrWhiteSpace(juste) || string.Equals(tape, juste, StringComparison.OrdinalIgnoreCase)) return;
            if (gardes.Any(g => string.Equals(g.Item2, juste, StringComparison.OrdinalIgnoreCase))) return;
            gardes.Add((tape, juste, string.IsNullOrWhiteSpace(indice) ? "il manque quelque chose" : indice));
        }

        /// <summary>La réponse de l'élève = le message envoyé jusqu'au premier fait du code (« \n\n[ »).</summary>
        internal static string? ReponseDeLEleve(string? messageEnvoye)
        {
            if (string.IsNullOrWhiteSpace(messageEnvoye) || messageEnvoye.TrimStart().StartsWith('[')) return null;
            var fin = messageEnvoye.IndexOf("\n\n[", StringComparison.Ordinal);
            return fin >= 0 ? messageEnvoye[..fin] : messageEnvoye;
        }

        public string Passer(string? fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return string.Empty;
            _attente.Append(fragment);
            var texte = _attente.ToString();
            var sur = PointSur(texte);
            if (sur <= 0) return string.Empty;
            _attente.Remove(0, sur);
            return Rendre(texte[..sur]);
        }

        public string Terminer()
        {
            var reste = _attente.ToString();
            _attente.Clear();
            return reste.Length == 0 ? string.Empty : Rendre(reste);
        }

        /// <summary>
        /// Blocs cachés gardés entiers, jamais touchés : la fiche, le rapport et (#95 v2, 🟠 1a d'Omar) TOUS les blocs de
        /// bilan masqués au front (liste de #113), même mal écrits (« [COMPREHENSION_ORAL] », voir
        /// <see cref="BalisesMalEcrites.NomCorrige"/>). Le tableau [ARDOISE] est gardé entier lui aussi, forme tapée remise.
        /// </summary>
        private static readonly HashSet<string> BlocsCaches = new(StringComparer.OrdinalIgnoreCase)
        {
            "FICHE", "RAPPORT", "EVALUATION_PREVUE", "DICTEE_CORRIGEE", "COMPREHENSION_ORALE", "EXPRESSION_ORALE", "EXPRESSION_ECRITE",
        };

        [GeneratedRegex(@"\[(?<n>[A-Z_]{4,48})\]", RegexOptions.IgnoreCase)]
        private static partial Regex BaliseOuvrante();

        private static bool EstBloc(string nom)
        {
            if (string.Equals(nom, "ARDOISE", StringComparison.OrdinalIgnoreCase) || BlocsCaches.Contains(nom)) return true;
            var corrige = BalisesMalEcrites.NomCorrige(nom.ToUpperInvariant());
            return corrige is not null && BlocsCaches.Contains(corrige);
        }

        /// <summary>Le prochain bloc ouvert à partir de <paramref name="depuis"/> : (indice, nom tel qu'écrit) ou (-1, null).</summary>
        private static (int Indice, string? Nom) ProchainBloc(string texte, int depuis)
        {
            for (var m = BaliseOuvrante().Match(texte, depuis); m.Success; m = m.NextMatch())
                if (EstBloc(m.Groups["n"].Value)) return (m.Index, m.Groups["n"].Value);
            return (-1, null);
        }

        private static bool EstArdoise(string? nom) => string.Equals(nom, "ARDOISE", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Jusqu'où le texte peut partir : à la fin d'un bloc fermé, juste avant un bloc encore ouvert, ou à la dernière fin
        /// de phrase hors bloc. Jamais au milieu d'un bloc.
        /// </summary>
        internal static int PointSur(string texte)
        {
            var sur = 0;
            var i = 0;
            while (i <= texte.Length)
            {
                var (o, nom) = ProchainBloc(texte, i);
                var zoneFin = o < 0 ? texte.Length : o;
                foreach (var f in Fins(texte[i..zoneFin])) sur = Math.Max(sur, i + f);
                if (o < 0) break;
                sur = Math.Max(sur, o);
                var c = texte.IndexOf($"[/{nom}]", o, StringComparison.OrdinalIgnoreCase);
                if (c < 0) break;
                i = c + nom!.Length + 3;
                sur = Math.Max(sur, i);
            }
            return sur;
        }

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
                sortie.Append(EstArdoise(nom) ? AvecSesCroix(bloc, Substituer(bloc)) : bloc);
                if (EstArdoise(nom)) GarderLesCroixDe(bloc);
                i = fin;
            }
            return sortie.ToString();
        }

        /// <summary>
        /// #127 rouvert (tableau d'Adam « Mi madre esta cansada hoy. — estar : un état passager ») : la forme tapée remise au
        /// tableau est SA faute ; elle n'y reste jamais sans sa ligne ✗ (sinon le tableau la montre comme la forme juste).
        /// La ligne manquante est ajoutée en bas du tableau, avec l'indice sans la réponse.
        /// </summary>
        private string AvecSesCroix(string avant, string apres)
        {
            var fin = apres.LastIndexOf("[/", StringComparison.Ordinal);
            if (fin < 0) return apres;
            var ajout = new StringBuilder();
            // Seulement les lignes de phrase : une forme juste dans le texte d'une ligne ✗ (« no es el verbo correcto aquí »)
            // n'est pas une phrase montrée comme juste.
            var phrases = string.Join("\n", avant.Split('\n').Where(l => !l.Contains('✗')));
            foreach (var (tape, juste, indice) in _gardes)
            {
                if (string.IsNullOrEmpty(juste) || _remplacement.ContainsKey(juste) || !Present(phrases, juste)) continue;
                if (Regex.IsMatch(apres, $@"✗\s*«\s*{Regex.Escape(tape)}\s*»", RegexOptions.IgnoreCase)) continue;
                ajout.Append($"✗ « {tape} » : {indice.TrimEnd('.', ' ')}\n");
            }
            if (ajout.Length == 0) return apres;
            var tete = apres[..fin];
            return tete + (tete.EndsWith('\n') ? string.Empty : "\n") + ajout + apres[fin..];
        }

        /// <summary>
        /// #127 rouvert (modèle d'Adam « Répète après moi : [ES]Mi madre esta en casa.[/ES] ») : le professeur, à qui les faits
        /// interdisent la forme juste d'un mot en attente, écrit lui-même la FORME FAUSSE dans une phrase espagnole à lui (modèle,
        /// exemple, conversation). Le code la remet juste quand il la reconnaît comme faute dans cette phrase (FautesEspagnol :
        /// « esta en casa », pas « esta casa ») ; la suite de <see cref="RendrePhrase"/> juge ensuite la phrase corrigée
        /// comme d'habitude (SA phrase reprise, correction, phrase qui parle d'écriture : forme tapée remise, comme avant).
        /// Jamais dans une phrase qui cite sa forme (« », ✗) ou parle de sa phrase / d'écriture.
        /// </summary>
        private string SansFauteDuProfesseur(string phrase, bool esAuDebut, HashSet<string> remisJustes)
        {
            if (_gardes.Count == 0 || phrase.Contains('✗') || ParleDeSaPhrase().IsMatch(phrase) || ParleDEcriture(phrase)) return phrase;
            const RegexOptions o = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            var texte = Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
            foreach (var (tape, juste, _) in _gardes)
            {
                if (string.IsNullOrEmpty(juste) || _remplacement.ContainsKey(juste) || !Present(phrase, tape)) continue;
                if (Regex.IsMatch(texte, $@"[«""“*]\s*{Regex.Escape(tape)}\s*[»""”*]", o) || !PhraseEspagnole(phrase, tape, esAuDebut)) continue;
                // CORRIGER Ismail #127 : seule l'occurrence FAUTIVE est remise juste (« Esta casa esta limpia » → « Esta casa
                // está limpia », jamais « Está casa ») : chaque occurrence est jugée sur sa fenêtre, de la fin de l'occurrence
                // précédente au début de la suivante (le mot d'avant et ceux d'après, sans l'autre « esta »).
                var occurrences = MotEntier(tape).Matches(phrase).Cast<Match>().ToList();
                var fautives = new HashSet<int>();
                for (var i = 0; i < occurrences.Count; i++)
                {
                    var debut = i == 0 ? 0 : occurrences[i - 1].Index + occurrences[i - 1].Length;
                    var fin = i + 1 < occurrences.Count ? occurrences[i + 1].Index : phrase.Length;
                    var fenetre = Regex.Replace(phrase[debut..fin], @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
                    if (LangueEtrangereAuTour.FautesEspagnol(fenetre).Any(f => string.Equals(f.Tape, tape, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(f.Juste, juste, StringComparison.OrdinalIgnoreCase))) fautives.Add(occurrences[i].Index);
                }
                if (fautives.Count == 0) continue;
                remisJustes.Add(tape);
                phrase = MotEntier(tape).Replace(phrase, m =>
                {
                    if (!fautives.Contains(m.Index)) return m.Value;
                    Remplacements++;
                    return char.IsUpper(m.Value[0]) ? char.ToUpper(juste[0]) + juste[1..] : juste;
                });
                texte = Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
            }
            return phrase;
        }

        private string RendreTexte(string texte)
        {
            if (texte.Length == 0) return texte;
            var sortie = new StringBuilder();
            var debut = 0;
            foreach (var fin in Fins(texte).Append(texte.Length).Distinct())
            {
                if (fin <= debut) continue;
                sortie.Append(RendrePhrase(texte[debut..fin]));
                debut = fin;
            }
            return sortie.ToString();
        }

        /// <summary>
        /// D11 (cas du coordinateur) : phrase qui VALIDE (« parfait », « bravo », « c'est (tout) bon / juste ») en nommant
        /// le signe (« avec le ñ », « avec l'accent », « avec la tilde ») ; jamais une question ni une consigne d'écrire.
        /// </summary>
        internal static bool ValideLeSigne(string phrase) =>
            !phrase.Contains('?') && !phrase.Contains('¿')
            && Regex.IsMatch(phrase, @"(?<!\p{L})avec\s+(?:le\s+ñ|l['’]\s*accent|son\s+accent|ses\s+accents|les\s+accents|la\s+tilde|le\s+tilde)(?!\p{L})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            && Regex.IsMatch(phrase, @"(?<!\p{L})(?:parfait|bravo|super|exact(?:ement)?|c['’]est\s+(?:tout\s+)?(?:bon|juste|ça)|bien\s+jou[ée]|tr[èe]s\s+bien|impeccable)(?!\p{L})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            && !Regex.IsMatch(phrase, @"(?<!\p{L})(?:r?[ée]?[ée]cri[st]|r?[ée]?[ée]crire|tape[sz]?|retape|corrige)(?!\p{L})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// v2 (CORRIGER d'Omar) : une phrase n'est JAMAIS supprimée et une question n'est JAMAIS retirée. Seule une phrase où
        /// la forme juste sert de CORRECTION du ✗ est touchée (<see cref="EnCorrection"/>) ; « ¿Hablas español en casa? » ou
        /// « ¿Cómo está tu hermano? » passent tels quels. Phrase de correction : 1re fois → indice ; question, balise ou indice
        /// déjà donné → la forme tapée remise (comme au tableau).
        /// </summary>
        private string RendrePhrase(string phrase)
        {
            var trouves = new List<(string Tape, string Juste, string Indice)>();
            var accueilSeul = 0;
            // D12 v2 : la reformulation n'est remise que dans une phrase qui parle de SA phrase (« la última vez… por
            // corregir: tu padre que comió »), jamais dans un texte à écouter, un modèle, une lecture ou une [DICTEE].
            var dictee = _dansDictee || phrase.Contains("[DICTEE]", StringComparison.OrdinalIgnoreCase);
            _dansDictee = DicteeOuverteApres(phrase, _dansDictee);
            if (_accueil && dictee) return phrase;
            // D12 v3 (🟠 d'Ismail) : règle INVERSÉE. À l'accueil, la règle v1 vaut partout (« Era sobre tu padre, que comió »,
            // « Volvemos a la frase… », « Una pista… », « Ayer comió bien tu padre » sont gardés, même dans un [ES]) ; seul un
            // PASSAGE À ÉCOUTER annoncé (« écoute bien : [ES]Hola, me llamo Marta…[/ES] ») ou un texte modèle est exempté,
            // sauf la phrase qui parle de SA phrase.
            // #95 KO lot 15 (CAUSE PROFONDE) : la même règle inversée vaut PENDANT la séance. La liste des tournures de
            // correction (EnCorrection) laissait fuir les formulations naturelles : « Compte les syllabes … pour sábado et
            // película », « Mi madre está cansada, c'est bien parti ». Exemptés : écoute annoncée, [DICTEE], et les mots
            // courants hors correction (« ¿Cómo está tu hermano? »).
            // #95 v3 (🔴 d'Omar) : l'écoute n'exempte QUE les branches de la règle inversée ci-dessous. D10 (_toujours),
            // EnCorrection et SA phrase restent appliqués : « Escucha: se escribe « película » », « Répète après moi : [ES]
            // <sa phrase corrigée> » ou « Escucha: yo me ducho » donneraient la réponse.
            var ecoute = PassageAEcouter(phrase);
            // #127 : la règle INVERSÉE ne réécrit jamais une phrase ESPAGNOLE du professeur (dans un [ES], ou sans mot-outil
            // français) : « [ES]Mi padre habla español y francés.[/ES] » (modèle à répéter) ou « …una pregunta en español
            // falta un signo » gardaient « espanol » tapé par l'élève, une faute écrite par le prof. Seule exception : la
            // phrase espagnole qui parle de SA phrase ou de son écriture (D12 : « te quedó una palabrita por corregir: tu padre
            // que comió », « Una pista…: el acento », « Volvemos a la frase de… »), et la suite de ce paragraphe, pour un mot
            // NON courant. Un exemple ou une conversation en espagnol (« Ayer comió bien tu padre, ¿verdad? ») passe tel quel.
            // Les phrases françaises gardent la règle inversée.
            var esAuDebut = _dansEs;
            // CORRIGER Ismail #127 : les occurrences de la forme tapée laissées par SansFauteDuProfesseur ne sont pas des fautes
            // (démonstratif « Esta casa está limpia ») : EnCorrection ne les lit pas comme « esta → está ».
            var remisJustes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            phrase = SansFauteDuProfesseur(phrase, esAuDebut, remisJustes);
            string Jugee((string Tape, string Juste, string Indice) g) => remisJustes.Contains(g.Tape) ? MotEntier(g.Tape).Replace(phrase, "·") : phrase;
            _dansEs = EsOuvertApres(phrase, _dansEs);
            var saPhrase = ParleDeSaPhrase().IsMatch(phrase) || ParleDEcriture(phrase)
                || Regex.IsMatch(phrase, @"(?<!\p{L})(?:pistas?|(?:la|esta|tu)\s+frase)(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var suiteSaPhrase = saPhrase || _saPhrase;
            _saPhrase = suiteSaPhrase && !phrase.TrimEnd(' ', '\t').EndsWith("\n\n");
            var presents = _gardes.Where(g => Present(phrase, g.Juste)).ToList();
            var reprise = presents.Count > 0 && SaPhraseReprise(phrase, presents);
            // D11 (cas du coordinateur, 04/12) : une phrase française qui VALIDE en disant « avec le ñ / avec l'accent »
            // (« Oui, parfait, "Hablo un poco español" avec le ñ, c'est tout bon ! ») montre la forme juste : remettre la
            // forme tapée y écrivait « espanol » « avec le ñ ». Seulement sans question ni consigne d'écrire (sinon la réponse).
            var valideLeSigne = ValideLeSigne(phrase);
            bool Inversee((string Tape, string Juste, string Indice) g) =>
                !ecoute && !dictee && !valideLeSigne && (!PhraseEspagnole(phrase, g.Juste, esAuDebut) || reprise
                    || (MotsCourants.Contains(g.Juste) ? MotRegarde(phrase, g.Juste, presents) : suiteSaPhrase));
            foreach (var g in presents)
            {
                if (_toujours.Contains(g.Juste) || EnCorrection(Jugee(g), g.Tape, g.Juste, _textesEleve)) trouves.Add(g);
                // Audit espagnol 2 (D12) + #95 lot 15 : la forme juste d'un mot en attente sort même reformulée.
                else if (!Inversee(g)) continue;
                else if (!MotsCourants.Contains(g.Juste)) { trouves.Add(g); accueilSeul++; }
                // #95 lot 15 : un mot courant (« está », « sábado ») CITÉ dans une phrase française (« pour sábado et… »), ou
                // dans SA phrase reprise corrigée de PLUSIEURS mots (« Mi madre está cansada » après « esta cansado »).
                // #95 v2 (🟠 2 d'Omar) : règle inversée pour les mots courants aussi : gardé dès que la phrase PARLE D'ÉCRITURE
                // (« Compte les syllabes de sábado », « Mira sábado: ¿dónde cae el acento? »), qu'il est cité seul (« ¿Y
                // sábado? ») ou à côté d'une forme juste NON courante en attente (« sábado y película »). Libre en conversation, même à côté
                // d'un autre mot courant (« hoy está así pero mañana… »).
                else if ((CiteEnFrancais(phrase, g.Juste) || ParleDEcriture(phrase)
                    || RegardeLeMot(phrase, g.Juste) || CiteSeul(phrase, presents)
                    || presents.Any(a => !string.IsNullOrEmpty(a.Juste) && !MotsCourants.Contains(a.Juste))
                    || EnCorrection(SansLesAutres(Jugee(g), presents, g), g.Tape, g.Juste, _textesEleve))) { trouves.Add(g); accueilSeul++; }
            }
            // #95 v3 : un passage écouté qui CORRIGE (SA phrase reprise, « se escribe « película » ») garde toutes les formes
            // en attente qu'il contient : « Répète après moi : [ES]El sábado vi una película.[/ES] » ne donne pas « película ».
            if (ecoute && trouves.Any(t => !_toujours.Contains(t.Juste)))
                foreach (var g in presents.Where(g => !trouves.Contains(g))) trouves.Add(g);
            // Audit espagnol 2 (D10) : la série des pronoms (« tú te duchas, él se ducha ») tant qu'un ✗ de pronom attend.
            if (_pronom is { } p && SeriePronoms().Matches(phrase).Count >= 2 && !trouves.Any(t => t.Tape == p.Tape))
                trouves.Add((p.Tape, string.Empty, p.Indice));
            if (trouves.Count == 0) return phrase;
            // À l'accueil, une phrase qui ne CORRIGE rien (récit de la dernière fois) garde son sens : forme tapée remise.
            if (accueilSeul == trouves.Count) return Substituer(phrase, trouves);
            // Une balise ([ES]…, [VOIX]…) dans la phrase : on n'y coupe rien, on remet la forme tapée.
            if (phrase.Contains('[') || phrase.Contains(']')) return Substituer(phrase, trouves);
            // Une question du professeur reste une question : forme tapée remise, jamais d'indice à sa place.
            if (phrase.Contains('?') || phrase.Contains('¿')) return Substituer(phrase, trouves);
            var tapes = trouves.Select(g => g.Tape).Distinct(StringComparer.OrdinalIgnoreCase).Where(t => _indicesDonnes.Add(t)).ToList();
            if (tapes.Count == 0) return Substituer(phrase, trouves);
            Remplacements++;
            var blanc = phrase[..(phrase.Length - phrase.TrimStart().Length)];
            var finDeLigne = phrase[phrase.TrimEnd().Length..];
            var indice = tapes.Count == 1
                ? $"Regarde encore « {tapes[0]} » : {trouves.First(g => g.Tape == tapes[0]).Indice.TrimEnd('.', ' ')}."
                : $"Regarde encore {Liste(tapes)} : il manque quelque chose à ces mots.";
            // La phrase suivante porte son propre blanc de tête (les fins de phrase tombent juste après la ponctuation).
            return blanc + indice + finDeLigne;
        }

        /// <summary>
        /// #95 KO lot 15 : mots qui n'existent qu'en FRANÇAIS. Une forme juste qui en touche un (« pour sábado et película »,
        /// « le mot está », « sábado dans ta phrase ») est un mot DONT ON PARLE (citation), pas un mot de la conversation
        /// espagnole (« ¿Cómo está tu hermano? », « el sábado fui al cine »).
        /// </summary>
        [GeneratedRegex(@"^(?:pour|et|des|du|dans|sur|avec|est|ou|au|aux|ton|ta|tes|mot|mots|puis|mais|donc|quand|aussi|très|ce|cette|il|elle|je|on|sa|ses|qui|écris|écrit|regarde|pense|comme|vers|chez|car|sans|leur|leurs)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex MotFrancais();

        /// <summary>#95 KO lot 15 : la forme juste a-t-elle un mot seulement français juste avant ou juste après ?</summary>
        internal static bool CiteEnFrancais(string phrase, string juste)
        {
            var texte = Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
            foreach (Match m in MotEntier(juste).Matches(texte))
            {
                var avant = Regex.Match(texte[..m.Index], @"(\p{L}+)['’]?[^\p{L}]*$");
                var apres = Regex.Match(texte[(m.Index + m.Length)..], @"^[\s«»""“”*:,]*(\p{L}+)");
                if ((avant.Success && MotFrancais().IsMatch(avant.Groups[1].Value))
                    || (apres.Success && MotFrancais().IsMatch(apres.Groups[1].Value))) return true;
            }
            return false;
        }

        /// <summary>
        /// #95 v2 (🟠 2 d'Omar) : la phrase parle-t-elle d'ÉCRITURE (accent, tilde, syllabe, lettre, mot, s'écrit, manque,
        /// compte…) ? Petite famille FERMÉE de marqueurs : un mot courant en attente y est gardé.
        /// </summary>
        private const string MotsDEcriture = @"acentos?|tildes?|s[íi]labas?|letras?|palabras?|escrib\p{L}*|escrit[oa]s?|esdr[úu]julas?|llevan?|"
            + @"faltan?|accents?|syllabes?|lettres?|mots?|[ée]cri\p{L}*|manquen?t?|compte[sz]?|compter";

        [GeneratedRegex(@"(?<!\p{L})(?:" + MotsDEcriture + @")(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Ecriture();

        internal static bool ParleDEcriture(string phrase) =>
            Ecriture().IsMatch(Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " "));

        /// <summary>
        /// #127 : dans une phrase espagnole, le mot courant est-il LUI-MÊME regardé (« Mira sábado », « ¿Y sábado? », « la
        /// palabra sábado », « las sílabas de sábado ») ? « …una pregunta en español falta un signo » : non (le signe manque
        /// à la question, pas au mot).
        /// </summary>
        private static bool MotRegarde(string phrase, string juste, IReadOnlyList<(string Tape, string Juste, string Indice)> presents)
        {
            if (RegardeLeMot(phrase, juste) || CiteSeul(phrase, presents)) return true;
            var texte = Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
            return Regex.IsMatch(texte, $@"(?<!\p{{L}})(?:{MotsDEcriture})(?:\s+\p{{L}}+){{0,2}}[\s«»""“”*:,]+{Regex.Escape(juste)}(?!\p{{L}})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        /// <summary>
        /// #127 : la phrase est-elle SA phrase reprise corrigée (« [ES]El sábado vi una película.[/ES] » après « El sabado vi
        /// una pelicula. ») ? Formes justes remises comme il les avait tapées, au moins 3 mots, lue dans ce qu'il a écrit.
        /// </summary>
        private bool SaPhraseReprise(string phrase, IReadOnlyList<(string Tape, string Juste, string Indice)> presents)
        {
            var texte = Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
            foreach (var a in presents)
                if (!string.IsNullOrEmpty(a.Juste)) texte = MotEntier(a.Juste).Replace(texte, a.Tape);
            var saForme = Normal(texte);
            return saForme.Split(' ').Length >= 3
                && _textesEleve.Any(t => (" " + Normal(t) + " ").Contains(" " + saForme + " ", StringComparison.Ordinal));
        }

        /// <summary>
        /// #95 v2 : le mot montré juste après un verbe de regard / de réflexion (« Mira sábado », « Fíjate en sábado »,
        /// « Piensa en sábado », « Regarde bien sábado », « Que penses-tu de sábado ? », « Revisa año »).
        /// </summary>
        internal static bool RegardeLeMot(string phrase, string juste)
        {
            var texte = Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
            foreach (Match m in MotEntier(juste).Matches(texte))
                if (Regex.IsMatch(texte[..m.Index], @"(?<!\p{L})(?:mira|f[íi]jate(?:\s+(?:bien|en))?|piensa\s+en|revisa|regarde(?:\s+bien)?|"
                    + @"pense(?:s|z)?(?:-(?:tu|vous))?\s+(?:à|a|de)|attention\s+(?:à|a))[\s«»""“”*:,]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    return true;
            return false;
        }

        /// <summary>#95 v2 : la phrase ne contient que les formes justes et des liaisons (« ¿Y sábado? », « ¡Sábado! »).</summary>
        private static bool CiteSeul(string phrase, IReadOnlyList<(string Tape, string Juste, string Indice)> presents)
        {
            var texte = Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
            foreach (var a in presents)
                if (!string.IsNullOrEmpty(a.Juste)) texte = MotEntier(a.Juste).Replace(texte, " ");
            return Regex.Matches(texte, @"\p{L}+").All(m => m.Value.ToLowerInvariant() is "y" or "e" or "o" or "u" or "et" or "ou");
        }

        /// <summary>
        /// #95 KO lot 15 : la phrase où les AUTRES formes justes présentes sont remises comme il les avait tapées, pour
        /// reconnaître SA phrase corrigée de plusieurs mots (« Mi madre está cansada » ← « Mi madre esta cansado »).
        /// </summary>
        private static string SansLesAutres(string phrase, IEnumerable<(string Tape, string Juste, string Indice)> presents,
            (string Tape, string Juste, string Indice) g)
        {
            foreach (var a in presents)
                if (!string.Equals(a.Juste, g.Juste, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(a.Juste))
                    phrase = MotEntier(a.Juste).Replace(phrase, a.Tape);
            return phrase;
        }

        private static string Liste(List<string> tapes) =>
            string.Join(", ", tapes.Take(tapes.Count - 1).Select(t => $"« {t} »")) + $" et « {tapes[^1]} »";

        /// <summary>La forme juste remplacée par la forme tapée (majuscule initiale gardée).</summary>
        private string Substituer(string texte, IEnumerable<(string Tape, string Juste, string Indice)>? gardes = null)
        {
            foreach (var (tape, juste, _) in gardes ?? _gardes)
            {
                if (string.IsNullOrEmpty(juste)) continue;
                var mis = _remplacement.TryGetValue(juste, out var blanc) ? blanc : tape;
                texte = MotEntier(juste).Replace(texte, m =>
                {
                    Remplacements++;
                    return char.IsUpper(m.Value[0]) ? char.ToUpper(mis[0]) + mis[1..] : char.ToLower(mis[0]) + mis[1..];
                });
            }
            return texte;
        }

        private static bool Present(string texte, string juste) => MotEntier(juste).IsMatch(texte);

        /// <summary>Mots qui, juste AVANT la forme juste, en font la correction (« on écrit está », « c'est está », « → está »).</summary>
        private const string AvantLaCorrection =
            @"c['’]est|comme|como|on écrit|s['’]écrit|ça s['’]écrit|il faut écrire|on dit|se dit|se escribe|se dice|es con|→|->|"
            + @"(?:accent|acento|tilde|lettre|letra|signe|signo)\s+(?:\p{L}+\s+){0,3}";

        /// <summary>Mots qui, juste APRÈS la forme juste, en font la correction (« está avec un accent », « está con tilde »).</summary>
        private const string ApresLaCorrection =
            @"(?:\s+\p{L}+){0,2}\s+(?:avec|con|lleva|prend|necesita|a besoin d['’]un|sans|sin)\s+(?:\p{L}+\s+){0,2}(?:accent|acento|tilde)";

        /// <summary>
        /// v2 (CORRIGER d'Omar) : la forme juste est-elle utilisée comme CORRECTION du ✗ dans cette phrase ? Oui si elle est
        /// citée (« », " ", “ ”, * *), si la forme tapée est dans la même phrase (« estais → estáis »), ou si elle est collée à
        /// un mot de correction (« on écrit está », « c'est está », « está avec un accent »). Sinon c'est un mot de la
        /// conversation (« ¿Hablas español en casa? », « ¿Cómo está tu hermano? », « Esta frase está casi bien ») : il passe.
        /// </summary>
        internal static bool EnCorrection(string phrase, string tape, string juste, IReadOnlyList<string> textesEleve)
        {
            var texte = Regex.Replace(phrase, @"\[/?[A-ZÀ-Ü_]+[^\]]*\]", " ");
            var mot = Regex.Escape(juste);
            const RegexOptions o = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            // Le mot cité SEUL (« "estáis" ») est une correction ; une citation de plusieurs mots ne l'est que si c'est SA
            // phrase corrigée (« On écrit « Me llamo Adam » ») : « "el libro está en la mesa" » est un exemple, il passe.
            foreach (Match q in Regex.Matches(texte, @"[«""“*]\s*(?<c>[^«»""“”*\n]{1,80}?)\s*[»""”*]"))
            {
                var cite = q.Groups["c"].Value;
                if (!MotEntier(juste).IsMatch(cite)) continue;
                // #127 rouvert (accueil d'Adam « Comment dirais-tu « elle est en train de parler », en commençant par "está" ? ») :
                // le mot cité pour COMMENCER / CONSTRUIRE une nouvelle réponse n'est pas la correction de son ✗ ; la forme
                // tapée remise faisait dire au professeur de commencer par « esta ».
                if (Regex.IsMatch(cite, $@"^\W*{mot}\W*$", o))
                {
                    // CORRIGER Ismail : « Réécris ta phrase en commençant par « Está » » reste une correction (donne la réponse).
                    if (MotPourCommencer().IsMatch(texte[..q.Index]) && !VraieCorrection().IsMatch(texte)) continue;
                    return true;
                }
                var saForme = Normal(MotEntier(juste).Replace(cite, tape));
                if (saForme.Length > 0 && textesEleve.Any(t => Normal(t).Contains(saForme, StringComparison.Ordinal))) return true;
            }
            if (!string.Equals(tape, juste, StringComparison.OrdinalIgnoreCase) && MotEntier(tape).IsMatch(texte)) return true;
            // Audit 1105 (B1) : SA phrase reprise corrigée HORS citation (« ¿Tu madre está cansada siempre…? » après « Mi madre
            // es cansada hoy. ») : le mot d'avant + sa forme tapée + le mot d'après se lisent dans ce qu'il a écrit.
            foreach (Match m in MotEntier(juste).Matches(texte))
            {
                var avant = Regex.Match(texte[..m.Index], @"(\p{L}+)[^\p{L}]*$");
                var apres = Regex.Match(texte[(m.Index + m.Length)..], @"^[^\p{L}]*(\p{L}+)");
                if (!avant.Success || !apres.Success) continue;
                var saForme = " " + Normal($"{avant.Groups[1].Value} {tape} {apres.Groups[1].Value}") + " ";
                if (textesEleve.Any(t => (" " + Normal(t) + " ").Contains(saForme, StringComparison.Ordinal))) return true;
            }
            // « como » sans accent seulement (IgnoreCase ne confond pas o et ó) : « ¿Cómo está tu hermano? » passe.
            if (Regex.IsMatch(texte, $@"(?<!\p{{L}})(?:{AvantLaCorrection})\s*{mot}(?!\p{{L}})", o)) return true;
            return Regex.IsMatch(texte, $@"(?<!\p{{L}}){mot}(?!\p{{L}}){ApresLaCorrection}", o);
        }

        /// <summary>#127 rouvert : « en commençant par », « commence par », « empieza por/con », « empezando por » juste avant.</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:(?:en\s+)?commen[cç]\p{L}*\s+par|empie(?:z|c)\p{L}*\s+(?:por|con)|empezando\s+(?:por|con))\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex MotPourCommencer();

        /// <summary>CORRIGER Ismail #127 : la consigne reprend SA phrase (ta phrase, réécris, corrige, tu frase, reescribe, corrige).</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:ta\s+phrase|tu\s+frase|r[ée][ée]cri\p{L}*|reescrib\p{L}*|corrig\p{L}*)(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex VraieCorrection();

        /// <summary>Minuscules, sans ponctuation ni blancs en trop (comparaison d'une citation avec ce qu'il a écrit).</summary>
        private static string Normal(string s) =>
            Regex.Replace(Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " "), @"\s+", " ").Trim();

        private static Regex MotEntier(string mot) =>
            new($@"(?<!\p{{L}}){Regex.Escape(mot).Replace(@"\ ", @"\s+")}(?!\p{{L}})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Fins de phrase (indice juste après), hors guillemets « ».</summary>
        internal static IEnumerable<int> Fins(string texte)
        {
            var dansCitation = 0;
            for (var i = 0; i < texte.Length; i++)
            {
                var c = texte[i];
                if (c == '«') dansCitation++;
                else if (c == '»' && dansCitation > 0) dansCitation--;
                else if (c == '\n') yield return i + 1;
                else if (dansCitation == 0 && c is '.' or '!' or '?' or '…' && i + 1 < texte.Length && char.IsWhiteSpace(texte[i + 1]))
                    yield return i + 1;
            }
        }

    }
}
