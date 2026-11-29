using SchoolWebApp.Api.Builders.impl;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// RETEST KO #83 (Adam, 29/11/2026, CE1, élève 26) : dictée « loup. feuille. jardin. », copie tapée « lou jarden ».
    /// 1re correction : « jarden » non cité. Réécriture « loup feuille jarden » : « Tu as bien corrigé jardin et
    /// feuille. Pour loup, il manque encore le p » — jarden félicité, loup (juste) dit faux.
    /// </summary>
    public class DicteeReecritureTests
    {
        private const string Dicte = "loup. feuille. jardin.";
        private const string Copie = "lou jarden";

        [Fact]
        public void Premiere_correction_la_liste_a_reprendre_nomme_jardin()
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionAuTour(Dicte, Copie, francais: true, Copie);

            Assert.NotNull(faits);
            Assert.Contains("« jardin » : mal écrit (« jarden »)", faits);
            Assert.Contains("À reprendre, TOUS (3) : « loup », « feuille », « jardin »", faits);
        }

        [Fact]
        public void La_reecriture_d_Adam_loup_juste_jarden_toujours_faux()
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionAuTour(Dicte, Copie, francais: true, "loup feuille jarden");

            Assert.NotNull(faits);
            Assert.Contains("« loup » : bien écrit", faits);
            Assert.Contains("« feuille » : bien écrit", faits);
            Assert.Contains("« jardin » : TOUJOURS MAL ÉCRIT (« jarden »)", faits);
            Assert.Contains("Encore faux : « jardin ».", faits);
            // Les faits de la première copie ne partent plus : plus de « p » muet manquant à « loup ».
            Assert.DoesNotContain("il a écrit « lou »", faits);
            Assert.DoesNotContain("mal écrit (« lou »)", faits);
        }

        [Fact]
        public void Une_reecriture_partielle_ne_dit_pas_les_autres_mots_oublies()
        {
            var faits = EcartsDictee.Reecriture(Dicte, Copie, "jardin");

            Assert.NotNull(faits);
            Assert.Contains("« jardin » : bien écrit", faits);
            Assert.DoesNotContain("loup", faits);
            Assert.DoesNotContain("oubli", faits);
        }

        [Theory]
        [InlineData("je sais pas")]
        [InlineData("c'est quoi le mot 2 ?")]
        [InlineData("oui")]
        [InlineData("lou jarden")]
        [InlineData("")]
        public void Un_message_qui_n_est_pas_une_reecriture_garde_les_faits_de_la_copie(string message)
        {
            Assert.Null(EcartsDictee.Reecriture(Dicte, Copie, message));
            Assert.Equal(
                ChatViewModelBuilder.FaitsDeCorrectionAuTour(Dicte, Copie, true, null),
                ChatViewModelBuilder.FaitsDeCorrectionAuTour(Dicte, Copie, true, message));
        }

        [Fact]
        public void Copie_numerotee_les_numeros_restent_avec_la_reecriture()
        {
            const string phrase = "Le petit chat dort sur le lit.";
            var faits = ChatViewModelBuilder.FaitsDeCorrectionAuTour(phrase, "Le peti chat dor sur le lit.", true, "petit dort");

            Assert.NotNull(faits);
            Assert.Contains("LES ÉCARTS NUMÉROTÉS AU TABLEAU", faits);
            Assert.Contains("« petit » : bien écrit", faits);
            Assert.Contains("« dort » : bien écrit", faits);
        }
    }
}
