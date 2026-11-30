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
            Assert.Contains("« jardin » : mal écrit (« jarden » — rien ne manque : il a écrit « e » à la place de « i »)", faits);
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

        // Contrôle d'Omar (#83 sur lot 4) : une question faite de mots dictés n'est pas une réécriture.
        [Theory]
        [InlineData("c'est le mot lit ?")]
        [InlineData("le chat ?")]
        [InlineData("comment on écrit petit ?")]
        [InlineData("comment on écrit petit")]
        [InlineData("est-ce que le chat dort")]
        public void Dictee_phrase_une_question_n_est_pas_une_reecriture(string message)
        {
            const string phrase = "Le petit chat dort sur le lit.";
            const string copie = "Le peti chat dor sur le lit.";
            Assert.Null(EcartsDictee.Reecriture(phrase, copie, message));
            Assert.Equal(
                ChatViewModelBuilder.FaitsDeCorrectionAuTour(phrase, copie, true, null),
                ChatViewModelBuilder.FaitsDeCorrectionAuTour(phrase, copie, true, message));
        }

        // Contrôle d'Omar (#83 sur lot 4) : au tour de réécriture, la consigne #58 v5 part, en dernier.
        [Fact]
        public void La_reecriture_garde_la_consigne_des_lettres_muettes_en_dernier()
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionAuTour(Dicte, Copie, true, "loup feuille jarden");

            Assert.NotNull(faits);
            Assert.EndsWith(LettresMuettes.Consigne, faits);
        }

        // Contrôle d'Omar (#83 sur lot 4) : « deux zamis » réécrit → le fait de liaison est calculé sur la réécriture.
        [Fact]
        public void La_reecriture_deux_zamis_donne_le_fait_de_liaison()
        {
            const string dicte = "deux amis";
            const string reecrit = "deux zamis";
            Assert.NotNull(EcartsDictee.Reecriture(dicte, "deu zamis", reecrit));

            var faits = ChatViewModelBuilder.FaitsDeCorrectionAuTour(dicte, "deu zamis", true, reecrit);
            var liaison = LettresMuettes.FaitDesLiaisons(dicte, reecrit);

            Assert.NotNull(faits);
            Assert.NotNull(liaison);
            Assert.Contains(liaison!, faits);
            Assert.EndsWith(LettresMuettes.Consigne, faits);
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
