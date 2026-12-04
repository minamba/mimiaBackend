using SchoolWebApp.Api.Builders.impl;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #131 (Adam, 04/12/2026, CE1, Adrien) : dictée « sac. nez. pain. », copie tapée « sa ne pain ».
    /// Le professeur : « dans « sac », après le son « sa », il y a une lettre qu'on n'entend jamais ». Faux : « sac »
    /// se dit « sak ». Seul « nez » partait en fait (z muet) ; le code dit maintenant aussi que le « c » de « sac »
    /// S'ENTEND. Cas figé = la copie exacte du fil d'Adam (fil-ce1-dictee-121.txt).
    /// </summary>
    public class Signalement131FinSonoreTests
    {
        private const string Dicte = "sac.\nnez.\npain.";
        private const string Copie = "sa ne pain";

        [Fact]
        public void Cas_fige_sac_ecrit_sa_le_c_s_entend()
        {
            var fait = LettresMuettes.FaitDesFinsQuiSEntendent(Dicte, Copie);

            Assert.NotNull(fait);
            Assert.Contains("« sac » : il a écrit « sa » ; le « c » final S'ENTEND : on entend « k »", fait);
            Assert.DoesNotContain("« nez »", fait);
            Assert.DoesNotContain("« pain »", fait);
        }

        [Fact]
        public void Cas_fige_nez_reste_muet_et_sac_n_est_pas_dit_muet()
        {
            var muettes = (LettresMuettes.Fait(Dicte, Copie) ?? string.Empty)
                + (LettresMuettes.FaitDesMotsDictes(Dicte, Copie) ?? string.Empty);

            Assert.Contains("nez", muettes);
            Assert.DoesNotContain("sac", muettes);
        }

        [Fact]
        public void Faits_du_tour_de_correction_portent_la_fin_sonore_avant_la_consigne()
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionAuTour(Dicte, Copie, francais: true, Copie);

            Assert.NotNull(faits);
            Assert.Contains("DERNIÈRES LETTRES QUI S'ENTENDENT", faits);
            Assert.Contains("« sac »", faits);
            Assert.EndsWith(LettresMuettes.Consigne, faits);
        }

        [Fact]
        public void Hors_francais_rien()
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionAuTour(Dicte, Copie, francais: false, Copie);

            Assert.True(faits is null || !faits.Contains("S'ENTENDENT"));
        }

        [Theory]
        [InlineData("mur.", "mu", "r", "r")]
        [InlineData("bol.", "bo", "l", "l")]
        [InlineData("chef.", "ché", "f", "f")]
        [InlineData("lac.", "la", "c", "k")]
        [InlineData("sac.", "sak", "c", "k")]
        public void Autres_mots_surs(string dicte, string copie, string lettre, string son)
        {
            var fait = LettresMuettes.FaitDesFinsQuiSEntendent(dicte, copie);

            Assert.NotNull(fait);
            Assert.Contains($"le « {lettre} » final S'ENTEND : on entend « {son} »", fait);
        }

        [Theory]
        [InlineData("sac. nez. pain.", "sac nez pain")] // tout juste
        [InlineData("chat.", "cha")]                    // t muet : pas une fin sonore
        [InlineData("cahier.", "cahie")]                // r muet, hors lexique
        [InlineData("sacs.", "sac")]                    // pluriel : le s est muet, autre fait
        [InlineData("riz.", "ri")]                      // z muet
        [InlineData("sac.", "")]                        // pas de copie
        public void Rien_hors_des_mots_surs_a_fin_sonore(string dicte, string copie)
        {
            Assert.Null(LettresMuettes.FaitDesFinsQuiSEntendent(dicte, copie));
        }
    }
}
