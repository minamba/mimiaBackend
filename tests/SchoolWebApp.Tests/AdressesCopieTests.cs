using SchoolWebApp.Domain.Emails;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>Les adresses en copie d'un parent (Camara, 13/12/2026) : la règle partagée par « Mon compte » et l'admin.</summary>
    public class AdressesCopieTests
    {
        [Fact]
        public void Deux_adresses_valides_sont_retenues_dans_l_ordre()
        {
            var (adresses, erreur) = AdressesCopie.Valider([" papa@exemple.fr ", "mamie@exemple.com"], "maman@exemple.fr");

            Assert.Null(erreur);
            Assert.Equal(["papa@exemple.fr", "mamie@exemple.com"], adresses);
        }

        [Fact]
        public void Les_cases_vides_suppriment_sans_erreur()
        {
            var (adresses, erreur) = AdressesCopie.Valider(["", null, "  "], "maman@exemple.fr");

            Assert.Null(erreur);
            Assert.Empty(adresses);
        }

        [Fact]
        public void Trois_adresses_sont_refusees()
        {
            var (_, erreur) = AdressesCopie.Valider(["a@exemple.fr", "b@exemple.fr", "c@exemple.fr"], "maman@exemple.fr");
            Assert.NotNull(erreur);
        }

        [Theory]
        [InlineData("pas-une-adresse")]
        [InlineData("a@b")]
        [InlineData("a b@exemple.fr")]
        [InlineData("@exemple.fr")]
        [InlineData("a@@exemple.fr")]
        public void Une_adresse_mal_formee_est_refusee(string saisie)
        {
            var (_, erreur) = AdressesCopie.Valider([saisie], "maman@exemple.fr");
            Assert.NotNull(erreur);
        }

        [Fact]
        public void L_adresse_du_compte_et_les_doublons_sont_refuses_sans_tenir_compte_de_la_casse()
        {
            Assert.NotNull(AdressesCopie.Valider(["MAMAN@exemple.fr"], "maman@exemple.fr").Erreur);
            Assert.NotNull(AdressesCopie.Valider(["papa@exemple.fr", "Papa@Exemple.fr"], "maman@exemple.fr").Erreur);
        }

        [Fact]
        public void Les_destinataires_commencent_par_le_compte_sans_doublon_ni_vide()
        {
            var liste = AdressesCopie.Destinataires("maman@exemple.fr", "papa@exemple.fr", null, "MAMAN@exemple.fr", " ");

            Assert.Equal(["maman@exemple.fr", "papa@exemple.fr"], liste);
        }
    }
}
