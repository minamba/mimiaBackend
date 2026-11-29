using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// RECOPIER UNE PHRASE DU TABLEAU, JUGÉ PAR LE CODE — Minsu, le 29/11/2026, signalement #88 (Adam, CE1, Français,
    /// « copie ») : le tableau montrait « Le chat dort. », l'élève a recopié « le chat dort » (sans majuscule ni point)
    /// et Adrien a répondu « Bien lu et bien copié : « Le chat dort. » ! ». Le modèle relit la phrase juste et ne voit
    /// pas la différence de majuscule ni de ponctuation. Le code, lui, compare lettre pour lettre.
    /// Portée GÉNÉRIQUE : tout professeur qui fait recopier une phrase (français, langues, CP au lycée).
    ///
    /// Ce qui est lu, et seulement ça :
    /// <list type="bullet">
    /// <item>un des derniers messages du professeur qui contient le verbe « copier / recopier » ET la phrase modèle, au
    /// tableau ([ARDOISE]) ou entre guillemets ;</item>
    /// <item>pas de consigne de transformation (pluriel, temps, « en corrigeant », dictée…) dans ce message ni après :
    /// la phrase attendue n'est alors plus celle du tableau ;</item>
    /// <item>un message de l'élève qui RESSEMBLE à la phrase modèle (même texte à 25 % près, sans majuscules, accents
    /// ni ponctuation). Sinon l'élève fait autre chose (question, « j'ai fini », réponse ailleurs) : pas de verdict.</item>
    /// </list>
    /// Verdict : JUSTE seulement si la copie est identique (espaces mis à part : « dort . » = « dort. ») ; sinon FAUX
    /// avec la liste des écarts (majuscule, ponctuation finale ou intérieure, mot, accent, mot manquant ou en trop).
    /// Tout le reste : null, et le professeur juge seul comme avant.
    /// </summary>
    public static partial class CopieAuTableau
    {
        public sealed record Verdict(bool Juste, string Modele, string Copie, IReadOnlyList<string> Ecarts);

        private const int MessagesRemontes = 3;
        private const int LongueurMaxModele = 200;

        [GeneratedRegex(@"\[ARDOISE\](?<c>.*?)\[/ARDOISE\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
        private static partial Regex Ardoise();

        [GeneratedRegex(@"«\s*(?<c>[^«»]+?)\s*»|""(?<c>[^""]+)""|“(?<c>[^“”]+)”")]
        private static partial Regex Guillemets();

        // Sur le texte sans accents, en minuscules.
        [GeneratedRegex(@"\b(?:re)?copi(?:e|es|er|ez|ons)\b")]
        private static partial Regex VerbeCopier();

        // La phrase à écrire n'est plus celle du tableau (transformation, dictée, traduction). Lu sur le message de la
        // consigne ET sur les messages plus récents (une nouvelle consigne a pu remplacer la copie).
        [GeneratedRegex(@"\b(?:au pluriel|au singulier|au feminin|au masculin|au passe|au futur|a l'imparfait|au present|transform\w*|remplac\w*|conjug\w*|dict\w*|tradui\w*|en anglais|en arabe|en espagnol|en allemand)\b")]
        private static partial Regex Transformation();

        // Seulement dans le message de la consigne : « recopie en corrigeant les erreurs », « complète la phrase »,
        // « change le verbe ». Pas dans une relance (« il y a une petite erreur, corrige ta copie »).
        // KO retest Adam (29/11, « Le chien court vite. ») : « écris-la complètement », « sans rien changer », « la phrase
        // que j'ai choisie », « le point d'interrogation » coupaient le juge. Seuls les ordres comptent : « complète la… »,
        // « change le… » (pas après « sans » / « ne »), « choisis », « forme négative / interrogative ».
        [GeneratedRegex(@"\b(?:en corrigeant|corrige(?:r|z)? (?:la|les|cette|ces) (?:phrases?|erreurs|fautes)|(?:les|ses|des) (?:erreurs|fautes) (?:de|dans) (?:la|cette) phrase"
            + @"|complete(?:s|z|r)? (?:la|le|les|l'|cette|ces|chaque|avec|par|ta|ton|tes)|(?<!sans |sans rien |ne )change(?:s|z|r|ant)? (?:le|la|les|l'|un|une|ce|cette|ces|chaque|de|d'|ta|ton|tes)|negati(?:ve|f|on)\w*|interrogati(?:ve|f)\w*"
            // v2 (Ismail, 29/11) : exercices à choix ou de ponctuation, la phrase du tableau n'est pas la réponse.
            + @"|ponctue|ponctuez|ponctuer|ajout\w* (?:la |de la )?ponctuation|(?:avec|copi\w*|ecri\w*) (?:la|le|les) (?:bonnes? reponses?|bons? mots?|bonnes? formes?)|choisi(?:s|ssez|r)|choix|entour\w*)\b")]
        private static partial Regex TransformationDeLaConsigne();

        // Mot (lettres, chiffres, apostrophe ou trait d'union intérieurs) ou signe de ponctuation.
        [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+(?:['\-][\p{L}\p{M}\p{N}]+)*|\.{3}|[.,;:!?…]")]
        private static partial Regex Jeton();

        public static Verdict? Juger(IEnumerable<string?> messagesDuProfesseur, string? messageDeLEleve)
        {
            if (string.IsNullOrWhiteSpace(messageDeLEleve)) return null;
            var copie = Nettoyer(messageDeLEleve);
            if (copie.Length == 0 || copie.Length > LongueurMaxModele + 40) return null;
            var copieLache = Lache(copie);
            if (copieLache.Length < 2) return null;

            var messages = messagesDuProfesseur.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!)
                .TakeLast(MessagesRemontes).Reverse().ToList();
            // Du plus récent au plus ancien : le premier message qui donne la consigne de copie (verbe + phrase modèle
            // qui ressemble à la copie) décide. Une relance (« il manque une lettre à « dor » », « regarde bien « Le chat
            // dort. » ») est traversée ; une nouvelle consigne de transformation arrête tout.
            foreach (var message in messages)
            {
                var sansAccents = SansAccents(message).ToLowerInvariant();
                var consigne = SansGuillemetsNiArdoise(sansAccents);
                if (VerbeCopier().IsMatch(consigne)) consigne = SansPhrasesDeCloture(consigne);
                if (Transformation().IsMatch(consigne)) return null;
                if (!VerbeCopier().IsMatch(sansAccents)) continue;
                // v2 (Ismail, 29/11) : plusieurs propositions qui ressemblent à la copie (« « vert » ou « verre » »), ou
                // une phrase à trous / à choix (« ( », « / », « ___ », « … » au milieu) : pas de verdict.
                var proches = Candidats(message).Where(c => Ressemble(Lache(c.Modele), copieLache)).ToList();
                if (proches.Count == 0) continue;
                if (proches.Any(c => c.ATrousOuAChoix) || proches.Select(c => c.Modele).Distinct().Count() > 1) return null;
                return TransformationDeLaConsigne().IsMatch(consigne) ? null : Comparer(proches[0].Modele, copie);
            }
            return null;
        }

        public static string Fait(Verdict v) => v.Juste
            ? $"[Vérifié par l'application : l'élève devait recopier « {v.Modele} ». Il a écrit « {v.Copie} » : la copie est "
              + "JUSTE, lettre pour lettre, avec les majuscules et la ponctuation. Ta réponse COMMENCE par « Oui ».]"
            : $"[Vérifié par l'application : l'élève devait recopier « {v.Modele} ». Il a écrit « {v.Copie} » : la copie "
              + "n'est PAS juste. Écarts : " + string.Join(" ; ", v.Ecarts) + ". Recopier, c'est aussi la majuscule, "
              + "la ponctuation et chaque lettre. Ne dis surtout pas « bien copié », ne le félicite pas pour cette copie et "
              + "ne réécris pas la phrase corrigée à sa place : fais-lui remarquer ces écarts (où regarder : le début, la "
              + "fin, le mot), puis demande-lui de corriger sa copie lui-même.]";

        public static string? Fait(IEnumerable<string?> messagesDuProfesseur, string? messageDeLEleve) =>
            Juger(messagesDuProfesseur, messageDeLEleve) is { } v ? Fait(v) : null;

        // ------------------------------------------------------------------------------------------------------------

        private static IEnumerable<(string Modele, bool ATrousOuAChoix)> Candidats(string message)
        {
            message = message.Normalize(NormalizationForm.FormC);
            foreach (Match a in Ardoise().Matches(message))
            {
                foreach (var ligne in a.Groups["c"].Value.Split('\n'))
                {
                    var l = Nettoyer(ligne);
                    if (l.Length > 0 && l.Length <= LongueurMaxModele) yield return (l, ATrousOuAChoix(ligne));
                }
            }
            foreach (Match g in Guillemets().Matches(message))
            {
                var l = Nettoyer(g.Groups["c"].Value);
                if (l.Length > 0 && l.Length <= LongueurMaxModele) yield return (l, ATrousOuAChoix(g.Groups["c"].Value));
            }
        }

        /// <summary>v2 : « Le chat (et/est) noir. », « Le chat ___ sur le lit. », « Le chat … sur le lit. » (lu AVANT
        /// Nettoyer, qui retire les « _ »). Des points de suspension en FIN de phrase restent une ponctuation à recopier.</summary>
        private static bool ATrousOuAChoix(string brut) =>
            brut.Contains('(') || brut.Contains('/') || Regex.IsMatch(brut, @"_{2,}|(?:…|\.{2,})\s*[\p{L}\p{N}]");

        // KO retest v5 (Ismail, 29/11, message EXACT d'Adam) : « D'accord, on laisse cette dictée de côté. [ARDOISE]Le
        // chien court vite.[/ARDOISE] Recopie cette phrase… » : « dictée » (dict\w*) coupait le juge. Les phrases AVANT
        // celle du verbe copier ne comptent plus si elles clôturent l'activité d'avant (« on laisse… de côté », « fini »,
        // « bravo »…) sans donner d'ordre de transformation (« au pluriel », « transforme », « en anglais »…).
        [GeneratedRegex(@"\b(?:laiss\w*|de cote|fini\w*|termin\w*|arret\w*|passons|on passe|bravo|bien joue|super|c'est (?:bon|tout))\b")]
        private static partial Regex Cloture();

        [GeneratedRegex(@"\b(?:au pluriel|au singulier|au feminin|au masculin|au passe|au futur|a l'imparfait|au present|transform\w*|en anglais|en arabe|en espagnol|en allemand|met\w* (?:la|cette|les|ces) phrases?)\b")]
        private static partial Regex OrdreExplicite();

        [GeneratedRegex(@"(?<=[.!?…:])\s+|\n+")]
        private static partial Regex FinDePhrase();

        /// <summary>Retire les phrases de clôture placées AVANT la phrase qui contient le verbe copier. La phrase du verbe
        /// et les suivantes sont toujours lues en entier.</summary>
        private static string SansPhrasesDeCloture(string consigne)
        {
            var phrases = FinDePhrase().Split(consigne);
            var iCopie = Array.FindIndex(phrases, p => VerbeCopier().IsMatch(p));
            if (iCopie <= 0) return consigne;
            return string.Join(" ", phrases.Where((p, i) => i >= iCopie || !Cloture().IsMatch(p) || OrdreExplicite().IsMatch(p)));
        }

        private static string SansGuillemetsNiArdoise(string texte) =>
            Guillemets().Replace(Ardoise().Replace(texte, " "), " ");

        /// <summary>Retire la mise en forme (gras, puces, titres) et les guillemets d'encadrement ; ’ → '.</summary>
        private static string Nettoyer(string texte)
        {
            var t = texte.Normalize(NormalizationForm.FormC).Replace('’', '\'').Replace('‘', '\'').Replace(' ', ' ').Replace(' ', ' ');
            t = Regex.Replace(t, @"[*_#`]", "");
            t = Regex.Replace(t, @"^\s*[-•·]\s+", "");
            t = Regex.Replace(t, @"\s+", " ").Trim();
            t = t.Trim('«', '»', '"', '“', '”', ' ');
            return t;
        }

        /// <summary>Minuscules, sans accents, lettres et chiffres seulement, un espace entre les mots.</summary>
        private static string Lache(string texte) =>
            Regex.Replace(Regex.Replace(SansLigatures(SansAccents(texte).ToLowerInvariant()), @"[^\p{L}\p{N}]+", " "), @"\s+", " ").Trim();

        private static bool Ressemble(string modele, string copie)
        {
            if (modele.Length < 2) return false;
            if (modele == copie) return true;
            var tolerance = Math.Max(2, modele.Length / 4);
            return Math.Abs(modele.Length - copie.Length) <= tolerance && Distance(modele, copie) <= tolerance;
        }

        private static Verdict? Comparer(string modele, string copie)
        {
            static bool EstPonct(string j) => j.Length == 1 && ".,;:!?…".Contains(j[0]);
            static string Jet(string j) => j == "..." ? "…" : j;
            var m = Jeton().Matches(modele).Select(x => Jet(x.Value)).ToList();
            var c = Jeton().Matches(copie).Select(x => Jet(x.Value)).ToList();
            // Un mot ou une phrase sans ponctuation finale au tableau : la ponctuation finale de l'élève n'est pas jugée
            // (v2 : « ! », « ? », « … » comme « . »).
            if (m.Count > 0 && !EstPonct(m[^1]) && c.Count > 0 && c[^1] is "." or "!" or "?" or "…") c.RemoveAt(c.Count - 1);
            // v3 : une PHRASE (2 mots ou plus) au tableau sans majuscule au début n'est jamais un modèle à recopier tel
            // quel (« mets les majuscules et le point : « le chat dort » ») : pas de verdict, le professeur juge seul,
            // comme avant #88 (sinon une copie identique au modèle fautif serait validée JUSTE).
            var motsDuModele = m.Where(j => !EstPonct(j)).ToList();
            if (motsDuModele.Count >= 2 && char.IsLower(motsDuModele[0][0])) return null;
            if (m.Select(Canon).SequenceEqual(c.Select(Canon), StringComparer.Ordinal))
                return new Verdict(true, modele, copie, []);

            var ecarts = new List<string>();
            var motsM = m.Where(j => !EstPonct(j)).ToList();
            var motsC = c.Where(j => !EstPonct(j)).ToList();

            // Ponctuation finale.
            var finM = m.Count > 0 && EstPonct(m[^1]) ? m[^1] : null;
            var finC = c.Count > 0 && EstPonct(c[^1]) ? c[^1] : null;
            if (finM is not null && finC is null) ecarts.Add($"il manque {NomPonct(finM)} à la fin de la phrase");
            else if (finM is not null && finC != finM) ecarts.Add($"à la fin, « {finC} » au lieu de « {finM} » ({NomPonct(finM)})");
            else if (finM is null && finC is not null && finC != ".") ecarts.Add($"« {finC} » en trop à la fin");

            // Ponctuation intérieure (virgules, deux-points…), comptée par signe.
            var interieurM = m.Take(finM is null ? m.Count : m.Count - 1).Where(EstPonct).ToList();
            var interieurC = c.Take(finC is null ? c.Count : c.Count - 1).Where(EstPonct).ToList();
            foreach (var signe in interieurM.Concat(interieurC).Distinct())
            {
                var nm = interieurM.Count(s => s == signe);
                var nc = interieurC.Count(s => s == signe);
                if (nc < nm) ecarts.Add($"il manque {(nm - nc == 1 ? NomPonct(signe) : $"{nm - nc} × « {signe} »")} dans la phrase");
                else if (nc > nm) ecarts.Add($"« {signe} » en trop dans la phrase");
            }

            // Mots, alignés sans tenir compte des majuscules ni des accents.
            var dejaUnMotDuModele = false;
            foreach (var (mm, mc) in Aligner(motsM, motsC))
            {
                var premier = mm is not null && !dejaUnMotDuModele;
                if (mm is not null) dejaUnMotDuModele = true;
                if (mm is not null && mc is null) ecarts.Add($"il manque le mot « {mm} »");
                else if (mm is null && mc is not null) ecarts.Add($"le mot « {mc} » est en trop");
                else if (Canon(mm!) != Canon(mc!))
                {
                    if (string.Equals(mm, mc, StringComparison.OrdinalIgnoreCase))
                    {
                        if (char.IsUpper(mm![0]) && !char.IsUpper(mc![0]))
                            ecarts.Add(premier
                                ? $"il manque la majuscule au début de la phrase (« {mc} » au lieu de « {mm} »)"
                                : $"il manque la majuscule à « {mm} » (« {mc} »)");
                        else ecarts.Add($"« {mc} » au lieu de « {mm} » (majuscule)");
                    }
                    else if (string.Equals(SansAccents(mm!), SansAccents(mc!), StringComparison.OrdinalIgnoreCase))
                        ecarts.Add($"« {mc} » au lieu de « {mm} » (accent)");
                    else ecarts.Add($"« {mc} » au lieu de « {mm} »");
                }
            }

            // Filet : jetons différents sans écart nommé (ne devrait pas arriver).
            if (ecarts.Count == 0) ecarts.Add("la copie n'est pas exactement la même que la phrase du tableau");
            return new Verdict(false, modele, copie, ecarts);
        }

        private static string NomPonct(string signe) => signe switch
        {
            "." => "le point",
            "!" => "le point d'exclamation",
            "?" => "le point d'interrogation",
            "…" => "les points de suspension",
            "," => "une virgule",
            ";" => "le point-virgule",
            ":" => "les deux-points",
            _ => $"« {signe} »",
        };

        /// <summary>
        /// Alignement des mots (plus longue sous-suite commune sur la forme lâche) ; entre deux mots communs, les mots
        /// restants sont appariés un à un (mot changé), le surplus est manquant ou en trop.
        /// </summary>
        private static List<(string? M, string? C)> Aligner(List<string> m, List<string> c)
        {
            string Cle(string s) => SansAccents(s).ToLowerInvariant();
            var lcs = new int[m.Count + 1, c.Count + 1];
            for (var i = m.Count - 1; i >= 0; i--)
                for (var j = c.Count - 1; j >= 0; j--)
                    lcs[i, j] = Cle(m[i]) == Cle(c[j]) ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);

            var paires = new List<(string?, string?)>();
            var resteM = new List<string>();
            var resteC = new List<string>();
            void Vider()
            {
                var n = Math.Min(resteM.Count, resteC.Count);
                for (var k = 0; k < n; k++) paires.Add((resteM[k], resteC[k]));
                for (var k = n; k < resteM.Count; k++) paires.Add((resteM[k], null));
                for (var k = n; k < resteC.Count; k++) paires.Add((null, resteC[k]));
                resteM.Clear();
                resteC.Clear();
            }
            int a = 0, b = 0;
            while (a < m.Count && b < c.Count)
            {
                if (Cle(m[a]) == Cle(c[b])) { Vider(); paires.Add((m[a], c[b])); a++; b++; }
                else if (lcs[a + 1, b] >= lcs[a, b + 1]) resteM.Add(m[a++]);
                else resteC.Add(c[b++]);
            }
            while (a < m.Count) resteM.Add(m[a++]);
            while (b < c.Count) resteC.Add(c[b++]);
            Vider();
            return paires;
        }

        private static int Distance(string a, string b)
        {
            var d = new int[b.Length + 1];
            for (var j = 0; j <= b.Length; j++) d[j] = j;
            for (var i = 1; i <= a.Length; i++)
            {
                var prec = d[0];
                d[0] = i;
                for (var j = 1; j <= b.Length; j++)
                {
                    var tmp = d[j];
                    d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prec + (a[i - 1] == b[j - 1] ? 0 : 1));
                    prec = tmp;
                }
            }
            return d[b.Length];
        }

        private static string SansLigatures(string texte) =>
            texte.Replace("œ", "oe").Replace("Œ", "Oe").Replace("æ", "ae").Replace("Æ", "Ae");

        /// <summary>Forme de comparaison (v2, Ismail) : « coeur » = « cœur », et une MAJUSCULE sans accent vaut la
        /// majuscule accentuée (« Ecole » = « École », « A » = « À » : un clavier de PC ne les tape pas). Les minuscules
        /// gardent leurs accents.</summary>
        private static string Canon(string jeton)
        {
            var sb = new StringBuilder(jeton.Length);
            foreach (var ch in SansLigatures(jeton.Normalize(NormalizationForm.FormC)))
                sb.Append(char.IsUpper(ch) ? SansAccents(ch.ToString()) : ch.ToString());
            return sb.ToString();
        }

        private static string SansAccents(string texte)
        {
            var sb = new StringBuilder(texte.Length);
            foreach (var ch in texte.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
