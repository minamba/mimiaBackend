using SchoolWebApp.Api.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #81 (Adam, CE1 / Anglais / « Se présenter ») : Marine pose ses questions en anglais, l'élève répond en
    /// français, et chaque réponse était félicitée. Le fait du tour dit au professeur que la réponse est en français.
    /// Fonctions pures : aucune base.
    /// </summary>
    public class RepetitionEnLangueReponseEnFrancaisTests
    {
        private static string? Fait(string eleve, string prof, string slug = "agent-anglais") =>
            RepetitionEnLangue.FaitReponseEnFrancais(slug, new List<string?> { prof }, eleve);

        [Theory]
        // Les trois tours du signalement.
        [InlineData("Je m'appelle Adam", "On va faire ça en anglais ! [EN]My name is Marine. What's your name?[/EN]")]
        [InlineData("sept ans", "Nice to meet you, Adam! [EN]How old are you?[/EN]")]
        [InlineData("bleu", "[EN]What's your favourite colour?[/EN]")]
        // Variantes.
        [InlineData("oui", "[EN]Do you have a pet, Adam?[/EN]")]
        [InlineData("j'habite à Paris", "Good! [EN]Where do you live?[/EN]")]
        [InlineData("7 ans", "How old are you?")]
        [InlineData("Adam, je m'appelle Adam", "Adam, what's your name?")]
        [InlineData("Je m'appelle Zoé", "[EN]What's your name?[/EN]")]
        // v3 : « six » et « an » sont neutres, mais la phrase française déclenche toujours.
        [InlineData("J'ai six ans", "[EN]How old are you?[/EN]")]
        [InlineData("un an", "[EN]How old are you?[/EN]")]
        public void Reponse_en_francais_a_une_question_en_anglais(string eleve, string prof)
        {
            var fait = Fait(eleve, prof);
            Assert.NotNull(fait);
            Assert.Contains("FRANÇAIS", fait);
            Assert.Contains("NE POSE PAS ta question suivante", fait);
        }

        [Fact]
        public void Le_fait_donne_le_mot_anglais_connu()
        {
            Assert.Contains("« sept » = seven", Fait("sept ans", "[EN]How old are you?[/EN]"));
            Assert.Contains("« bleu » = blue", Fait("bleu", "[EN]What's your favourite colour?[/EN]"));
        }

        [Theory]
        // Réponses en anglais, ou d'aucune langue : au professeur de juger.
        [InlineData("I live in Paris", "[EN]Where do you live?[/EN]")]
        [InlineData("My name is Adam", "[EN]What's your name?[/EN]")]
        [InlineData("seven", "[EN]How old are you?[/EN]")]
        [InlineData("I am seven", "[EN]How old are you?[/EN]")]
        [InlineData("blue", "[EN]What's your favourite colour?[/EN]")]
        [InlineData("Adam", "[EN]What's your name?[/EN]")]
        [InlineData("Paris", "[EN]Where do you live?[/EN]")]
        [InlineData("7", "[EN]How old are you?[/EN]")]
        [InlineData("yes", "[EN]Do you have a pet?[/EN]")]
        // Contrôle d'Omar (29/11) : un prénom ou une ville accentués sont une bonne réponse, pas du français.
        [InlineData("Zoé", "[EN]What's your name?[/EN]")]
        [InlineData("Léa", "[EN]What's your name?[/EN]")]
        [InlineData("Chloé", "[EN]What's your name?[/EN]")]
        [InlineData("Inès", "[EN]What's your name?[/EN]")]
        [InlineData("Orléans", "[EN]Where do you live?[/EN]")]
        [InlineData("orange", "[EN]What's your favourite colour?[/EN]")]
        [InlineData("rose", "[EN]What's your favourite colour?[/EN]")]
        // Contrôle d'Omar v2 (29/11) : « six » et « an » sont aussi des mots anglais.
        [InlineData("six", "[EN]How old are you?[/EN]")]
        [InlineData("six", "[EN]How many cats do you have?[/EN]")]
        [InlineData("an elephant", "[EN]What's your favourite animal?[/EN]")]
        // Sa dernière question est en français, ou il permet le français, ou il demande le sens.
        [InlineData("bleu", "[EN]Blue[/EN]. Comment dit-on ta couleur préférée ?")]
        [InlineData("je m'appelle Adam", "Et toi, comment tu t'appelles ?")]
        [InlineData("je m'appelle Adam", "[EN]What's your name?[/EN] Tu peux répondre en français si tu veux.")]
        [InlineData("ça veut dire quel âge as-tu", "[EN]How old are you?[/EN] Qu'est-ce que ça veut dire ?")]
        // Pas une question.
        [InlineData("bleu", "[EN]Blue[/EN] is a colour.")]
        // Sa réponse est une question.
        [InlineData("ça veut dire quoi ?", "[EN]How old are you?[/EN]")]
        public void Pas_de_fait(string eleve, string prof)
        {
            Assert.Null(Fait(eleve, prof));
        }

        [Fact]
        public void Pas_de_fait_pour_un_professeur_qui_n_enseigne_pas_l_anglais()
        {
            Assert.Null(Fait("sept ans", "How old are you?", slug: "agent-francais"));
        }
    }
}
