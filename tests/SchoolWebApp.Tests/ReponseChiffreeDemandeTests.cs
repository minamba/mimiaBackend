using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #85 : une réponse chiffrée suivie d'une demande ou d'une question (« 7. Tu peux m'en donner un plus
    /// dur ? ») reçoit un complément qui fait donner le verdict sur CETTE réponse avant de répondre à la demande. Une
    /// réponse seule ne reçoit rien de plus (aucun jeton ajouté).
    /// </summary>
    public class ReponseChiffreeDemandeTests
    {
        [Theory]
        // Les deux cas du signalement et du commentaire.
        [InlineData("7. Tu peux m'en donner un plus dur, en deux étapes ?")]
        [InlineData("10. Maintenant donne-moi un petit problème à résoudre.")]
        [InlineData("Ça fait 2 euros 50. Question : un cube, ça a bien 4 faces ?")]
        // Voisins : autres verbes, sans ponctuation, sans accents, en lettres.
        [InlineData("sept pose moi un autre calcul")]
        [InlineData("12 encore un stp")]
        [InlineData("c'est 9, tu pourrais m'expliquer la retenue")]
        [InlineData("huit ! un plus difficile")]
        [InlineData("15 [Nous sommes le 19 septembre] propose-moi une autre")]
        public void Reponse_puis_demande_complement(string message)
        {
            var sansVerdict = ReponseChiffree.SiDemande(message, avecVerdict: false);
            Assert.Contains("IL A AUSSI DEMANDÉ OU POSÉ AUTRE CHOSE", sansVerdict);
            Assert.Contains("TON DERNIER message", sansVerdict);
            Assert.Contains("jamais celle d'un tour précédent", sansVerdict);

            var avecVerdict = ReponseChiffree.SiDemande(message, avecVerdict: true);
            Assert.Contains("COMMENCE par le verdict ci-dessus", avecVerdict);
            Assert.DoesNotContain("TON DERNIER message", avecVerdict);
        }

        [Theory]
        // Réponse seule : rien de plus.
        [InlineData("7")]
        [InlineData("7 billes")]
        [InlineData("Ça fait 2 euros 50.")]
        [InlineData("c'est sept je crois")]
        [InlineData("je dis 12")]
        [InlineData("deux dizaines et 3 unités")]
        [InlineData("c'est encore 7")]
        // Sans nombre : pas une réponse chiffrée (le rappel ne part pas non plus).
        [InlineData("Tu peux m'en donner un plus dur ?")]
        [InlineData("donne-moi un problème")]
        [InlineData("")]
        [InlineData(null)]
        // Un nombre ou une question seulement dans un fait de l'application entre crochets.
        [InlineData("oui [Nous sommes le 19 septembre ?]")]
        [InlineData("7 [question ?]")]
        public void Sans_demande_rien(string? message)
        {
            Assert.Equal(string.Empty, ReponseChiffree.SiDemande(message, avecVerdict: false));
            Assert.Equal(string.Empty, ReponseChiffree.SiDemande(message, avecVerdict: true));
        }

        [Fact]
        public void Les_rappels_existants_ne_changent_pas()
        {
            Assert.StartsWith("[SA RÉPONSE CONTIENT UN RÉSULTAT. AVANT de dire", ReponseChiffree.RappelPour("7. Tu peux m'en donner un autre ?"));
            Assert.DoesNotContain("IL A AUSSI", ReponseChiffree.RappelPour("7. Tu peux m'en donner un autre ?"));
        }
    }
}
