using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #111 (Adam, 5e espagnol, lot 7) : au micro, « esta » (accent perdu par la transcription) était compté
    /// comme une faute d'écriture ; au clavier, la même faute était validée (« esta » n'était pas vu par le code).
    /// Messages EXACTS du journal d'Adam.
    /// </summary>
    public class Signalement111EstaTests
    {
        private const string Agent = "agent-espagnol";

        [Theory]
        [InlineData("Hablo un poco espanol y el examen esta cerca.", "esta", "está")]
        [InlineData("Mi madre esta cansada.", "esta", "está")]
        [InlineData("¿Dónde esta el baño?", "esta", "está")]
        [InlineData("¿Cómo estas?", "estas", "estás")]
        [InlineData("Esta en casa.", "Esta", "Está")]
        [InlineData("Mi hermano esta estudiando.", "esta", "está")]
        public void Clavier_esta_verbe_releve(string message, string tape, string juste)
        {
            Assert.Contains(LangueEtrangereAuTour.FautesEspagnol(message), f => f.Tape == tape && f.Juste == juste);
            Assert.True(LangueEtrangereAuTour.FautesTapees(Agent, message, false));
            var fait = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", message, null, null, false) ?? "";
            Assert.Contains("ÉCRIT DE L'ÉLÈVE", fait);
            Assert.Contains($"« {tape} »", fait);
        }

        [Fact]
        public void Clavier_etape3_releve_espanol_et_esta()
        {
            var fautes = LangueEtrangereAuTour.FautesEspagnol("Hablo un poco espanol y el examen esta cerca.");
            Assert.Contains(fautes, f => f.Tape == "espanol");
            Assert.Contains(fautes, f => f.Tape == "esta");
        }

        [Theory]
        [InlineData("Esta casa es grande.")]
        [InlineData("Me gusta esta ensalada.")]
        [InlineData("Esta mañana estudio.")]
        [InlineData("Esta semana voy a Madrid.")]
        [InlineData("Estas chicas son mis amigas.")]
        [InlineData("Mi madre está cansada.")]
        [InlineData("Como esta comida todos los días.")]
        public void Clavier_demonstratif_ou_deja_accentue_pas_releve(string message) =>
            Assert.DoesNotContain(LangueEtrangereAuTour.FautesEspagnol(message), f => f.Tape.StartsWith("est", StringComparison.OrdinalIgnoreCase));

        [Theory]
        [InlineData("Mañana estudio espanol porque el examen esta cerca.")]
        [InlineData("Hablo un poco espanol y frances.")]
        public void Micro_accent_perdu_dit_au_professeur_que_c_est_la_transcription(string message)
        {
            var micro = LangueEtrangereAuTour.VenuDuMicro(true, null);
            var fait = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", message, null, null, micro) ?? "";
            Assert.DoesNotContain("ÉCRIT DE L'ÉLÈVE", fait);
            Assert.Contains("DIT AU MICRO, PAS TAPÉ", fait);
            Assert.Contains("ce n'est PAS une faute", fait);
            Assert.False(LangueEtrangereAuTour.FautesTapees(Agent, message, micro));
        }

        [Fact]
        public void Micro_etape2_nomme_esta_et_espanol()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME",
                "Mañana estudio espanol porque el examen esta cerca.", null, null, true) ?? "";
            // #95 KO lot 9 : les mots transcrits sont nommés SANS leur forme juste (le professeur la recopiait).
            Assert.Contains("« espanol », « esta » sans ses accents", fait);
            Assert.DoesNotContain("está", fait);
            Assert.DoesNotContain("español", fait);
        }

        [Fact]
        public void Micro_genre_faux_n_est_pas_excuse_par_la_transcription()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", "la coche es roja", null, null, true) ?? "";
            Assert.DoesNotContain("DIT AU MICRO, PAS TAPÉ", fait);
        }

        [Fact]
        public void Micro_texte_commun_accent_et_enye_ne_sont_jamais_une_faute() =>
            Assert.Contains("un ñ ou un ¿ absent vient de la transcription", ReponseDiteAuMicro.Texte);
    }
}
