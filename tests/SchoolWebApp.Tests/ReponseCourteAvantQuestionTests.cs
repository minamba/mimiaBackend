using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #87 : une réponse courte suivie d'une question (« Sous une feuille. Et à la fin, il est content ou
    /// triste le lapin ? ») reçoit un rappel qui fait juger CETTE réponse sur la dernière question du professeur, avant de
    /// répondre à la question. Avant, le « ? » coupait tout rappel et le professeur jugeait sa réponse d'avant.
    /// </summary>
    public class ReponseCourteAvantQuestionTests
    {
        private const string Prof = "Bien essayé ! Relis l'histoire : où est-ce qu'il retrouve sa carotte à la fin de l'histoire ?";

        [Theory]
        // Le cas du signalement, puis ses voisins (« ! », retour à la ligne, sans majuscule, fait entre crochets).
        [InlineData("Sous une feuille. Et à la fin, il est content ou triste le lapin ?", "Sous une feuille")]
        [InlineData("Sous une feuille ! Il est content ?", "Sous une feuille")]
        [InlineData("sous une feuille\net il est content le lapin ?", "sous une feuille")]
        [InlineData("[Nous sommes le 25 novembre] Sa carotte. Pourquoi il l'a perdue ?", "Sa carotte")]
        [InlineData("Une plante vivace. Et le sapin, c'est quoi ?", "Une plante vivace")]
        public void Reponse_puis_question_rappel(string message, string attendue)
        {
            var reponse = ReponseCourte.ReponseAvantQuestion(message, Prof);
            Assert.Equal(attendue, reponse);
            var rappel = ReponseCourte.RappelAvecQuestion(reponse!);
            Assert.Contains("« " + attendue + " »", rappel);
            Assert.Contains("TON DERNIER message", rappel);
            Assert.Contains("COMMENCE par « Oui »", rappel);
            // #87 v2 : au conditionnel — une non-réponse ne se juge pas.
            Assert.Contains("SI cette phrase répond", rappel);
            Assert.Contains("ne juge rien", rappel);
            // L'ancien rappel ne part toujours pas (le « ? ») : un seul des deux rappels.
            Assert.False(ReponseCourte.Concerne(message, Prof));
        }

        [Theory]
        // Une question seule, ou une seule phrase interrogative : rien (pas de réponse à juger).
        [InlineData("Il est content ou triste le lapin ?")]
        [InlineData("Sous une feuille, et il est content ?")]
        [InlineData("C'est sous une feuille ?")]
        // Une réponse sans question : c'est l'ancien rappel qui part, pas celui-ci.
        [InlineData("Sous une feuille.")]
        [InlineData("Sous une feuille. Il est content.")]
        // Points de suspension : pas une fin de phrase nette.
        [InlineData("Sous une feuille... il est content ?")]
        // Première phrase trop longue pour une réponse courte (13 mots).
        [InlineData("Je pense que le petit lapin blanc a retrouvé sa carotte sous une grande feuille verte. Non ?")]
        [InlineData("")]
        // #87 v2 (Ismail) : une 1re phrase qui n'est pas une réponse — salut, accord, aveu, demande d'aide.
        [InlineData("Bonjour. Tu peux m'aider ?")]
        [InlineData("J'ai pas compris. C'est quoi ?")]
        [InlineData("Je sais pas. Tu m'aides ?")]
        [InlineData("Attends. C'est quoi un adjectif ?")]
        [InlineData("D'accord. Et après ?")]
        [InlineData("Salut maîtresse ! On fait quoi ?")]
        [InlineData("Ok. C'est la suite ?")]
        [InlineData("Je n'ai pas compris. Tu répètes ?")]
        [InlineData("Je comprends pas. C'est quoi ?")]
        [InlineData("Tu peux m'aider. C'est dur ?")]
        [InlineData("Euh. C'est quoi ?")]
        [InlineData("J'sais pas ! Tu me dis ?")]
        public void Pas_de_rappel(string message)
        {
            Assert.Null(ReponseCourte.ReponseAvantQuestion(message, Prof));
        }

        [Fact]
        public void Le_professeur_n_a_pas_pose_de_question_rien()
        {
            Assert.Null(ReponseCourte.ReponseAvantQuestion("Sous une feuille. Il est content ?", "Bravo, c'est fini pour aujourd'hui."));
            // Le « ? » au tableau ne compte pas.
            Assert.Null(ReponseCourte.ReponseAvantQuestion("Sous une feuille. Il est content ?", "Regarde. [ARDOISE]Où ?[/ARDOISE]"));
            Assert.Null(ReponseCourte.ReponseAvantQuestion("Sous une feuille. Il est content ?", null));
        }

        // ---- #100 (Espagnol), fusionné dans #87 : une seule logique, un seul rappel. ----
        private const string ProfEspagnol = "Muy bien. Y tú, ¿cuántos años tienes?";

        [Theory]
        // Les trois cas du signalement.
        [InlineData("Tengo doce años. Je n'ai pas le ñ sur mon clavier, je l'ai copié. Comment je fais ?", "Tengo doce años")]
        [InlineData("La última. Entonces hablé. Otra frase: ayer yo hací mis deberes y fue al cine.", "La última")]
        [InlineData("Es la novela picaresca. ¿Y el Lazarillo es la primera?", "Es la novela picaresca")]
        // Le « ¿ » espagnol ouvre la question sans point avant.
        [InlineData("Es la novela picaresca ¿y el Lazarillo?", "Es la novela picaresca")]
        [InlineData("[Nous sommes le 29 novembre] Es la novela picaresca. Pourquoi on dit picaresca ?", "Es la novela picaresca")]
        public void Espagnol_reponse_puis_reste_rappel(string message, string attendue)
        {
            Assert.Equal(attendue, ReponseCourte.ReponseAvantQuestion(message, ProfEspagnol));
            Assert.False(ReponseCourte.Concerne(message, ProfEspagnol));
            Assert.Contains("Puis réponds au reste", ReponseCourte.RappelAvecQuestion(attendue));
        }

        [Theory]
        // Une question en tête, une non-réponse (liste de #100 jointe à celle de #87), un nombre (#85).
        [InlineData("¿Cómo se dice année? Je sais pas.")]
        [InlineData("Hola. ¿Qué hacemos hoy?")]
        [InlineData("Vale. Y después ¿qué?")]
        [InlineData("No sé. ¿Me ayudas?")]
        [InlineData("Comment je fais. Je trouve pas le ñ ?")]
        [InlineData("Oui. Et après ?")]
        [InlineData("12. Tu peux m'en donner un autre ?")]
        [InlineData("Tengo 12 años. Comment je fais ?")]
        // Une suite sans « ? » courte : c'est l'ancien rappel (Concerne) qui part, pas celui-ci.
        [InlineData("Fui. Tu peux m'en donner une autre")]
        public void Espagnol_pas_de_rappel(string message)
        {
            Assert.Null(ReponseCourte.ReponseAvantQuestion(message, ProfEspagnol));
        }

        [Fact]
        public void Un_seul_rappel_par_message()
        {
            // Courte suite sans « ? » : l'ancien rappel seul.
            Assert.True(ReponseCourte.Concerne("Fui. Tu peux m'en donner une autre", ProfEspagnol));
            // Message de plus de 60 mots : rien.
            var long_ = "La última. " + string.Join(" ", Enumerable.Repeat("palabra", 60)) + " ?";
            Assert.Null(ReponseCourte.ReponseAvantQuestion(long_, ProfEspagnol));
        }

        [Theory]
        [InlineData("agent-espagnol", "Tengo doce años. Je n'ai pas le ñ sur mon clavier, je l'ai copié. Comment je fais ?")]
        [InlineData("agent-llcer-espagnol", "Comment on tape le tilde sur un ordi ?")]
        [InlineData("agent-espagnol", "je trouve pas le ñ")]
        public void Clavier_fait(string slug, string message)
        {
            Assert.True(ClavierEspagnol.Concerne(slug, message));
            Assert.Contains("appui long sur « n »", ClavierEspagnol.Fait);
            Assert.Contains("Alt maintenu + 164 AVEC LE PAVÉ NUMÉRIQUE", ClavierEspagnol.Fait);
            Assert.Contains("Alt+165 pour Ñ", ClavierEspagnol.Fait);
            Assert.Contains("copier-coller « ñ » ou ajouter le clavier espagnol", ClavierEspagnol.Fait);
            Assert.Contains("Option + n, PUIS n", ClavierEspagnol.Fait);
            Assert.Contains("JAMAIS « n », « ni », « nn »", ClavierEspagnol.Fait);
        }

        [Theory]
        [InlineData("agent-anglais", "Je n'ai pas le ñ sur mon clavier.")]
        [InlineData("agent-francais", "Je trouve pas les accents sur le clavier.")]
        [InlineData(null, "je trouve pas le ñ")]
        [InlineData("agent-espagnol", "Tengo doce años.")]
        [InlineData("agent-espagnol", "El año pasado fui a España. Je n'ai pas de frère.")]
        public void Clavier_pas_de_fait(string? slug, string message)
        {
            Assert.False(ClavierEspagnol.Concerne(slug, message));
        }

        [Fact]
        public void Une_reponse_seule_garde_l_ancien_rappel()
        {
            Assert.True(ReponseCourte.Concerne("Sous une feuille.", Prof));
            Assert.Null(ReponseCourte.ReponseAvantQuestion("Sous une feuille.", Prof));
        }
    }
}
