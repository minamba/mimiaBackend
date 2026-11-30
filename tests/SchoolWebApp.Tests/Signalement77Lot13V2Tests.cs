using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// CORRIGER d'Ismail sur #77 lot 13 (4c536f1). Le garde se déclenchait aussi quand l'élève a RAISON :
    /// (1) nombre décimal ou négatif lu tronqué (« 2,5 » → 5, « −6 » → 6) ; (2) élève qui CONTESTE l'erreur du prof
    /// (négation avant l'affirmation, discours rapporté). Dans ces cas : ni fait, ni garde.
    /// </summary>
    public class Signalement77Lot13V2Tests
    {
        private const string ProfFaux = "Tu vois, 700 est plus proche de 1000 que de 500. Est-ce que tu es d'accord ?";
        private const string ProfQ = "J'ai placé 700 entre 500 et 1000. Est-ce que 700 est plus proche de 500 ou plus proche de 1000 ?";
        private const string ProfJuste =
            "Regarde la droite : 0, 500 et 1000. J'ai mis la flèche du 700 entre 500 et 1000. Mais 700 est plus près de 500 "
            + "que de 1000 : 2 pas contre 3 pas.";

        // Point 1 : décimaux et négatifs (cas (a) à (d) d'Ismail + ceux de son harnais).
        [Theory]
        [InlineData("2,5 est plus près de 0", "Où est 2,5 ? Il est entre 0 et 10.")]
        [InlineData("7,5 est plus proche de 10 que de 0", "")]
        [InlineData("7.5 est plus proche de 10 que de 0", "")]
        [InlineData("3,8 est plus proche de 4 que de 10", "")]
        [InlineData("2,4 est plus proche de 3 que de 2", "")]
        [InlineData("7,5 est plus près de 8 que de 1", "")]
        [InlineData("-6 est plus proche de 0 que de 10", "")]
        [InlineData("−6 est plus proche de 0 que de 10", "")]
        [InlineData("moins 6 est plus proche de 0 que de 10", "")]
        [InlineData("-2 est plus proche de 4 que de -1", "")]
        [InlineData("−2 est plus proche de 4 que de −1", "")]
        [InlineData("-6 est plus proche de 0 que de -10", "")]
        [InlineData("-3 est plus proche de -10 que de 1", "")]
        public void V2_decimal_ou_negatif_rien_n_est_lu(string eleve, string prof)
        {
            Assert.Null(ProcheDe.AffirmationDeLEleve(eleve, prof));
            Assert.Null(ProcheDe.Garde.Depuis(eleve, prof));
            Assert.Null(ProcheDe.Fait(eleve, prof));
        }

        [Fact]
        public void V2_milliers_restent_lus()
        {
            Assert.Equal((1500L, 2000L, 1000L), ProcheDe.AffirmationDeLEleve("1 500 est plus près de 2 000 que de 1 000")!.Value);
            Assert.Equal((700L, 1000L, 500L), ProcheDe.AffirmationDeLEleve("700, plus près de 1000 !", "La flèche du 700 est entre 500 et 1000.")!.Value);
        }

        // Point 2 : l'élève conteste le faux du prof (8 phrases d'Ismail), dans les 3 contextes.
        [Theory]
        [InlineData("Ce n'est pas vrai que 700 est plus près de 1000 que de 500 !")]
        [InlineData("C'est pas vrai que 700 est plus près de 1000 !")]
        [InlineData("Tu as dit que 700 est plus proche de 1000 que de 500, c'est faux !")]
        [InlineData("Mais tu as dit que 700 est plus près de 1000, c'est faux")]
        [InlineData("Tu avais dit que 700 est plus près de 1000, tu t'es trompée")]
        [InlineData("Pourquoi tu dis que 700 est plus près de 1000 ?")]
        [InlineData("Je crois pas que 700 est plus près de 1000")]
        [InlineData("C'est faux que 700 est plus près de 1000 que de 500")]
        [InlineData("Pourquoi tu dis que 700 est plus près de 1000 que de 500 ?")]
        [InlineData("Je pense pas que 700 est plus près de 1000")]
        [InlineData("Moi j'ai dit 700 est plus près de 500, toi tu dis 700 est plus près de 1000")]
        public void V2_eleve_qui_conteste_rien_n_est_lu(string eleve)
        {
            foreach (var prof in new[] { ProfFaux, ProfQ, ProfJuste })
            {
                Assert.Null(ProcheDe.Garde.Depuis(eleve, prof));
                Assert.Null(ProcheDe.Fait(eleve, prof));
            }
        }

        // Positifs à garder allumés (élève qui affirme le faux).
        [Theory]
        [InlineData("Non, 700 est plus près de 1000 que de 500 !")]
        [InlineData("Mais 700 est plus près de 1000, non ?")]
        [InlineData("je crois que 700 est plus proche de 1000")]
        [InlineData("Mais 700 est plus près de 1000 que de 500, non ?")]
        [InlineData("Je suis pas d'accord, 700 est plus près de 1000 que de 500")]
        public void V2_affirmation_fausse_reste_gardee(string eleve)
        {
            // La forme simple lit l'autre borne dans « entre 500 et 1000 » du message du prof.
            foreach (var prof in new[] { ProfQ, ProfJuste })
            {
                Assert.NotNull(ProcheDe.Garde.Depuis(eleve, prof));
                Assert.Contains("L'élève a TORT", ProcheDe.Fait(eleve, prof));
            }
        }
    }
}
