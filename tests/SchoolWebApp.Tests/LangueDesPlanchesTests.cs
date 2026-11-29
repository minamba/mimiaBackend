using SchoolWebApp.Api.Workers;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LE CODE INFORMATIQUE N'EST PAS UNE LANGUE (29/11/2026) : la planche « Un programme structuré en sous-programmes »
    /// était écartée, ses noms de fonctions pris pour une langue étrangère. Ils sont retirés avant la question.
    /// </summary>
    public class LangueDesPlanchesTests
    {
        [Fact]
        public void Les_noms_de_fonctions_sont_retires_et_le_francais_reste()
        {
            const string legendes = "programme principal, sous-programme, appel, commentaire, # Gestion du feu, "
                + "allumer_feu(), allumer_feu, attendre(), attendre, lire_capteur(), lire_capteur, retour";

            var reste = DescriptionPlanchesWorker.SansCodeInformatique(legendes);

            Assert.DoesNotContain("allumer_feu", reste);
            Assert.DoesNotContain("lire_capteur", reste);
            Assert.DoesNotContain("attendre()", reste);
            Assert.Contains("programme principal", reste);
            Assert.Contains("# Gestion du feu", reste);
            Assert.Contains("retour", reste);
        }

        [Theory]
        [InlineData("le cycle de vie de la plante, la graine, la fleur")]
        [InlineData("noyau, membrane, cytoplasme")]
        public void Une_legende_sans_code_ne_change_pas(string legendes)
        {
            Assert.Equal(legendes, DescriptionPlanchesWorker.SansCodeInformatique(legendes));
        }
    }
}
