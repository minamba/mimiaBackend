using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Contrôle d'Omar sur l'espagnol v2 (30/11/2026) : 🔴 un message DIT au micro avec un verdict de voix (ou un document)
    /// arrivait marqué « tapé » ; 🟠 la demande INVERSE (« ne me parle pas en espagnol ») était lue comme une demande de plus
    /// d'espagnol. Remarque de Min's : « l'enfant parle au micro, il n'écrit pas : un mot juste mal transcrit ne doit pas être
    /// compté faux ».
    /// </summary>
    public class EspagnolV2MicroTests
    {
        private const string Agent = "agent-espagnol";

        // ---------------------------------------------------------------- 🔴 venu du micro

        [Theory]
        [InlineData(false, null, false)] // tapé
        [InlineData(true, null, true)]   // dit au micro, sans verdict
        [InlineData(false, true, true)]  // dit au micro, verdict de voix juste (l'écran n'envoyait pas « au micro »)
        [InlineData(false, false, true)] // dit au micro, verdict de voix faux
        [InlineData(true, true, true)]
        public void Venu_du_micro(bool ditAuMicro, bool? sonJusteRecu, bool attendu) =>
            Assert.Equal(attendu, LangueEtrangereAuTour.VenuDuMicro(ditAuMicro, sonJusteRecu));

        [Theory]
        [InlineData("la voiture, en espagnol, c'est bien la coche ?")]
        [InlineData("Ayer yo hable con mi amigo.")]
        public void Tape_donne_un_fait_d_ecrit(string message)
        {
            var micro = LangueEtrangereAuTour.VenuDuMicro(false, null);
            Assert.Contains("ÉCRIT DE L'ÉLÈVE", LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", message, null, null, micro) ?? "");
            Assert.True(LangueEtrangereAuTour.FautesTapees(Agent, message, micro));
            Assert.NotNull(LangueEtrangereAuTour.PrecisionDuVerdict(Agent, micro));
        }

        [Theory]
        [InlineData("la voiture, en espagnol, c'est bien la coche ?", true, null)]
        [InlineData("la voiture, en espagnol, c'est bien la coche ?", false, true)]
        [InlineData("la voiture, en espagnol, c'est bien la coche ?", false, false)]
        [InlineData("Ayer yo hable con mi amigo.", true, null)]
        [InlineData("Ayer yo hable con mi amigo.", false, true)]
        [InlineData("Ayer yo hable con mi amigo.", false, false)]
        public void Dit_au_micro_avec_ou_sans_verdict_aucun_fait_d_ecrit(string message, bool ditAuMicro, bool? sonJusteRecu)
        {
            var micro = LangueEtrangereAuTour.VenuDuMicro(ditAuMicro, sonJusteRecu);
            Assert.DoesNotContain("ÉCRIT DE L'ÉLÈVE", LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", message, null, null, micro) ?? "");
            // Pas de « PasDeOuiSurUneFaute » à la place du rappel #87, et le rappel #87 reste sans précision d'écrit.
            Assert.False(LangueEtrangereAuTour.FautesTapees(Agent, message, micro));
            Assert.Null(LangueEtrangereAuTour.PrecisionDuVerdict(Agent, micro));
        }

        // ---------------------------------------------------------------- 🟠 la demande inverse

        [Theory]
        [InlineData("es", "ne me parle pas en espagnol, je comprends rien")]
        [InlineData("es", "ne me parle pas en espagnol")]
        [InlineData("es", "arrête de parler en espagnol")]
        [InlineData("es", "je comprends rien quand tu parles en espagnol")]
        [InlineData("es", "ne parle plus en espagnol")]
        [InlineData("es", "je n'ai plus espagnol demain")]
        [InlineData("es", "je n’ai plus espagnol demain")]
        [InlineData("en", "I can't speak English very well")]
        [InlineData("en", "I can’t speak English")]
        [InlineData("en", "I don't speak English")]
        public void Demande_inverse_n_est_pas_une_demande_de_plus(string langue, string message) =>
            Assert.False(LangueEtrangereAuTour.DemandePlusDeLangue(langue, message));

        [Theory]
        [InlineData("es", "¿Puedes hablarme más en español?")]
        [InlineData("es", "parle-moi plus en espagnol stp")]
        [InlineData("es", "réponds en espagnol")]
        [InlineData("en", "in English please")]
        [InlineData("en", "can you speak more in English?")]
        public void Vraie_demande_toujours_reconnue(string langue, string message) =>
            Assert.True(LangueEtrangereAuTour.DemandePlusDeLangue(langue, message));

        [Fact]
        public void Un_refus_plus_recent_annule_la_demande_de_la_seance()
        {
            var avant = new string?[] { "¿Puedes hablarme más en español?", "Sí.", "arrête de parler en espagnol, je comprends rien" };
            Assert.False(LangueEtrangereAuTour.DemandeEnCours("es", "d'accord", avant));
            Assert.DoesNotContain("PRESQUE TOUT", LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", "d'accord", null, avant, false) ?? "");
            // La demande garde la séance tant qu'aucun refus ne la suit.
            Assert.True(LangueEtrangereAuTour.DemandeEnCours("es", "Sí.", ["¿Puedes hablarme más en español?"]));
        }

        [Fact]
        public void Debutant_perdu_ne_recoit_pas_presque_tout_en_espagnol() =>
            Assert.DoesNotContain("PRESQUE TOUT",
                LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", "ne me parle pas en espagnol, je comprends rien", null, null, false) ?? "");

        // ---------------------------------------------------------------- 🟡

        [Fact]
        public void Precision_anglaise_sans_signes_espagnols()
        {
            var en = LangueEtrangereAuTour.PrecisionDuVerdict("agent-anglais", false)!;
            Assert.DoesNotContain("ñ", en);
            Assert.DoesNotContain("¿", en);
            Assert.Contains("ñ", LangueEtrangereAuTour.PrecisionDuVerdict(Agent, false)!);
        }

        [Fact]
        public void Indefinido_avec_majuscule_reecrit() =>
            Assert.Equal("Pretérito Indefinido", TournuresFautives.Corriger("Prétérito Indéfinido"));
    }
}
