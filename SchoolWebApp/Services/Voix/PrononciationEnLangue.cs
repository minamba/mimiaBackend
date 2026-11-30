using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services.Voix
{
    /// <summary>
    /// LA PRONONCIATION EN LANGUE ÉTRANGÈRE, JUGÉE AU SON — Min's, le 30/11/2026 (03 h 27) : « Quand le professeur demande à
    /// l'enfant de dire un mot en espagnol, ne pas le retranscrire à l'écrit, mais afficher un message « Bonne prononciation »
    /// ou « Mauvaise prononciation » avec le bruit du jeu […]. La transcription est tellement aléatoire qu'à l'écrit, même si
    /// l'enfant le dit bien, il peut être retranscrit n'importe comment. Donc il faut le faire au son, sans transcription. »
    ///
    /// LE MÊME JUGE QUE LES MOTS DU CP (<see cref="RegleVerificationSon.ConsigneMot"/>) : le modèle audio transcrit à L'AVEUGLE
    /// en alphabet phonétique ce qu'il entend (sans connaître le mot attendu ni avoir le droit de corriger), deux modèles texte
    /// donnent les prononciations de référence (en cache un jour), et le CODE compare. Seule différence : une courte phrase
    /// (« Tengo doce años ») est permise, d'où une petite tolérance (<see cref="Tolerance"/>) au lieu de l'égalité stricte.
    ///
    /// QUAND : le professeur d'une langue étrangère (espagnol, anglais hors primaire, allemand, italien) vient de demander de
    /// DIRE un mot ou une courte phrase donnée (« Répète : [ES]el coche[/ES] »). Ni le chinois ni l'arabe : leur transcription
    /// phonétique n'a jamais été mesurée. L'anglais du PRIMAIRE garde son propre système (liste fermée de mots vérifiés).
    /// Hors de ces moments, le micro fonctionne comme avant (dit au micro, jugé par le professeur : tâche 0310b).
    ///
    /// PORTÉE : GÉNÉRIQUE (cerveau commun des langues étrangères), pas un professeur en particulier.
    /// </summary>
    public static partial class PrononciationEnLangue
    {
        /// <summary>Le réglage d'Admin › Modes. Absent de la base : allumé.</summary>
        public const string Reglage = "VERIFICATION_PRONONCIATION_LANGUES";

        public const bool ActifParDefaut = true;

        private const int OctetsParSeconde = 24000 * 2;

        /// <summary>Une courte phrase : au-delà de 8 secondes, le son n'est de toute façon pas gardé.</summary>
        private const int OctetsMax = OctetsParSeconde * 8;

        private const int OctetsMin = OctetsParSeconde / 4;

        /// <summary>Ce que le micro a écrit : au-delà, l'élève a dit autre chose qu'une courte phrase.</summary>
        private const int TexteMax = 60;

        private const int MotsMax = 6;
        private const int LettresMax = 40;

        /// <summary>La fin du message du professeur : c'est là qu'est la demande.</summary>
        private const int ParoleMax = 300;

        private static readonly Dictionary<string, (string Nom, string Francais)> Langues = new(StringComparer.OrdinalIgnoreCase)
        {
            ["es"] = ("Spanish", "espagnol"),
            ["en"] = ("English", "anglais"),
            ["de"] = ("German", "allemand"),
            ["it"] = ("Italian", "italien"),
        };

        /// <summary>
        /// La langue jugée au son pour ce cours : le code de la langue du professeur (<c>PromptsPedagogiques.LangueDe</c>),
        /// s'il fait partie des langues mesurables. Null : pas concerné.
        /// </summary>
        public static string? LangueDuCours(string? codeLangueDuProfesseur) =>
            codeLangueDuProfesseur is not null && Langues.ContainsKey(codeLangueDuProfesseur) ? codeLangueDuProfesseur.ToLowerInvariant() : null;

        /// <summary>Ce tour peut-il être une courte phrase dite, à sa durée et à ce qu'en a écrit le micro ?</summary>
        public static bool TourCourt(int octets, string? texte) =>
            octets >= OctetsMin && octets <= OctetsMax && (texte?.Trim().Length ?? 0) <= TexteMax;

        /// <summary>
        /// L'ORDRE DE DIRE, en français ou dans la langue du cours. « Dis-moi » n'en est pas un (il appelle une réponse libre).
        /// </summary>
        [GeneratedRegex(@"\b(?:répète|répètes|repete|répéter|repeter|répétez|redis|redire|dis(?![- ]moi)|dire|prononce|prononcer|prononcez|à\s+toi|a\s+toi|à\s+ton\s+tour|a\s+ton\s+tour|essaie|essaye"
            + @"|repeat|say|pronounce|your\s+turn|repite|repítelo|repitelo|pronuncia|dilo|ripeti|ripetilo|wiederhole|sprich\s+nach|sag)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex OrdreDeDire();

        /// <summary>« Dis-le en espagnol », « comment on dit… », « ça veut dire quoi ? » : une traduction ou un sens, pas une prononciation.</summary>
        [GeneratedRegex(@"\ben\s+(?:espagnol|anglais|allemand|italien|français|francais)\b|\bcomment\s+(?:on\s+dit|dit[- ]on|tu\s+dis|se\s+dit)\b|\bveut\s+dire\s*(?:quoi)?\s*\?|\bsignifie\b[^.!]*\?|\btradu\w*|\bqu.as-tu\s+entendu\b|\bqu.est-ce\s+que\s+tu\s+(?:as\s+)?entend",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex PasUnePrononciation();

        [GeneratedRegex(@"\[(?<b>ES|EN|DE|IT)\](?<texte>.*?)\[/\k<b>\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
        private static partial Regex BaliseDeLangue();

        [GeneratedRegex(@"\[ARDOISE\](?<texte>.*?)\[/ARDOISE\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
        private static partial Regex Ardoise();

        [GeneratedRegex(@"(?:«\s*|“)(?<texte>[^«»“”\n]{1,50}?)\s*(?:»|”)")]
        private static partial Regex Guillemets();

        [GeneratedRegex(@"\[/?[A-Z_]+\]")]
        private static partial Regex Balise();

        [GeneratedRegex(@"[^\p{L}' ’-]")]
        private static partial Regex HorsLettres();

        [GeneratedRegex(@"\s+")]
        private static partial Regex Espaces();

        /// <summary>
        /// Le mot ou la courte phrase à dire, lu dans le dernier message du professeur, SANS AUCUN APPEL. Null : pas une
        /// demande de prononciation (aucun ordre, une traduction, une question de sens, rien à dire de précis, trop long).
        ///
        /// La cible est, après le DERNIER ordre de dire : la balise de la langue du cours, sinon le tableau, sinon les
        /// guillemets ; à défaut, la dernière balise de la langue (puis le tableau) AVANT l'ordre (« [ES]el coche[/ES]. À toi ! »).
        /// </summary>
        public static string? CibleADire(string? parole, string langue)
        {
            if (string.IsNullOrWhiteSpace(parole) || LangueDuCours(langue) is null) return null;

            var debut = Math.Max(0, parole.Length - ParoleMax);
            var fin = parole[debut..];
            var finSansBalises = Balise().Replace(fin, " ");

            var ordres = OrdreDeDire().Matches(finSansBalises);
            if (ordres.Count == 0) return null;
            if (PasUnePrononciation().IsMatch(finSansBalises)) return null;

            // L'ordre retrouvé dans le texte balisé : la cible se cherche autour de lui.
            var ordre = OrdreDeDire().Matches(fin).LastOrDefault();
            if (ordre is null) return null;

            var etiquette = langue.ToUpperInvariant();
            var apres = fin[ordre.Index..];

            var cible = BaliseDeLangue().Matches(apres).FirstOrDefault(m => m.Groups["b"].Value.Equals(etiquette, StringComparison.OrdinalIgnoreCase))?.Groups["texte"].Value;
            cible ??=Ardoise().Match(apres) is { Success: true } auTableau ? auTableau.Groups["texte"].Value : null;
            cible ??= Guillemets().Match(apres) is { Success: true } citee ? citee.Groups["texte"].Value : null;
            var avant = parole[..(debut + ordre.Index)];
            cible ??= BaliseDeLangue().Matches(avant)
                .LastOrDefault(m => m.Groups["b"].Value.Equals(etiquette, StringComparison.OrdinalIgnoreCase))?.Groups["texte"].Value;
            cible ??= Ardoise().Matches(avant).LastOrDefault()?.Groups["texte"].Value;

            return Propre(cible);
        }

        /// <summary>Le texte à dire, sans ponctuation ni balise ; null s'il est vide ou trop long pour une « courte phrase ».</summary>
        public static string? Propre(string? cible)
        {
            if (string.IsNullOrWhiteSpace(cible)) return null;

            var texte = Espaces().Replace(HorsLettres().Replace(Balise().Replace(cible, " "), " "), " ").Trim(' ', '-', '\'', '’');
            if (texte.Length == 0) return null;

            var mots = texte.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var lettres = texte.Count(char.IsLetter);
            return mots.Length <= MotsMax && lettres is > 0 and <= LettresMax ? texte : null;
        }

        /// <summary>L'oreille, à l'aveugle : elle ne sait pas ce qui était demandé, et n'a pas le droit de corriger.</summary>
        public static string ConsigneEcoute(string langue)
        {
            var nom = Langues[langue].Nom;
            return $"You hear a French pupil (aged 6 to 17) learning {nom}, saying a short {nom} word or phrase aloud. Learners often get sounds wrong, so the result may not be correct {nom}: "
                + "transcribe EXACTLY the sounds you hear in IPA, sound by sound, without correcting them towards any known word or phrase. If nothing intelligible is said, give an empty string. "
                + "Reply with strict JSON on one line: {\"ipa\":\"<ipa>\"}";
        }

        /// <summary>Les prononciations de référence, variantes régionales comprises (Espagne et Amérique latine…).</summary>
        public static string ConsigneReference(string langue)
        {
            var nom = Langues[langue].Nom;
            return $"Give every standard pronunciation of this {nom} word or short phrase in IPA, as said in connected speech, including common regional variants (no stress marks, no syllable dots). "
                + "Reply with strict JSON on one line: {\"ipa\":[\"<variant 1>\",\"<variant 2>\"]}";
        }

        /// <summary>
        /// LA TOLÉRANCE : zéro son d'écart pour un mot court, un pour un mot ou une phrase moyenne, deux pour une phrase plus
        /// longue. Le juge refuse déjà trop (voix d'enfants, micro) : une phrase entière à l'identique serait presque
        /// toujours refusée.
        /// </summary>
        public static int Tolerance(int longueurReference) => longueurReference <= 5 ? 0 : longueurReference <= 11 ? 1 : 2;

        /// <summary>Lit la transcription de l'oreille et la compare aux références normalisées.</summary>
        public static VerdictSon Juger(string? reponse, string cible, IReadOnlySet<string> references, string langue)
        {
            var ipa = Normaliser(LireChaine(reponse, "ipa"), langue);
            var juste = ipa.Length > 0 && references.Any(r => Distance(r, ipa) <= Tolerance(r.Length));
            return new VerdictSon(cible, juste || ipa.Length == 0 ? string.Empty : $"/{ipa}/", juste);
        }

        /// <summary>Les références lues dans la réponse d'un modèle texte ; vide si illisible.</summary>
        public static IReadOnlySet<string> LireReferences(string? reponse, string langue)
        {
            var sortie = new HashSet<string>(StringComparer.Ordinal);
            var racine = Json(reponse);
            if (racine is null || !racine.Value.TryGetProperty("ipa", out var ipa)) return sortie;

            var valeurs = ipa.ValueKind switch
            {
                JsonValueKind.Array => ipa.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString() ?? string.Empty),
                JsonValueKind.String => [ipa.GetString() ?? string.Empty],
                _ => [],
            };

            foreach (var v in valeurs)
            {
                var propre = Normaliser(v, langue);
                if (propre.Length > 0) sortie.Add(propre);
            }

            return sortie;
        }

        /// <summary>
        /// CE QU'UN APPRENANT PEUT FAIRE VARIER SANS MAL PRONONCER est confondu : accent tonique, longueur, ouverture des
        /// voyelles, les « r », les allophones de l'espagnol (b/β, d/ð, g/ɣ), le seseo (θ/s) et le yeísmo (ʎ/ʝ/j), les
        /// consonnes doubles de l'italien, ich/ach en allemand. Pour l'anglais : la même normalisation que le primaire.
        /// </summary>
        public static string Normaliser(string? ipa, string langue)
        {
            if (string.IsNullOrWhiteSpace(ipa)) return string.Empty;
            if (string.Equals(langue, "en", StringComparison.OrdinalIgnoreCase)) return RegleVerificationSon.NormaliserIpaAnglaise(ipa);

            var texte = ipa.Normalize(NormalizationForm.FormC).ToLowerInvariant()
                .Replace("tʃ", "C").Replace("ʧ", "C").Replace("dʒ", "J").Replace("ʤ", "J").Replace("ts", "Z").Replace("ʦ", "Z").Replace("dz", "D")
                .Replace("ç", "x"); // avant la décomposition, qui en ferait un « c »

            var sortie = new StringBuilder(texte.Length);
            foreach (var c in texte.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpaceSeparator
                    or UnicodeCategory.OtherPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation
                    or UnicodeCategory.ClosePunctuation or UnicodeCategory.ModifierLetter or UnicodeCategory.ModifierSymbol) continue;

                char? forme = c switch
                {
                    'β' => 'b',
                    'ð' => 'd',
                    'ɣ' or 'ɡ' => 'g',
                    'ɾ' or 'r' or 'ʁ' or 'ʀ' or 'ɹ' => 'r',
                    'ɐ' or 'ɑ' or 'æ' or 'ʌ' => 'a',
                    'ɛ' or 'ə' or 'ɘ' => 'e',
                    'ɔ' => 'o',
                    'ɪ' => 'i',
                    'ʊ' => 'u',
                    'ʏ' => 'y',
                    'œ' => 'ø',
                    'θ' or 'z' => 's',
                    'ʎ' or 'ʝ' or 'ɟ' => 'j',
                    'ŋ' => 'n', // « tengo » [teŋgo] ; le « ñ » (ɲ) reste distinct : « años » n'est pas « anos »
                    'ç' or 'χ' => 'x',
                    'w' => 'u',
                    'ˈ' or 'ˌ' or 'ː' or 'ˑ' or '.' or '/' or '[' or ']' or '-' or '‿' or '(' or ')' => null,
                    _ => c,
                };

                if (forme is not { } f) continue;

                // Les consonnes doubles (italien « macchina », « gatto ») se disent comme une seule, pour ce juge.
                if (sortie.Length > 0 && sortie[^1] == f && !"aeiouyø".Contains(f)) continue;
                sortie.Append(f);
            }

            return sortie.ToString();
        }

        /// <summary>La distance d'édition entre deux suites de sons (insertion, suppression, remplacement).</summary>
        public static int Distance(string a, string b)
        {
            var precedente = new int[b.Length + 1];
            var courante = new int[b.Length + 1];
            for (var j = 0; j <= b.Length; j += 1) precedente[j] = j;

            for (var i = 1; i <= a.Length; i += 1)
            {
                courante[0] = i;
                for (var j = 1; j <= b.Length; j += 1)
                {
                    var cout = a[i - 1] == b[j - 1] ? 0 : 1;
                    courante[j] = Math.Min(Math.Min(courante[j - 1] + 1, precedente[j] + 1), precedente[j - 1] + cout);
                }

                (precedente, courante) = (courante, precedente);
            }

            return precedente[b.Length];
        }

        /// <summary>
        /// Ce qui s'écrit dans le message de l'élève, à la place de ce que le micro a compris : jamais la transcription
        /// brute. L'écran le reconnaît (<c>estPrononciationEnLangue</c>, VerdictSon.js) et n'affiche que le verdict.
        /// </summary>
        public static string TexteDeLEleve(VerdictSon verdict) =>
            verdict.Juste ? $"J'ai prononcé « {verdict.Attendu} »." : $"J'ai essayé de prononcer « {verdict.Attendu} ».";

        /// <summary>Le fait donné au professeur pour ce tour (jamais persisté).</summary>
        public static string FaitPourLeProfesseur(VerdictSon verdict, string langue)
        {
            var etiquette = langue.ToUpperInvariant();
            var francais = Langues.TryGetValue(langue, out var l) ? l.Francais : "la langue";

            return verdict.Juste
                ? $"[Fait pour ce tour, qui l'emporte sur le rappel précédent : un outil a écouté la voix de l'élève : il a bien prononcé « {verdict.Attendu} » en {francais}, ce que tu lui as demandé de dire. "
                  + "Son écran affiche déjà « Bonne prononciation » : félicite-le en une phrase, ne le lui fais PAS redire, et passe à la suite. Ne juge pas l'orthographe : il a parlé, il n'a rien écrit. Ne parle jamais de cet outil à l'élève.]"
                : $"[Fait pour ce tour, qui l'emporte sur le rappel précédent : un outil a écouté la voix de l'élève : sa prononciation de « {verdict.Attendu} » n'était pas encore juste"
                  + (string.IsNullOrEmpty(verdict.Entendu) ? " (rien de clair entendu)" : $" (entendu : {verdict.Entendu})") + ". "
                  + $"Son écran affiche « Mauvaise prononciation ». Ne le gronde pas et ne parle pas d'orthographe : redis le mot toi-même dans sa balise ([{etiquette}]{verdict.Attendu}[/{etiquette}]) et fais-le réessayer, avec encouragement. "
                  + "S'il vient déjà de réessayer deux fois, encourage-le et passe à la suite. Ne parle jamais de cet outil à l'élève.]";
        }

        private static string LireChaine(string? reponse, string propriete)
        {
            var racine = Json(reponse);
            return racine is { } r && r.TryGetProperty(propriete, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        }

        private static JsonElement? Json(string? reponse)
        {
            if (string.IsNullOrWhiteSpace(reponse)) return null;

            var debut = reponse.IndexOf('{');
            var fin = reponse.LastIndexOf('}');
            if (debut < 0 || fin <= debut) return null;

            try
            {
                using var document = JsonDocument.Parse(reponse[debut..(fin + 1)]);
                return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
