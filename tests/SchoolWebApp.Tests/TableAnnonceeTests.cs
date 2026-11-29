using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #84 (CE1, calcul mental) : « Ta table de 2 : 2 fois 5, ça fait combien ? » se lisait « 2 : 2 fois 5 »
    /// (le « : » pris pour une division) → question illisible, aucun verdict, réponse non protégée, et Nora a dit
    /// « 2 fois 5 ça fait 10, pas 12 » dès la 1re erreur. Le numéro de la table et ses deux-points sont maintenant sautés.
    /// </summary>
    public class TableAnnonceeTests
    {
        private const string Signalement = "Ta table de 2 : 2 fois 5, ça fait combien ?\n[ARDOISE]2 × 5 = ?[/ARDOISE]";

        [Theory]
        [InlineData(Signalement)]
        [InlineData("[ARDOISE]2 × 5 = ?[/ARDOISE]\nTa table de 2 : 2 fois 5, ça fait combien ?")]
        [InlineData("Ta table de 2 : 2 fois 5, ça fait combien ?")]
        [InlineData("On révise la table de 2 : 2 × 5 = ?")]
        [InlineData("Table du 2 : 2 fois 5 ?")]
        [InlineData("Les tables de 2 : combien font 2 fois 5 ?")]
        public void Le_calcul_apres_la_table_est_juge(string question)
        {
            var faux = CalculAuTableau.Juger(new[] { question }, "12");
            Assert.NotNull(faux);
            Assert.Equal(CalculAuTableau.Jugement.Faux, faux!.Jugement);
            Assert.Equal("10", faux.Attendu);

            Assert.Equal(CalculAuTableau.Jugement.Juste, CalculAuTableau.Juger(new[] { question }, "10")!.Jugement);
            Assert.Equal(10m, CalculAuTableau.ReponseCherchee(new[] { question }, "12")!.Value.Valeur);
        }

        [Fact]
        public void Table_de_division_lue_apres_les_deux_points()
        {
            var v = CalculAuTableau.Juger(new[] { "Ta table de 8 : 8 : 2 = ?" }, "4");
            Assert.Equal(CalculAuTableau.Jugement.Juste, v!.Jugement);
        }

        [Theory]
        // Contre-cas : le « : » d'un intitulé qui n'est pas une table reste illisible comme avant.
        [InlineData("Question 2 : 6 : 3 = ?")]
        [InlineData("Exercice 2 : 2 fois 5, ça fait combien ?")]
        // « de 2 » sans le mot « table » : rien ne change.
        [InlineData("Un paquet de 2 : 2 fois 5, ça fait combien ?")]
        public void Sans_table_rien_ne_change(string question)
        {
            Assert.Null(CalculAuTableau.Juger(new[] { question }, "12"));
        }

        [Fact]
        public void La_phrase_du_signalement_est_retiree()
        {
            var attendue = CalculAuTableau.ReponseCherchee(new[] { Signalement }, "12")!.Value.Valeur;
            var garde = ReponseNonDonnee.Retirer(
                "2 fois 5 ça fait 10, pas 12. Compte avec tes doigts : deux mains de 5, combien ça fait en tout ?",
                attendue, out var retraits);

            Assert.Equal(1, retraits);
            Assert.DoesNotContain("10", garde);
            Assert.Contains("Compte avec tes doigts", garde);
        }
    }
}
