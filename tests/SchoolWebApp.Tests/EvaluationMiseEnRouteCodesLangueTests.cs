using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// 🟡 d'Ismail (« je suis prêt » v2, en ligne) : <see cref="MiseEnRouteEvaluation.EstCoursDeLangue"/> oubliait des codes
    /// matière RÉELS (LLCER_ANGLAIS, LLCER_ESPAGNOL, AMC, LLCA_LATIN, LLCA_GREC). Exemple : LLCER espagnol, « vamos » seul
    /// en réponse à la question 1 → le code redisait la question au lieu de laisser le modèle juger.
    /// Codes lus le 04/12/2026 par GET /referentiel/matieres?toutes=true (40 matières en ligne).
    /// </summary>
    public class EvaluationMiseEnRouteCodesLangueTests
    {
        private static (string?, string?) P(string c) => ("assistant", c);
        private static (string?, string?) E(string c) => ("user", c);
        private static string Tour(string dit) => dit + "\n\n" + PromptsPedagogiques.MarqueurEvaluationEnCours();

        private static (string?, string?)[] Fil(string q1) =>
        [
            P("Tu veux qu'on fasse une évaluation notée ? [SUPPORT_EVALUATION]"),
            E("[ÉVALUATION À L'ORDINATEUR — l'élève a cliqué sur « L'ordinateur ».]"),
            P(q1),
        ];

        // Question 1 NEUTRE (aucun indice de langue) : seule la matière peut envoyer le mot seul au modèle.
        private const string QuestionNeutre = "Question 1 : réponds à la question de Pedro sur sa journée. Dis-moi quand tu es prêt. [DEBUT_EVALUATION]";

        // Langues réelles du site (en ligne) + langues vivantes à interrupteur (éteintes aujourd'hui).
        [Theory]
        [InlineData("LLCER_ANGLAIS")]
        [InlineData("LLCER_ESPAGNOL")]
        [InlineData("AMC")]
        [InlineData("LLCA_LATIN")]
        [InlineData("LLCA_GREC")]
        [InlineData("ANGLAIS")]
        [InlineData("ESPAGNOL")]
        [InlineData("FRANCAIS")]
        [InlineData("ALLEMAND")]
        [InlineData("LLCER_ALLEMAND")]
        [InlineData("ITALIEN")]
        [InlineData("LLCER_ITALIEN")]
        [InlineData("CHINOIS")]
        [InlineData("ARABE")]
        [InlineData("JAPONAIS")]
        [InlineData("llcer_espagnol")]
        [InlineData(" Amc ")]
        public void Code_de_langue_le_mot_seul_va_au_modele(string matiere)
        {
            Assert.True(MiseEnRouteEvaluation.EstCoursDeLangue(matiere), matiere);
            var fil = Fil(QuestionNeutre);
            foreach (var dit in new[] { "vamos", "go", "listo", "ok", "vas-y" })
                Assert.Null(MiseEnRouteEvaluation.Reponse(fil, Tour(dit), matiere));
            // La forme explicite reste au code.
            Assert.NotNull(MiseEnRouteEvaluation.Reponse(fil, Tour("Je suis prêt."), matiere));
        }

        // Toutes les autres matières réelles : le mot seul reste au code (comportement inchangé).
        [Theory]
        [InlineData("MATHS")]
        [InlineData("PHYSIQUE_CHIMIE")]
        [InlineData("SVT")]
        [InlineData("HISTOIRE_GEO")]
        [InlineData("PHILOSOPHIE")]
        [InlineData("HLP")]
        [InlineData("HGGSP")]
        [InlineData("SES")]
        [InlineData("NSI")]
        [InlineData("SI")]
        [InlineData("SCIENCES")]
        [InlineData("TECHNOLOGIE")]
        [InlineData("SPCL")]
        [InlineData("SCIENCES_GESTION")]
        [InlineData("MANAGEMENT")]
        [InlineData("DROIT_ECONOMIE")]
        [InlineData("ECONOMIE_DROIT")]
        [InlineData("ECONOMIE_GESTION")]
        [InlineData("SANITAIRE_SOCIAL")]
        [InlineData("BIOLOGIE_HUMAINE")]
        [InlineData("BIOTECHNOLOGIES")]
        [InlineData("INGENIERIE")]
        [InlineData("PSE")]
        [InlineData("EPPCS")]
        [InlineData("ARTS_PLASTIQUES")]
        [InlineData("HISTOIRE_ARTS")]
        [InlineData("CINEMA_AUDIOVISUEL")]
        [InlineData("THEATRE")]
        [InlineData("ARTS_CIRQUE")]
        [InlineData("ORIENTATION")]
        [InlineData("DANSE")]
        [InlineData("MUSIQUE")]
        [InlineData("")]
        [InlineData(null)]
        public void Autre_matiere_le_mot_seul_reste_au_code(string? matiere)
        {
            Assert.False(MiseEnRouteEvaluation.EstCoursDeLangue(matiere), matiere);
            Assert.NotNull(MiseEnRouteEvaluation.Reponse(Fil(QuestionNeutre), Tour("ok"), matiere));
        }

        // Exemple d'Ismail : LLCER espagnol, conjugaison posée sans « … » ni « ___ » (la question seule ne suffit pas).
        [Theory]
        [InlineData("LLCER_ESPAGNOL", "Question 1 : Nosotros (ir) a la playa el sábado. Dis-moi quand tu es prêt. [DEBUT_EVALUATION]", "vamos")]
        [InlineData("LLCER_ANGLAIS", "Question 1 : Tell me about your weekend in one word. [DEBUT_EVALUATION]", "go")]
        [InlineData("AMC", "Question 1 : What do you say to start a race? [DEBUT_EVALUATION]", "go")]
        [InlineData("LLCA_LATIN", "Question 1 : Eamus ad forum. Dis-moi quand tu es prêt. [DEBUT_EVALUATION]", "ok")]
        public void Exemple_ismail_mot_seul_au_modele(string matiere, string q1, string dit)
        {
            Assert.Null(MiseEnRouteEvaluation.Reponse(Fil(q1), Tour(dit), matiere));
            // Contre-cas : la même question, matière ordinaire → le code répond (preuve que c'est la matière qui joue).
            Assert.NotNull(MiseEnRouteEvaluation.Reponse(Fil(q1), Tour(dit), "MATHS"));
        }
    }
}
