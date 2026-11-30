using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// IL RENVOIE SON TEXTE CORRIGÉ : ON LE RELIT EN ENTIER, ON NE LE CORRIGE PAS À SA PLACE — signalement #89 (Adam,
    /// 25/11/2026, CE1, rédaction) : « le chat se reveil et il mange sa pâté. il et content » ; le professeur fait corriger
    /// « et » → « est », l'élève renvoie « le chat se reveil et il mange sa pâté. il est content », et le professeur répond
    /// « « Le chat se réveille et il mange sa pâtée. Il est content. » C'est tout juste maintenant ! ». Quatre fautes
    /// jamais vues par l'enfant, écrites juste à sa place.
    ///
    /// La cause : le professeur ne vérifie que la faute qu'il venait de pointer, puis « valide » en recopiant sa propre
    /// version propre. La règle « ne réécris jamais un texte à la place de l'élève » est dans le prompt du français, loin
    /// derrière ; et la phrase renvoyée (12 mots) déclenchait en plus <see cref="ReponseCourte"/>, qui pousse vers un
    /// « Oui » d'entrée.
    ///
    /// PORTÉE GÉNÉRIQUE : tout professeur qui fait corriger un texte écrit (rédaction, phrase, anglais…) peut le faire.
    /// Le code ne sait pas juger l'orthographe d'un texte libre ; il sait reconnaître qu'un message de l'élève est une
    /// NOUVELLE VERSION de son message précédent (mêmes mots, à quelques retouches près), et c'est là seulement que le
    /// rappel part, juste à côté du message. Court, non mis en cache : une fraction de centime, et seulement sur ces tours.
    /// Sans les mots « dictée », « écoute », « conversation », « copie » (voir DetecteurExercicesLangue et CopieAuTableau).
    /// </summary>
    public static partial class NouvelleVersionDuTexte
    {
        public const string Rappel =
            "[IL RENVOIE SON TEXTE RETOUCHÉ : relis-le EN ENTIER, mot par mot, comme un texte neuf — orthographe, accents, "
            + "accords, majuscule en début de phrase, point final —, pas seulement la faute que tu venais de pointer. "
            + "Dis d'abord ce qu'il a bien corrigé. S'il reste une faute, tu lui montres OÙ chercher (le mot, ou le genre "
            + "de faute) et il corrige lui-même : une faute à la fois. N'écris JAMAIS la version corrigée de son texte, ni "
            + "dans ta phrase ni au tableau. « C'est tout juste » seulement s'il ne reste plus AUCUNE faute. "
            + RelireAvantDeParler + "]";

        /// <summary>Moins de mots, c'est une réponse, pas un texte : <see cref="ReponseCourte"/> s'en occupe.</summary>
        private const int MotsMin = 6;

        /// <summary>Part des mots de chaque version retrouvés dans l'autre.</summary>
        private const double Ressemblance = 0.6;

        [GeneratedRegex(@"\p{L}+|\d+")]
        private static partial Regex Mot();

        [GeneratedRegex(@"\[[^\]]*\]")]
        private static partial Regex FaitEntreCrochets();

        /// <summary>
        /// #89 v2 (Ismail, 29/11) : comme #87 v2, le rappel CÈDE au rappel d'exercice type (#90 : pas de verdict sur une
        /// réponse tapée) et à une copie au tableau déjà jugée par le code (#88 : son verdict suffit, pas de consigne
        /// contradictoire). Le builder passe <c>exercicesTypeEnJeu</c> et <c>longueurApresCopie is not null</c>.
        /// </summary>
        public static bool Concerne(string? messageEleve, string? precedentDeLEleve, bool exercicesTypeEnJeu, bool copieDejaJugee)
            => !exercicesTypeEnJeu && !copieDejaJugee && Concerne(messageEleve, precedentDeLEleve);

        /// <summary>
        /// Le message de l'élève (au moins 6 mots, sans « ? ») reprend son message précédent à quelques retouches
        /// près : au moins 60 % des mots de chacun se retrouvent dans l'autre (sans tenir compte des majuscules ni
        /// des accents, qui sont justement ce qu'il retouche). Les faits entre crochets accrochés par l'application
        /// sont écartés.
        /// </summary>
        public static bool Concerne(string? messageEleve, string? precedentDeLEleve)
        {
            var actuel = Mots(messageEleve, refuserQuestion: true);
            var avant = Mots(precedentDeLEleve, refuserQuestion: false);
            if (actuel is null || avant is null) return false;

            var setAvant = avant.ToHashSet();
            var setActuel = actuel.ToHashSet();
            var communsActuel = actuel.Count(setAvant.Contains) / (double)actuel.Count;
            var communsAvant = avant.Count(setActuel.Contains) / (double)avant.Count;
            return communsActuel >= Ressemblance && communsAvant >= Ressemblance;
        }

        // ------------------------------------------------------------------ #89 KO lot 4 : le PREMIER envoi du texte

        /// <summary>
        /// #89 KO au retest du lot 4 (Adam, 30/11/2026, CE1) : « Je voudrais écrire la suite d'une petite histoire sur un
        /// chat, je l'écris et tu m'aides à corriger. » puis « le chat se reveil et il mange sa pâté. il et content » →
        /// « Le chat se réveille et il mange sa pâtée. Il est content. Très bien écrit, il n'y a plus de faute ! », et la
        /// phrase suivante (« aprés il va dormire dans son panié ») → recopiée propre + « Bien écrit ! ». Le rappel
        /// ci-dessus ne partait jamais : aucun de ces messages n'est une NOUVELLE VERSION du précédent. Ici, le code
        /// reconnaît l'autre forme du même moment : il a DEMANDÉ qu'on l'aide à corriger ce qu'il écrit, et il envoie un
        /// texte. Même coût : une fraction de centime, sur ces tours seulement.
        /// </summary>
        public const string RappelTexteACorriger =
            "[IL T'ENVOIE SON TEXTE POUR QUE TU L'AIDES À LE CORRIGER : ce n'est pas une réponse à valider. Relis-le EN "
            + "ENTIER, mot par mot — orthographe, accents, accords, majuscule en début de phrase, point final. N'écris JAMAIS "
            + "la version corrigée de son texte, ni dans ta phrase ni au tableau. S'il reste une faute, tu lui montres OÙ "
            + "chercher (le mot, ou le genre de faute) et il corrige lui-même : une faute à la fois. Ni « bien écrit » ni "
            + "« plus de faute » tant qu'il en reste une. " + RelireAvantDeParler + "]";

        /// <summary>
        /// #89 KO lot 7 (Adam, 30/11/2026, CE1) : avec les rappels, Adrien ne relevait encore que la majuscule et le point,
        /// puis recopiait le texte propre avec « tout est juste ». Il voyait les fautes (sa version les corrigeait) mais ne
        /// les listait jamais. Il les écrit d'abord dans un bloc que le code retire (<see cref="RelectureCachee"/>).
        /// Coût réel (banc du 30/11, Omar) : le bloc faisait 6 à 8 lignes, ~100 à 150 jetons de sortie et ~1,5 à 2 s avant le
        /// premier mot, sur ces tours seulement. #89 v2 : limité à 5 lignes (il n'en montre qu'une), soit ~90 jetons au plus.
        /// </summary>
        public const string RelireAvantDeParler =
            "AVANT de lui parler, commence ta réponse par " + RelectureCachee.Ouverture + " … " + RelectureCachee.Fermeture
            + " (l'enfant ne le verra pas) : les fautes qui restent dans son texte, une par ligne, au mot près (« mot écrit "
            + "→ ce qui ne va pas » : orthographe, accents, terminaison des verbes, accords, majuscule de CHAQUE phrase, "
            + "point final), 5 lignes AU PLUS (les premières du texte), ou « aucune ». Ferme TOUJOURS le bloc par "
            + RelectureCachee.Fermeture + " avant de parler. S'il y a au moins une ligne : ni « tout est juste » ni « bien "
            + "écrit », et tu ne lui montres que la première.";

        /// <summary>Combien de ses messages (celui du tour compris) on remonte pour retrouver sa demande.</summary>
        public const int MessagesDeLaDemande = 4;

        // « tu m'aides à corriger », « corrige mon texte », « la correction », « regarde mes fautes ». Pas « faute » au
        // singulier : « c'est pas ma faute » n'est pas une demande.
        [GeneratedRegex(@"\bcorrig\w*|\bcorrection\b|\bfautes\b", RegexOptions.IgnoreCase)]
        private static partial Regex DemandeDeCorrection();

        // « ne me corrige pas », « sans corriger », « pas besoin de corriger », « n'corrige pas » : le contraire.
        [GeneratedRegex(@"(?:\bne|\bn['’]|\bsans|\bpas)\s+(?:\w+['’]?\s*){0,3}corrig|corrig\w*\s+pas\b", RegexOptions.IgnoreCase)]
        private static partial Regex RefusDeCorrection();

        // La dictée, la copie et l'écoute ont leur propre correction (tableau numéroté, CopieAuTableau, DetecteurExercicesLangue).
        // #89 v2 (Ismail) : seulement quand c'est l'OBJET de la correction, dans la même phrase — « corrige ma dictée »,
        // « les fautes de ma copie », « ma dictée, tu peux la corriger », « une copie à corriger ». Pas une phrase de
        // clôture : « On laisse la dictée. Je l'écris et tu m'aides à corriger. » reste une demande.
        [GeneratedRegex(@"(?:\bcorrig\w*|\bcorrection|\bfautes)[^.!?;\n]{0,25}?(?:dict[ée]e|\bcopie|[ée]coute)"
            + @"|(?:dict[ée]e|\bcopie|[ée]coute)\w*(?:[^.!?;\n]{0,25}?\b(?:la|le|les|l['’])\s*|\s+à\s+)corrig",
            RegexOptions.IgnoreCase)]
        private static partial Regex AutreCorrection();

        internal static bool DemandeLaCorrection(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return false;
            var dit = FaitEntreCrochets().Replace(message, " ");
            return DemandeDeCorrection().IsMatch(dit) && !RefusDeCorrection().IsMatch(dit) && !AutreCorrection().IsMatch(dit);
        }

        /// <summary>
        /// Il envoie un texte (au moins 6 mots, sans « ? ») et il a demandé, dans ce message ou l'un de ses
        /// <see cref="MessagesDeLaDemande"/> derniers, qu'on l'aide à corriger ce qu'il écrit. Si la demande est DANS le
        /// message (« corrige : le chat… »), seul ce qui suit les deux-points ou le retour à la ligne compte comme texte.
        /// <paramref name="precedentsDeLEleve"/> : ses messages d'avant, du plus ancien au plus récent.
        /// </summary>
        public static bool TexteACorriger(string? messageEleve, IReadOnlyList<string?> precedentsDeLEleve)
        {
            if (string.IsNullOrWhiteSpace(messageEleve)) return false;
            if (DemandeLaCorrection(messageEleve))
            {
                var dit = FaitEntreCrochets().Replace(messageEleve, " ");
                var coupe = dit.IndexOfAny(new[] { ':', '\n' });
                return coupe >= 0 && Mots(dit[(coupe + 1)..], refuserQuestion: true) is not null;
            }

            if (Mots(messageEleve, refuserQuestion: true) is null) return false;
            return precedentsDeLEleve.TakeLast(MessagesDeLaDemande - 1).Any(DemandeLaCorrection);
        }

        /// <summary>Même cession que <see cref="Concerne(string?, string?, bool, bool)"/> (#90, #88).</summary>
        public static bool TexteACorriger(string? messageEleve, IReadOnlyList<string?> precedentsDeLEleve,
            bool exercicesTypeEnJeu, bool copieDejaJugee)
            => !exercicesTypeEnJeu && !copieDejaJugee && TexteACorriger(messageEleve, precedentsDeLEleve);

        // ------------------------------------------------------------------ #89 KO lot 7 : le MOT réécrit seul

        /// <summary>
        /// #89 KO au retest du lot 7 : « aprés il va dormire dans son panié » → « comment on écrit « dormir » ? » → l'élève
        /// répond « dormir » (juste) → « Ah, « dormir » se dit avec un « ir » à la fin… pas un « e » ! Tu peux me réécrire
        /// ta phrase avec « dormir » bien écrit ? ». Le mot réécrit seul (moins de 6 mots) ne recevait que le rappel de
        /// réponse courte, et « aprés », « panié » n'étaient jamais repris.
        /// </summary>
        public const string RappelMotRecorrige =
            "[IL RÉÉCRIT UN MOT DE SON TEXTE : compare-le lettre par lettre à la bonne orthographe. S'il est juste, dis-lui "
            + "clairement que c'est juste — ne lui reproche pas une faute qu'il vient de corriger ; sinon, montre-lui la "
            + "lettre à revoir. Puis reviens à son texte, sans en écrire la version corrigée. " + RelireAvantDeParler + "]";

        /// <summary>Jusqu'où on remonte (ses messages d'avant) pour retrouver sa demande quand il réécrit un mot.</summary>
        public const int MessagesDeLaDemandePourUnMot = 6;

        private static readonly HashSet<string> PasUnMotDuTexte = new(StringComparer.Ordinal)
        {
            "oui", "non", "ok", "okay", "merci", "accord", "sais", "pas", "je", "bon", "voila", "fini", "termine",
        };

        /// <summary>
        /// Il a demandé qu'on l'aide à corriger ce qu'il écrit (dans ses <see cref="MessagesDeLaDemandePourUnMot"/> messages
        /// d'avant), son dernier message était un texte (6 mots ou plus), et il répond par moins de 6 mots, sans « ? », dont
        /// un mot ressemble à un mot de ce texte (2 lettres d'écart au plus, accents ignorés) : « dormir » pour « dormire ».
        /// « oui », « d'accord », « je sais pas » ne comptent pas.
        /// </summary>
        public static bool MotRecorrige(string? messageEleve, IReadOnlyList<string?> precedentsDeLEleve)
        {
            if (string.IsNullOrWhiteSpace(messageEleve) || precedentsDeLEleve.Count == 0) return false;
            var dit = FaitEntreCrochets().Replace(messageEleve, " ").Trim();
            if (dit.Length == 0 || dit.Contains('?')) return false;
            var mots = Mot().Matches(dit).Select(m => SansAccent(m.Value.ToLowerInvariant())).ToList();
            if (mots.Count == 0 || mots.Count >= MotsMin) return false;

            var texte = Mots(precedentsDeLEleve[^1], refuserQuestion: false);
            if (texte is null) return false;
            if (!precedentsDeLEleve.TakeLast(MessagesDeLaDemandePourUnMot).Any(DemandeLaCorrection)) return false;

            // #89 v2 (Omar) : un mot recopié TEL QUEL de son texte (accents compris) n'est pas une réécriture — c'est la
            // réponse à une question du prof (« Quel est le verbe ? » → « chat ») : ReponseCourte la juge, pas ce rappel
            // qui ferait dire « c'est bien écrit » à une mauvaise réponse.
            var telsQuels = new HashSet<string>(
                Mot().Matches(FaitEntreCrochets().Replace(precedentsDeLEleve[^1]!, " ")).Select(m => m.Value.ToLowerInvariant()),
                StringComparer.Ordinal);
            var motsDits = Mot().Matches(dit).Select(m => m.Value.ToLowerInvariant()).ToList();

            return motsDits.Any(brut =>
            {
                var m = SansAccent(brut);
                return m.Length >= 3 && !PasUnMotDuTexte.Contains(m) && !telsQuels.Contains(brut)
                    && texte.Any(t => t.Length >= 3 && Ecart(m, t) <= 2);
            });
        }

        /// <summary>
        /// #89 lot 9 : où commence le travail de correction en cours, pour <see cref="TexteFideleAuTableau"/>. Dans
        /// <paramref name="messagesDeLEleve"/> (du plus ancien au plus récent, le message du tour en DERNIER), l'indice de sa
        /// dernière demande « tu m'aides à corriger » parmi les <see cref="MessagesDeLaDemandePourUnMot"/> + 1 derniers, ou
        /// -1. Ses textes à partir de cet indice sont « récents » ; les autres (séances d'avant) sont « anciens ».
        /// </summary>
        public static int DebutDeLaCorrection(IReadOnlyList<string?> messagesDeLEleve)
        {
            for (var i = messagesDeLEleve.Count - 1; i >= 0 && i >= messagesDeLEleve.Count - 1 - MessagesDeLaDemandePourUnMot; i--)
            {
                if (DemandeLaCorrection(messagesDeLEleve[i])) return i;
            }

            return -1;
        }

        /// <summary>
        /// #89 KO lot 11 (Adam, 30/11/2026) — CAUSE PROFONDE du 5e retour : la séance s'ouvrait sur une correction de dictée
        /// reprise (« erreur n°3, chat »). L'élève dit « On laisse la dictée… je l'écris et tu m'aides à corriger », le
        /// professeur répond « on garde l'erreur n°3 pour tout à l'heure » SANS fermer la correction ([TABLEAU_EFFACE],
        /// [DICTEE_ABANDONNEE]…). Pour le code, la correction de dictée restait donc OUVERTE toute la séance : tout le
        /// dispositif #89 (rappels, TexteFideleAuTableau) est éteint pendant une correction de dictée, et le rappel de
        /// dictée ramenait « Erreur n°3 » à chaque tour (copie demandée ignorée deux fois). Le fil du lot 7, base de tous
        /// les bancs, avait un [TABLEAU_EFFACE] : la correction y était fermée, le défaut ne pouvait pas s'y voir.
        /// Ici : l'élève a mis la dictée de côté si, dans ce message ou ses <see cref="MessagesDeLaDemandePourUnMot"/>
        /// messages d'avant, le DERNIER qui parle de la dictée la laisse (« on laisse / arrête la dictée », « on verra la
        /// dictée après », « pas de dictée ») — « on reprend la dictée » la rouvre. <paramref name="messagesDeLEleve"/> : du
        /// plus ancien au plus récent, le message du tour en DERNIER.
        /// </summary>
        public static bool DicteeMiseDeCote(IReadOnlyList<string?> messagesDeLEleve)
        {
            for (var i = messagesDeLEleve.Count - 1; i >= 0 && i >= messagesDeLEleve.Count - 1 - MessagesDeLaDemandePourUnMot; i--)
            {
                // Ce que l'élève a écrit, sans les faits ajoutés par le code (« [DICTÉE AU CLAVIER : …] »).
                var m = string.IsNullOrWhiteSpace(messagesDeLEleve[i]) ? null : FaitEntreCrochets().Replace(messagesDeLEleve[i]!, " ");
                if (string.IsNullOrWhiteSpace(m) || !ParleDeLaDictee().IsMatch(m)) continue;
                // Le dernier qui parle de la dictée décide : la laisser (sans « ne … pas » devant), ou y revenir.
                // #89 v2 (Omar) : « On laisse cette vieille dictée. Je voudrais une nouvelle dictée de 3 mots » / « pas une
                // dictée de phrases, une dictée de mots » demandent une AUTRE dictée : ils ne mettent pas la suivante de côté.
                return DicteeLaissee().IsMatch(m) && !DicteeReprise().IsMatch(m) && !NouvelleDicteeDemandee().IsMatch(m);
            }

            return false;
        }

        /// <summary>
        /// #89 KO lot 11 v2 (Omar) : la mise de côté ne ferme que la correction ouverte AVANT le message qui laisse la
        /// dictée. Une correction ouverte APRÈS (la nouvelle dictée demandée, dictée puis rendue) n'est pas concernée :
        /// seuls les messages de l'élève écrits après le dernier message du professeur qui a ouvert la correction
        /// (<see cref="LecteurDictee.OuvreUneCorrection"/>) comptent. <paramref name="fil"/> : du plus ancien au plus
        /// récent, le message de l'élève du tour en DERNIER. Ouverture sortie de la fenêtre : tous ses messages comptent.
        /// </summary>
        public static bool DicteeMiseDeCote(IReadOnlyList<(bool DuProf, string? Contenu)> fil)
        {
            var ouverture = -1;
            for (var i = fil.Count - 1; i >= 0; i--)
            {
                if (fil[i].DuProf && LecteurDictee.OuvreUneCorrection(fil[i].Contenu)) { ouverture = i; break; }
            }

            return DicteeMiseDeCote(fil.Skip(ouverture + 1).Where(m => !m.DuProf).Select(m => m.Contenu).ToList());
        }

        // « une nouvelle (petite) dictée », « une autre dictée », « une dictée de 3 mots / de mots », « on en fait une nouvelle ».
        [GeneratedRegex(@"\bnouvelle\s+(?:petite\s+)?dict[ée]e|\bune\s+autre\s+(?:petite\s+)?dict[ée]e|\bdict[ée]e\s+de\s+(?:\d+\s+|deux\s+|trois\s+|quatre\s+|cinq\s+|six\s+|dix\s+)?(?:petits?\s+)?(?:mots|phrases)\b|\ben\s+(?:fai(?:s|t|re)|faisons)\s+une\s+(?:autre|nouvelle)\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex NouvelleDicteeDemandee();

        [GeneratedRegex(@"\bdict[ée]e", RegexOptions.IgnoreCase)]
        private static partial Regex ParleDeLaDictee();

        [GeneratedRegex(@"(?<!\bne\s)(?<!\bn['’])\b(?:laiss\w*|arr[êe]t\w*|stopp?\w*|abandonn\w*|saut\w*|oubli\w*|met\w*\s+de\s+c[ôo]t[ée]|garde\w*\s+pour\s+(?:apr[èe]s|plus\s+tard|tout\s+[àa]\s+l['’]heure))\s+(?:la|ma|ta|cette|notre)\s+(?:vieille\s+|autre\s+|premi[èe]re\s+)?dict[ée]e"
            + @"|\b(?:on|je|tu)\s+(?:verra|fera|reprendra|finira|continuera|terminera)s?\s+(?:la|ma|ta|cette)\s+dict[ée]e"
            + @"|\b(?:la|ma|cette)\s+dict[ée]e\s*,?\s+(?:on\s+(?:verra|la\s+fera|la\s+reprendra|la\s+finira)|plus\s+tard|apr[èe]s|tout\s+[àa]\s+l['’]heure|demain)"
            + @"|\b(?:pas|plus)\s+(?:de|une)\s+dict[ée]e|\bsans\s+(?:la\s+)?dict[ée]e|\bdict[ée]e\s+de\s+c[ôo]t[ée]",
            RegexOptions.IgnoreCase)]
        private static partial Regex DicteeLaissee();

        // « on reprend la dictée », « revenons à la dictée », « on finit la dictée maintenant ».
        [GeneratedRegex(@"\b(?:reprend(?:s|re|ons)?|revien(?:s|t|drait)?|revenons|retourn(?:e|es|er|ons)|finis(?:sons)?|finir|finit|termin(?:e|es|er|ons)|continu(?:e|es|er|ons)|refai(?:s|t|re))\s+(?:[àa]\s+)?(?:la|ma|cette|notre)\s+dict[ée]e(?!\s*,?\s+(?:plus\s+tard|apr[èe]s|tout\s+[àa]\s+l['’]heure|demain))",
            RegexOptions.IgnoreCase)]
        private static partial Regex DicteeReprise();

        /// <summary>Même cession que <see cref="Concerne(string?, string?, bool, bool)"/> (#90, #88).</summary>
        public static bool MotRecorrige(string? messageEleve, IReadOnlyList<string?> precedentsDeLEleve,
            bool exercicesTypeEnJeu, bool copieDejaJugee)
            => !exercicesTypeEnJeu && !copieDejaJugee && MotRecorrige(messageEleve, precedentsDeLEleve);

        internal static int Ecart(string a, string b)
        {
            if (Math.Abs(a.Length - b.Length) > 2) return 3;
            var d = new int[b.Length + 1];
            for (var j = 0; j <= b.Length; j++) d[j] = j;
            for (var i = 1; i <= a.Length; i++)
            {
                var diag = d[0];
                d[0] = i;
                for (var j = 1; j <= b.Length; j++)
                {
                    var haut = d[j];
                    d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), diag + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diag = haut;
                }
            }

            return d[b.Length];
        }

        private static List<string>? Mots(string? message, bool refuserQuestion)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;
            var dit = FaitEntreCrochets().Replace(message, " ").Trim();
            if (dit.Length == 0 || (refuserQuestion && dit.Contains('?'))) return null;
            var mots = Mot().Matches(dit).Select(m => SansAccent(m.Value.ToLowerInvariant())).ToList();
            return mots.Count >= MotsMin ? mots : null;
        }

        internal static string SansAccent(string mot)
        {
            var sb = new StringBuilder(mot.Length);
            foreach (var c in mot.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
