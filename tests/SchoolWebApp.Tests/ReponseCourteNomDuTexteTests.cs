using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #80 (Adam, CE1 / Français / compréhension) : « comment s'appelle le petit chat de Léo ? » sur le texte au
    /// tableau « Léo a un petit chat noir. Il s'appelle Minou… » ; l'élève répond « Noir », Adrien : « tu as bien repéré une
    /// partie du mot ». Le fait du tour dit au professeur que « Noir » n'est aucun des noms du texte, ni un morceau de l'un
    /// d'eux. Fonctions pures : aucune base.
    /// </summary>
    public class ReponseCourteNomDuTexteTests
    {
        private const string Texte =
            "[ARDOISE]\nLe petit chat noir\n\nLéo a un petit chat noir. Il s'appelle Minou.\n"
            + "Tous les matins, Minou dort sur le lit de Léo.\n[/ARDOISE]";

        private const string Question = "D'accord Adam, on lit un petit texte. Lis-le bien :\n\n" + Texte
            + "\n\nPremière question : comment s'appelle le petit chat de Léo ?";

        private static string? Fait(string eleve, params string?[] prof) =>
            ReponseCourte.FaitNomDuTexte(eleve, prof.LastOrDefault(), prof);

        [Fact]
        public void Le_tour_du_signalement_noir_n_est_pas_un_morceau_de_minou()
        {
            var fait = Fait("Noir", "Bonjour Adam !", Question);
            Assert.NotNull(fait);
            Assert.Contains("sa réponse « Noir » n'est aucun des noms du texte au tableau (Minou, Léo)", fait);
            Assert.Contains("sa réponse est FAUSSE", fait);
            Assert.Contains("sans « une partie du mot »", fait);
            Assert.Contains("« noir » est une couleur", fait);
            Assert.Contains("sans lui dire le nom", fait);
        }

        [Theory]
        [InlineData("il s'appelle noir", "« noir » est une couleur")]
        [InlineData("Le petit chat de Léo s'appelle Noir", "« noir » est une couleur")]
        [InlineData("dort", "« dort » est dans le texte")]
        [InlineData("Pompon", "Ce n'est pas un mot du texte.")]
        public void D_autres_reponses_fausses(string eleve, string attendu)
        {
            var fait = Fait(eleve, Question);
            Assert.NotNull(fait);
            Assert.Contains(attendu, fait);
        }

        [Fact]
        public void Le_tableau_d_un_message_plus_haut_compte()
        {
            Assert.NotNull(Fait("Noir", Question, "Pas encore. Relis la deuxième phrase. Comment s'appelle le petit chat de Léo ?"));
        }

        [Theory]
        [InlineData("Minou")]
        [InlineData("c'est minou")]
        [InlineData("Min")]
        [InlineData("Minouu")]
        [InlineData("Mimou")]
        [InlineData("Léo")]
        [InlineData("Noir ?")]
        public void Rien_pour_la_bonne_reponse_ou_presque(string eleve)
        {
            Assert.Null(Fait(eleve, Question));
        }

        [Theory]
        [InlineData("Et toi, comment s'appelle ton chat ?")]
        [InlineData("Comment s'appelle cette histoire ?")]
        [InlineData("Comment s'appelle l'animal de Léo ?")]
        [InlineData("De quelle couleur est le chat de Léo ?")]
        [InlineData("Comment s'appelle le chat ? Et où dort-il ?")]
        public void Rien_quand_la_question_ne_demande_pas_un_nom_du_texte(string question)
        {
            Assert.Null(Fait("noir", Texte + "\n" + question));
        }

        [Fact]
        public void Rien_sans_un_texte_qui_donne_un_nom()
        {
            Assert.Null(Fait("noir", "[ARDOISE]\nLe chat noir dort sur le lit.\n[/ARDOISE]\nComment s'appelle le chat ?"));
            Assert.Null(Fait("noir", "Léo a un petit chat noir. Il s'appelle Minou. Comment s'appelle le chat de Léo ?"));
        }

        [Fact]
        public void Le_rappel_commun_parle_aussi_des_reponses_fausses()
        {
            Assert.Contains("« une partie du mot »", ReponseCourte.Rappel);
            Assert.Contains("ta réponse COMMENCE par « Oui »", ReponseCourte.Rappel);
        }
    }
}
