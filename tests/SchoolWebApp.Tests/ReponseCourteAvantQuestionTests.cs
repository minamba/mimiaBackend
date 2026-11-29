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

        [Fact]
        public void Une_reponse_seule_garde_l_ancien_rappel()
        {
            Assert.True(ReponseCourte.Concerne("Sous une feuille.", Prof));
            Assert.Null(ReponseCourte.ReponseAvantQuestion("Sous une feuille.", Prof));
        }
    }
}
