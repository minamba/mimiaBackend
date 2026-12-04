using System.Text.RegularExpressions;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// #120 ROUVERT (retest d'Adam du 04/12/2026, lot 17) — LE BILAN QUE LE SERVEUR A LUI-MÊME DEMANDÉ.
    ///
    /// L'élève écrit dans les 90 dernières secondes : le marqueur de temps du tour (PromptsPedagogiques,
    /// branche « dernière ligne droite ») EXIGE du professeur le bilan de la séance (« ce que vous avez travaillé…
    /// ce que vous ferez la prochaine fois »). Puis, à 3 s, l'écran demande l'annonce de fin, et le professeur
    /// refaisait bilan ET au revoir : « On va s'arrêter là pour aujourd'hui… » puis, 64 s après, « Bravo… On
    /// s'arrête là pour aujourd'hui… À bientôt ! » (5e) ; « [ES]Se acaba el tiempo por hoy…[/ES] » puis
    /// « [ES]Se acaba el tiempo, Adam…¡Hasta pronto![/ES] » (3e).
    ///
    /// CAUSE PROFONDE : seul l'écran pouvait éviter ce 2e appel, en RECONNAISSANT des formules de clôture
    /// (`clotureDejaDite`, ardoise.js) — liste forcément incomplète (« se acaba » manquait, seul le passé
    /// « se acabó » y était), et jugée sur l'état de l'écran, qui peut différer du message enregistré (tour
    /// terminé en erreur, flux filtré). Or le serveur SAIT, sans lire une seule formule, que ce bilan a été fait :
    /// c'est lui qui l'a demandé. La décision passe donc ici, sur un critère de TEMPS, valable dans toutes les
    /// langues et quel que soit l'état de l'écran.
    ///
    /// RÈGLE : annonce « fin-imminente » (3 s) ou « fin » (0 s) ; le dernier message est la réponse du professeur
    /// au dernier message de l'élève ; cet élève a écrit dans la dernière ligne droite (au plus 90 s avant la fin,
    /// soit 87 s avant « fin-imminente ») ; la réponse ne finit pas par une question (sinon l'élève n'a pas fini) ;
    /// aucune évaluation ouverte ou engagée (elle a son propre déroulé). Alors l'annonce devient la fin
    /// SILENCIEUSE (#120) : seulement les blocs de fin, aucun texte, aucun 2e au revoir.
    /// </summary>
    public static partial class BilanDejaFait
    {
        /// <summary>Jumeau de <c>PromptsPedagogiques.DerniereLigneDroite</c> (vérifié par un test).</summary>
        internal const int DerniereLigneDroite = 90;

        /// <summary>Jumeau de <c>PromptsPedagogiques.DernierSouffle</c> et de PREAVIS_FINAL (Chat.js).</summary>
        internal const int DernierSouffle = 3;

        public static bool Avant(IReadOnlyList<Message> historique, TypeAccueil annonce, DateTime maintenantUtc)
        {
            if (annonce is not (TypeAccueil.FinImminente or TypeAccueil.FinSeance)) return false;
            if (historique.Count < 2) return false;

            var reponse = historique[^1];
            var eleve = historique[^2];
            if (reponse.Role != "assistant" || eleve.Role != "user") return false;

            // L'élève a écrit dans la dernière ligne droite : c'est ce tour-là qui a reçu « fais le bilan ».
            var resteAuMessage = annonce == TypeAccueil.FinImminente ? DernierSouffle : 0;
            var ecoule = (maintenantUtc - eleve.DateCreation).TotalSeconds;
            if (ecoule < 0 || ecoule > DerniereLigneDroite - resteAuMessage) return false;

            if (FinitParUneQuestion(reponse.Contenu)) return false;

            var fil = historique.Select(m => m.Contenu).ToList();
            var duProfesseur = historique.Where(m => m.Role == "assistant").Select(m => m.Contenu).ToList();
            if (LecteurEvaluation.EstOuvert(duProfesseur) || LecteurEvaluation.EstEngagee(fil)) return false;

            return true;
        }

        /// <summary>
        /// Une question ou une activité ATTEND-elle encore l'élève ? (CORRIGER Ismail #120 : regarder seulement la
        /// fin du texte laissait passer « Tu peux le redire ? [ES]carro[/ES] », « ¿Qué hizo…? Dime en español… »,
        /// « Combien… ? Prends ton temps », « ?! », une question suivie d'un emoji, d'un « » » insécable, en gras,
        /// ou suivie d'une figure / d'un son à écouter : 28 messages du corpus d'Adam, finis sans bilan.)
        ///
        /// Oui dès que : (1) un « ? » ou un « ¿ » reste dans le texte libre — tableau et blocs d'archive retirés, texte
        /// des balises de voix GARDÉ ; ou (2) il reste un bloc qui n'est ni une archive ni une balise de voix
        /// ([FIGURE], [A_ECOUTER], [EXERCICE], [DICTEE]…) : un exercice posé attend sa réponse. Dans le doute, c'est
        /// « oui » : l'annonce normale repart (au pire un 2e au revoir, jamais une fin muette sur une question).
        /// </summary>
        internal static bool FinitParUneQuestion(string? contenu)
        {
            if (string.IsNullOrWhiteSpace(contenu)) return false;

            var texte = BlocsArchive().Replace(contenu, " ");

            foreach (Match balise in Balises().Matches(texte))
            {
                var nom = balise.Groups["nom"].Value;
                if (!EstUneVoix(nom) && !Archives.Contains(nom)) return true;
            }

            return Balises().Replace(texte, " ").IndexOfAny(['?', '¿']) >= 0;
        }

        /// <summary>
        /// #120 (6c) : un tour SILENCIEUX ne garde pas le texte des balises de voix (« [ES]¡Hasta pronto![/ES] ») —
        /// c'est du texte libre, il s'afficherait à l'élève au retour.
        /// </summary>
        internal static string SansBlocsDeVoix(string contenu) =>
            LignesVides().Replace(BlocsDeVoix().Replace(contenu, string.Empty), "\n\n").Trim();

        /// <summary>Balise de voix : langue sur deux lettres ([ES], [EN], [DE]…) ou [VOIX].</summary>
        private static bool EstUneVoix(string nom) => nom.Length == 2 || nom == "VOIX";

        /// <summary>
        /// Archives et marqueurs qui n'attendent rien de l'élève : tableau, fiche, comptes rendus, notes, fin de
        /// séance. [DICTEE] n'en fait PAS partie : c'est une dictée lancée, elle attend la copie.
        /// </summary>
        private static readonly HashSet<string> Archives =
        [
            "ARDOISE", "FICHE", "RAPPORT", "RAPPORT_ORIENTATION", "NOTE",
            "COMPREHENSION_ORALE", "COMPREHENSION_SUPPRIMEE", "EXPRESSION_ORALE", "EXPRESSION_ECRITE",
            "DICTEE_CORRIGEE", "DICTEE_SUPPRIMEE", "DICTEE_ABANDONNEE",
            "EVALUATION", "EVALUATION_PREVUE", "EVALUATION_CORRIGEE", "EVALUATION_ABANDONNEE", "CONTROLE_RESULTAT",
            "FIN_SEANCE", "TABLEAU_EFFACE", "ALERTE_ADULTE",
        ];

        // Blocs d'archive fermés, retirés avec leur contenu (une question écrite au tableau n'est pas posée à voix haute).
        [GeneratedRegex(@"\[(ARDOISE|FICHE|RAPPORT|RAPPORT_ORIENTATION|NOTE|COMPREHENSION_ORALE|EXPRESSION_ORALE|EXPRESSION_ECRITE|DICTEE_CORRIGEE|EVALUATION|EVALUATION_PREVUE|EVALUATION_CORRIGEE|CONTROLE_RESULTAT)\b[^\]]*\].*?\[/\1\]", RegexOptions.Singleline)]
        private static partial Regex BlocsArchive();

        [GeneratedRegex(@"\[/?(?<nom>[A-Z][A-Z_]*)\b[^\]\n]*\]")]
        private static partial Regex Balises();

        [GeneratedRegex(@"\[(?<l>[A-Z]{2}|VOIX)\].*?\[/\k<l>\]", RegexOptions.Singleline)]
        private static partial Regex BlocsDeVoix();

        [GeneratedRegex(@"(?:[ \t\r]*\n){3,}")]
        private static partial Regex LignesVides();
    }
}
