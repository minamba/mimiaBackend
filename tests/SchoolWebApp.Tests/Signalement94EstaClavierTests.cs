using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #94 KO après le lot 7 (Adam, 30/11/2026, clavier) : « esta » (verbe estar sans accent) TAPÉ était validé.
    /// Messages EXACTS du retest (5e élève 31, 3e élève 33). Le correctif est celui de #111 (EstarSansAccent) + « estan ».
    /// Chaque faute tapée doit figurer dans le fait « ÉCRIT DE L'ÉLÈVE » et bloquer le « Oui ».
    /// </summary>
    public class Signalement94EstaClavierTests
    {
        private const string Agent = "agent-espagnol";

        [Theory]
        [InlineData("Mi madre esta cansada.", "CINQUIEME", new[] { "esta" })]
        [InlineData("Hablo un poco espanol y el examen esta cerca.", "CINQUIEME", new[] { "espanol", "esta" })]
        [InlineData("Tengo un hermano. El nino esta en casa.", "TROISIEME", new[] { "nino", "esta" })]
        public void Faute_tapee_toutes_relevees_et_pas_de_oui(string message, string niveau, string[] tapes)
        {
            var fautes = LangueEtrangereAuTour.FautesEspagnol(message);
            foreach (var t in tapes) Assert.Contains(fautes, f => f.Tape == t);
            Assert.True(LangueEtrangereAuTour.FautesTapees(Agent, message, false));

            var fait = LangueEtrangereAuTour.Fait(Agent, niveau, message, null, null, false) ?? "";
            Assert.Contains("ÉCRIT DE L'ÉLÈVE", fait);
            Assert.Contains("Ne valide PAS", fait);
            foreach (var t in tapes) Assert.Contains($"« {t} »", fait);
        }

        [Theory]
        [InlineData("Mis padres estan en casa.", "estan", "están")]
        [InlineData("¿Dónde estais?", "estais", "estáis")]
        public void Estar_autres_personnes_sans_accent(string message, string tape, string juste) =>
            Assert.Contains(LangueEtrangereAuTour.FautesEspagnol(message), f => f.Tape == tape && f.Juste == juste);

        [Theory]
        [InlineData("Mi madre está cansada.")]
        [InlineData("Tengo un hermano. El niño está en casa.")]
        [InlineData("Mis padres están en casa.")]
        public void Ecrit_juste_aucune_faute(string message)
        {
            Assert.Empty(LangueEtrangereAuTour.FautesEspagnol(message));
            Assert.False(LangueEtrangereAuTour.FautesTapees(Agent, message, false));
        }

        /// <summary>CORRIGER d'Omar (30/11) : « lista » est aussi un NOM ; « esta lista de palabras » n'est pas une faute.</summary>
        [Theory]
        [InlineData("Esta lista es muy larga.")]
        [InlineData("Mira esta lista de palabras.")]
        [InlineData("Estas listas son largas.")]
        public void Lista_nom_pas_relevee(string message)
        {
            Assert.DoesNotContain(LangueEtrangereAuTour.FautesEspagnol(message), f => f.Tape == "esta" || f.Tape == "estas");
            Assert.False(LangueEtrangereAuTour.FautesTapees(Agent, message, false));
        }

        [Theory]
        [InlineData("La cena esta lista.", "esta")]
        [InlineData("¿Estas lista para el examen?", "Estas")]
        public void Lista_adjectif_releve(string message, string tape)
        {
            Assert.Contains(LangueEtrangereAuTour.FautesEspagnol(message), f => string.Equals(f.Tape, tape, System.StringComparison.OrdinalIgnoreCase));
            Assert.True(LangueEtrangereAuTour.FautesTapees(Agent, message, false));
        }

        [Fact]
        public void Au_micro_la_meme_phrase_n_est_pas_une_faute()
        {
            var micro = LangueEtrangereAuTour.VenuDuMicro(true, null);
            Assert.False(LangueEtrangereAuTour.FautesTapees(Agent, "El nino esta en casa.", micro));
            var fait = LangueEtrangereAuTour.Fait(Agent, "TROISIEME", "El nino esta en casa.", null, null, micro) ?? "";
            Assert.DoesNotContain("ÉCRIT DE L'ÉLÈVE", fait);
            // #95 KO lot 9 : nommé sans sa forme accentuée (le professeur la recopiait).
            Assert.Contains("« esta » sans ses accents", fait);
            Assert.DoesNotContain("está", fait);
        }
    }
}
