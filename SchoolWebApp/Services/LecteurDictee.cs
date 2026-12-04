using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>Une dictée corrigée telle que le professeur l'a archivée.</summary>
    public record DicteeDeclaree(string? Titre, string? Etat, string Dicte, string Copie, string? Remarque);

    /// <summary>
    /// L'élève ne veut plus d'une dictée : la dernière de la conversation
    /// (<see cref="DicteeId"/> nul), ou une dictée archivée désignée par son numéro.
    /// </summary>
    public record SuppressionDictee(int? DicteeId);

    /// <summary>
    /// Une correction de dictée en cours : la dictée archivée remise au
    /// tableau (<see cref="DicteeId"/>), ou les deux textes du tableau de
    /// comparaison.
    /// </summary>
    public record CorrectionDictee(bool Ouverte, int? DicteeId, string? Dicte, string? Copie)
    {
        public static readonly CorrectionDictee Fermee = new(false, null, null, null);
    }

    /// <summary>
    /// Extrait le bloc [DICTEE_CORRIGEE] d'un message du professeur.
    ///
    /// Trois corps de texte libre à la suite, pas un seul comme [FICHE] : le
    /// texte dicté, puis la copie de l'élève, puis la remarque. On coupe donc
    /// à chacune des lignes `dicte:`, `copie:` et `remarque:`, dans cet ordre,
    /// et on prend la suite telle quelle jusqu'à la coupure suivante. `titre`
    /// et `etat` sont des champs `clé: valeur` ordinaires, lus dans l'en-tête
    /// avant `dicte:` — voir <see cref="EtatDictee"/> pour ce que vaut `etat`.
    /// </summary>
    public static partial class LecteurDictee
    {
        /// <summary>La dictée interrompue avant sa copie — voir <see cref="Domain.Repositories.MarqueursDictee"/>.</summary>
        public const string Abandon = Domain.Repositories.MarqueursDictee.Abandon;

        [GeneratedRegex(@"\[DICTEE_CORRIGEE\](?<corps>.*?)\[/DICTEE_CORRIGEE\]",
            RegexOptions.Singleline | RegexOptions.IgnoreCase)]
        private static partial Regex Bloc();

        // LES SÉPARATEURS ACCEPTENT DU TEXTE SUR LA MÊME LIGNE — corrigé le
        // 20/09/2026. Ils exigeaient « remarque: » SEUL sur sa ligne ; le
        // professeur a écrit « remarque: Deux erreurs corrigées… » à la suite,
        // le séparateur n'a pas été reconnu, et toute la remarque est partie
        // dans la COPIE de l'élève. Remise au tableau, la comparaison posait
        // des badges sur des mots que l'enfant n'avait jamais écrits.
        [GeneratedRegex(@"^[ \t]*dicte[ \t]*:[ \t]*", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
        private static partial Regex SeparateurDicte();

        [GeneratedRegex(@"^[ \t]*copie[ \t]*:[ \t]*", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
        private static partial Regex SeparateurCopie();

        [GeneratedRegex(@"^[ \t]*remarque[ \t]*:[ \t]*", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
        private static partial Regex SeparateurRemarque();

        /// <summary>
        /// UN BLOC [DICTEE_CORRIGEE] ÉCRIT PENDANT LA REPRISE D'UNE DICTÉE ARCHIVÉE FERME CETTE DICTÉE, IL N'EN CRÉE PAS UNE
        /// AUTRE — signalement #125 (Adam, CE1, 30/11/2026). Dictée 12 reprise par son numéro ([DICTEE_AU_TABLEAU]12),
        /// « riz » réécrit juste, le professeur écrit [DICTEE_CORRIGEE] titre « riz, lit, pain » : le serveur l'archivait
        /// comme une NOUVELLE dictée (14), avec le texte et la copie relus dans la conversation, ceux de la dictée 13
        /// (« dos. pot. nid. » / « do pot ni »). Le parent voyait « riz, lit, pain » deux fois, dont une fausse.
        /// <paramref name="etatAvantLeTour"/> = <see cref="EtatCorrection"/> lu sur les messages du professeur AVANT sa
        /// réponse : une reprise par numéro encore ouverte veut dire que le bloc parle de CETTE dictée, déjà en base
        /// (sa fin est constatée par les faits du serveur, #117). Une nouvelle dictée passe toujours par [DICTEE], qui
        /// ferme la reprise avant sa copie : elle n'est pas concernée.
        /// </summary>
        public static bool BlocDeLaReprise(CorrectionDictee etatAvantLeTour) =>
            etatAvantLeTour.Ouverte && etatAvantLeTour.DicteeId is not null;

        /// <summary>La dictée archivée dans ce message, ou null.</summary>
        public static DicteeDeclaree? Lire(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;

            var bloc = Bloc().Match(message);
            return bloc.Success ? LireBloc(bloc.Groups["corps"].Value) : null;
        }

        private static DicteeDeclaree? LireBloc(string corps)
        {
            var coupureDicte = SeparateurDicte().Match(corps);

            // Sans « dicte: », on ne sait pas où finit l'en-tête (titre) et où
            // commence le texte dicté. Mieux vaut ne rien enregistrer qu'une
            // dictée dont le texte serait noyé dans autre chose.
            if (!coupureDicte.Success) return null;

            var champs = LecteurBloc.Champs(corps[..coupureDicte.Index]);
            var titre = LecteurBloc.Valeur(champs, "titre", "notion");
            var etat = LecteurBloc.Valeur(champs, "etat", "état", "statut");

            var apresDicte = corps[(coupureDicte.Index + coupureDicte.Length)..];
            var coupureCopie = SeparateurCopie().Match(apresDicte);

            // Sans « copie: », il n'y a rien à comparer au texte dicté — ce
            // n'est pas une dictée corrigée, seulement un texte dicté seul.
            if (!coupureCopie.Success) return null;

            var dicte = apresDicte[..coupureCopie.Index].Trim();

            var apresCopie = apresDicte[(coupureCopie.Index + coupureCopie.Length)..];
            var coupureRemarque = SeparateurRemarque().Match(apresCopie);

            var copie = (coupureRemarque.Success ? apresCopie[..coupureRemarque.Index] : apresCopie).Trim();
            var remarque = coupureRemarque.Success
                ? apresCopie[(coupureRemarque.Index + coupureRemarque.Length)..].Trim()
                : null;

            // `dicte` ET `copie` PEUVENT ÊTRE VIDES — depuis le 19/09/2026 : le
            // professeur n'a plus à les retaper, l'application les remplit
            // depuis les messages (voir EnregistrerDicteeAsync). Un texte vide
            // ici n'est plus un bloc rejeté, c'est un bloc à compléter.

            return new DicteeDeclaree(
                titre, etat, dicte, copie, string.IsNullOrWhiteSpace(remarque) ? null : remarque);
        }

        /// <summary>Retire le bloc. Sert aux relectures d'historique.</summary>
        public static string Retirer(string? message) =>
            LecteurBloc.Retirer(message, Bloc());

        [GeneratedRegex(@"\[DICTEE_SUPPRIMEE\](?<corps>.*?)\[/DICTEE_SUPPRIMEE\]",
            RegexOptions.Singleline | RegexOptions.IgnoreCase)]
        private static partial Regex BlocSuppression();

        [GeneratedRegex(
            @"(ta|cette|la) dict[ée]e[^.!?\n]{0,60}(corrig[ée]e|termin[ée]e|finie|boucl[ée]e)"
            + @"|tout bon pour (cette|ta) dict[ée]e"
            + @"|fini de (la )?corriger",
            RegexOptions.IgnoreCase)]
        private static partial Regex AnnonceCorrigee();

        [GeneratedRegex(@"\b(pas|plus|jamais|encore|sera|seront|quand|lorsque|avant|si)\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex NegationOuFutur();

        /// <summary>
        /// Le professeur annonce-t-il, en toutes lettres, que la dictée est
        /// corrigée ?
        ///
        /// Relevé par Camara le 11/09/2026 : « Ta dictée est complète et bien
        /// corrigée… C'est tout bon pour cette dictée » — et aucun
        /// [DICTEE_CORRIGEE]. L'archive la montrait « en attente de
        /// correction », sans titre ni badges, alors qu'elle venait d'être
        /// corrigée devant l'élève. On lit donc l'annonce elle-même.
        ///
        /// « Pas encore corrigée », « quand elle sera corrigée » ne comptent
        /// pas : une négation ou un futur dans la tournure l'écarte.
        /// </summary>
        public static bool AnnonceLaCorrection(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return false;

            return AnnonceCorrigee().Matches(message)
                .Any(m => !NegationOuFutur().IsMatch(m.Value));
        }

        /// <summary>
        /// Une dictée archivée, remise au tableau par son numéro :
        /// <c>[DICTEE_AU_TABLEAU]42[/DICTEE_AU_TABLEAU]</c>.
        /// </summary>
        [GeneratedRegex(@"\[DICTEE_AU_TABLEAU\]\s*(?:n°\s*)?(?<id>\d+)\s*\[/DICTEE_AU_TABLEAU\]",
            RegexOptions.IgnoreCase)]
        public static partial Regex AuTableau();

        /// <summary>
        /// Le tableau de comparaison — « La dictée » puis « Ta copie » dans un
        /// même bloc — qui ouvre la correction.
        /// </summary>
        [GeneratedRegex(
            @"\[ARDOISE\][\s\S]*?^[ \t]*La dictée[ \t]*\r?$[\s\S]*?^[ \t]*Ta copie[ \t]*\r?$[\s\S]*?\[/ARDOISE\]",
            RegexOptions.IgnoreCase | RegexOptions.Multiline)]
        private static partial Regex ComparaisonAuTableau();

        /// <summary>
        /// LE TABLEAU DE COMPARAISON, ÉCRIT PAR L'APPLICATION — Camara, le
        /// 19/09/2026, pour réduire le coût des cours de langue : le professeur
        /// retapait les deux textes (3 900 jetons de sortie dans une séance),
        /// avec le risque d'altérer la copie. Ici, mot pour mot.
        /// </summary>
        public static string TableauDeComparaison(string dicte, string copie) =>
            "[ARDOISE]\nLa dictée\n" + dicte.Trim() + "\n\nTa copie\n" + copie.Trim() + "\n[/ARDOISE]";

        /// <summary>
        /// Une note de l'application que le professeur aurait recopiée — le
        /// 04/10/2026, le dépliage d'une dictée remise au tableau, texte anglais
        /// compris, lu à voix haute. Elle part du texte persisté : rien de ce
        /// que l'application lui souffle ne doit revenir dans sa bouche.
        /// </summary>
        [GeneratedRegex(@"\[Ajouté par l'application[\s\S]*?\][ \t]*\r?\n?", RegexOptions.IgnoreCase)]
        private static partial Regex NoteApplication();

        public static string SansNoteApplication(string? texte) =>
            string.IsNullOrEmpty(texte) ? string.Empty : NoteApplication().Replace(texte, string.Empty);

        /// <summary>
        /// Retire un tableau de comparaison que le professeur aurait écrit quand
        /// même : celui de l'application, déjà au tableau, fait foi.
        /// </summary>
        public static string SansComparaison(string? texte) =>
            string.IsNullOrEmpty(texte)
                ? string.Empty
                : Regex.Replace(ComparaisonAuTableau().Replace(texte, string.Empty), @"\n{3,}", "\n\n").Trim();

        /// <summary>
        /// UNE CORRECTION DE DICTÉE EST EN COURS : le professeur a mis les deux
        /// textes au tableau et n'a pas encore écrit [DICTEE_CORRIGEE].
        ///
        /// Sert au rappel joint à chaque tour — Camara, le 19/09/2026 : vingt-
        /// quatre écarts numérotés, et le professeur a commencé par le n° 5.
        /// « Dans l'ordre du texte » était dans sa consigne ; comme pour le
        /// contrôle et l'expression écrite, il faut le lui redire au tour même.
        ///
        /// Une nouvelle dictée, un abandon, une fin de séance ou un tableau
        /// effacé referment la correction.
        /// </summary>
        /// <summary>
        /// #89 KO lot 11 v2 (Omar) : ce message du professeur OUVRE une correction de dictée (dictée remise au tableau par
        /// son numéro, ou tableau « La dictée / Ta copie »). Quand <see cref="EtatCorrection"/> est ouverte, la correction
        /// en cours a été ouverte par le DERNIER message du professeur pour lequel c'est vrai.
        /// </summary>
        public static bool OuvreUneCorrection(string? messageProfesseur) =>
            !string.IsNullOrEmpty(messageProfesseur)
            && (AuTableau().IsMatch(messageProfesseur) || ComparaisonAuTableau().IsMatch(messageProfesseur));

        public static bool CorrectionOuverte(IEnumerable<string?> messagesProfesseur) =>
            EtatCorrection(messagesProfesseur).Ouverte;

        /// <summary>
        /// La correction en cours, et de quoi recalculer ses écarts : le numéro
        /// de la dictée remise au tableau, ou les deux textes du tableau de
        /// comparaison.
        ///
        /// DEUX DÉFAUTS CORRIGÉS LE 03/10/2026 — Camara, en anglais : la
        /// correction ne s'ouvrait pas, et le professeur n'a reçu aucun rappel.
        ///
        /// 1. Une dictée remise au tableau par son numéro —
        ///    <c>[DICTEE_AU_TABLEAU]26[/DICTEE_AU_TABLEAU]</c>, le cas de toute
        ///    dictée reprise à la séance suivante — n'était pas reconnue : seul
        ///    le tableau « La dictée / Ta copie » ouvrait la correction.
        /// 2. Le message de reprise commence par <c>[TABLEAU_EFFACE]</c>, et ce
        ///    marqueur fermait la correction AVANT qu'on ait regardé ce que le
        ///    même message mettait ensuite au tableau. Dans un message, c'est
        ///    désormais l'ORDRE qui compte : le dernier geste l'emporte.
        /// </summary>
        public static CorrectionDictee EtatCorrection(IEnumerable<string?> messagesProfesseur)
        {
            foreach (var message in messagesProfesseur.Reverse())
            {
                if (string.IsNullOrEmpty(message)) continue;

                var ouvreA = -1;
                CorrectionDictee? ouverte = null;

                var numero = AuTableau().Matches(message).LastOrDefault();
                if (numero is not null && int.TryParse(numero.Groups["id"].Value, out var id))
                {
                    ouvreA = numero.Index;
                    ouverte = new CorrectionDictee(true, id, null, null);
                }

                var tableau = ComparaisonAuTableau().Matches(message).LastOrDefault();
                if (tableau is not null && tableau.Index > ouvreA)
                {
                    ouvreA = tableau.Index;
                    var (dicte, copie) = LireComparaison(tableau.Value);
                    ouverte = new CorrectionDictee(true, null, dicte, copie);
                }

                var fermeA = new[]
                {
                    message.LastIndexOf("[DICTEE_CORRIGEE]", StringComparison.OrdinalIgnoreCase),
                    message.LastIndexOf(Abandon, StringComparison.Ordinal),
                    message.LastIndexOf("[FIN_SEANCE]", StringComparison.Ordinal),
                    message.LastIndexOf("[TABLEAU_EFFACE]", StringComparison.Ordinal),
                    message.LastIndexOf("[DICTEE]", StringComparison.OrdinalIgnoreCase),
                }.Max();

                if (fermeA > ouvreA) return CorrectionDictee.Fermee;
                if (ouverte is not null) return ouverte;
            }

            return CorrectionDictee.Fermee;
        }

        [GeneratedRegex(@"^\s*(?:la\s+|le\s+|el\s+|il\s+|the\s+|das\s+)?(?:dict[ée]e|dictation|dictado|dettato|diktat|听写)\s*[:：]?\s*$",
            RegexOptions.IgnoreCase)]
        private static partial Regex TitreDictee();

        [GeneratedRegex(@"^\s*(?:ta\s+|ma\s+|your\s+|tu\s+|la\s+tua\s+|deine\s+|你的\s*)?(?:copie|copy|copia|abschrift|抄写|答案)\s*[:：]?\s*$",
            RegexOptions.IgnoreCase)]
        private static partial Regex TitreCopie();

        /// <summary>
        /// Les deux textes d'un tableau « La dictée / Ta copie » — la lecture de
        /// `lireComparaison` côté front, mêmes titres reconnus.
        /// </summary>
        private static (string? Dicte, string? Copie) LireComparaison(string bloc)
        {
            var lignes = bloc
                .Replace("[ARDOISE]", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("[/ARDOISE]", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("\r", string.Empty)
                .Split('\n');

            var indexDictee = Array.FindIndex(lignes, l => TitreDictee().IsMatch(l));
            if (indexDictee < 0) return (null, null);

            var indexCopie = Array.FindIndex(lignes, indexDictee + 1, l => TitreCopie().IsMatch(l));
            if (indexCopie < 0) return (null, null);

            var dicte = string.Join('\n', lignes[(indexDictee + 1)..indexCopie]).Trim();
            var copie = string.Join('\n', lignes[(indexCopie + 1)..]).Trim();

            return (dicte.Length > 0 ? dicte : null, copie.Length > 0 ? copie : null);
        }

        /// <summary>
        /// La dictée que l'élève ne veut plus — voulu par Camara le
        /// 11/09/2026 : passée, abandonnée ou refusée à la reprise, elle
        /// disparaît de partout. Null si le message n'en demande aucune.
        /// </summary>
        public static SuppressionDictee? LireSuppression(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;

            var bloc = BlocSuppression().Match(message);
            if (!bloc.Success) return null;

            var numero = Regex.Match(bloc.Groups["corps"].Value, @"\d+");

            return new SuppressionDictee(
                numero.Success && int.TryParse(numero.Value, out var id) ? id : null);
        }
    }
}
