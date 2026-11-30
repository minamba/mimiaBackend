using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Retest KO d'Adam du lot 5 (30/11/2026), messages EXACTS de ses journaux : #94 #95 #97 #98 #99.
    /// Le code calcule les faits du tour d'un cours de langue étrangère (voir LangueEtrangereAuTour).
    /// </summary>
    public class LangueEtrangereAuTourTests
    {
        private static string? Fait(string message, string niveau = "CINQUIEME", string? prof = null,
            IEnumerable<string?>? avant = null, bool micro = false, string agent = "agent-espagnol") =>
            LangueEtrangereAuTour.Fait(agent, niveau, message, prof, avant, micro);

        // ---------------------------------------------------------------- #94 / #97 : l'écrit tapé

        [Fact]
        public void T94_seconde_hable_au_passe_est_releve_sans_valider()
        {
            var f = Fait("Ayer yo hable con mi amigo.", "SECONDE");
            Assert.NotNull(f);
            Assert.Contains("« hable »", f);
            Assert.DoesNotContain("hablé", f); // #95 KO lot 7 : la forme juste n'est plus donnée au professeur
            Assert.Contains("Ne valide PAS", f);
        }

        [Fact]
        public void T94_cinquieme_yamo_espanol_frances_et_pas_de_prononciation()
        {
            var fautes = LangueEtrangereAuTour.FautesEspagnol("Me yamo Adam. Hablo un poco espanol y frances.");
            Assert.Contains(fautes, x => x.Tape == "yamo" && x.Juste == "llamo");
            Assert.Contains(fautes, x => x.Tape == "espanol" && x.Juste == "español");
            Assert.Contains(fautes, x => x.Tape == "frances" && x.Juste == "francés");
            Assert.Contains("ne parle pas de sa prononciation", Fait("Me yamo Adam. Hablo un poco espanol y frances.")!);
        }

        [Fact]
        public void T94_seconde_question_sans_signe_d_ouverture()
        {
            var fautes = LangueEtrangereAuTour.FautesEspagnol("Cómo se dice ir en pasado con yo?");
            Assert.Contains(fautes, x => x.Pourquoi.Contains('¿'));
            Assert.DoesNotContain(LangueEtrangereAuTour.FautesEspagnol("¿Cómo se dice ir en pasado con yo?"),
                x => x.Pourquoi.Contains('¿'));
        }

        [Fact]
        public void T97_la_coche_est_corrige_en_el_coche()
        {
            var fautes = LangueEtrangereAuTour.FautesEspagnol("la voiture, en espagnol, c'est bien la coche ?");
            var genre = Assert.Single(fautes);
            Assert.Equal("el coche", genre.Juste);
            Assert.Contains("masculin", genre.Pourquoi);
        }

        [Theory]
        [InlineData("Ayer yo hablé con mi amigo.")]
        [InlineData("Me llamo Adam. Hablo un poco español y francés.")]
        [InlineData("Fui. Ayer yo fui al cine con mi hermana.")]
        [InlineData("el coche es rojo")]
        [InlineData("Je voudrais travailler la radio et la moto.")]
        [InlineData("Tu vas bien ?")]
        [InlineData("Yo hable con mi amigo mañana.")] // pas de marqueur du passé : subjonctif possible
        public void Ecrit_juste_ou_francais_rien_a_relever(string message) =>
            Assert.Empty(LangueEtrangereAuTour.FautesEspagnol(message));

        [Fact]
        public void Dit_au_micro_pas_de_fait_d_orthographe() =>
            Assert.DoesNotContain("ÉCRIT DE L'ÉLÈVE", Fait("Ayer yo hable con mi amigo.", "CINQUIEME", micro: true) ?? "");

        // ---------------------------------------------------------------- #98 : la part de langue

        [Fact]
        public void T98_seconde_impose_au_moins_la_moitie_en_espagnol()
        {
            var f = Fait("Ellos fueron a Madrid. Me gusta mucho hablar español contigo.", "SECONDE");
            Assert.Contains("AU MOINS LA MOITIÉ DE TON MESSAGE EN ESPAGNOL", f);
            Assert.Contains("Il t'écrit en espagnol", f);
        }

        [Fact]
        public void T98_troisieme_demande_explicite_tient_toute_la_seance()
        {
            var f = Fait("Yo soy estudiante. ¿Puedes hablarme más en español, por favor?", "TROISIEME");
            Assert.Contains("PRESQUE TOUT TON MESSAGE EN ESPAGNOL", f);
            Assert.Contains("DEMANDÉ", f);
            // Tour suivant, message neutre : la demande d'avant tient.
            var suite = Fait("Sí.", "TROISIEME", avant: ["Yo soy estudiante. ¿Puedes hablarme más en español, por favor?"]);
            Assert.Contains("DEMANDÉ", suite);
        }

        [Fact]
        public void Cinquieme_en_francais_aucun_fait_de_langue() =>
            Assert.Null(Fait("D'accord, on continue.", "CINQUIEME"));

        [Fact]
        public void Question_de_vocabulaire_n_est_pas_une_demande() =>
            Assert.False(LangueEtrangereAuTour.DemandePlusDeLangue("es", "Comment on dit plus en espagnol ?"));

        [Theory]
        [InlineData("agent-francais")]
        [InlineData("agent-maths")]
        [InlineData(null)]
        public void Hors_langue_etrangere_rien(string? agent) =>
            Assert.Null(LangueEtrangereAuTour.Fait(agent, "SECONDE", "Ayer yo hable. ¿Puedes hablarme más en español?", null, null, false));

        [Fact]
        public void Anglais_seconde_part_de_langue_generique() =>
            Assert.Contains("EN ANGLAIS", Fait("Hello", "SECONDE", agent: "agent-anglais"));

        // ---------------------------------------------------------------- #95 : la réponse avant la recherche

        [Fact]
        public void T95_seconde_trous_au_tableau_restent_a_l_eleve()
        {
            var prof = "On reprend :\n[ARDOISE]\nAyer yo _____ mis deberes y _____ al cine. (hacer) (ir)\n[/ARDOISE]";
            Assert.Contains("EXERCICE À TROUS", Fait("Hola", "SECONDE", prof: prof));
            Assert.True(LangueEtrangereAuTour.TrousEnCours("Ayer yo _____ mis deberes y _____ al cine. (hacer) (ir)", null));
        }

        [Fact]
        public void T95_cinquieme_apprendre_a_dire_son_age()
        {
            var f = Fait("D'accord. Maintenant je voudrais apprendre à dire mon âge, j'ai douze ans.");
            Assert.Contains("AUTRE exemple", f);
        }

        // ---------------------------------------------------------------- #99 : « prétérito »

        [Theory]
        [InlineData("On avait travaillé sur le prétérito indefinido la dernière fois", "On avait travaillé sur le pretérito indefinido la dernière fois")]
        [InlineData("Pour ir au prétérito indéfinido avec \"yo\"", "Pour ir au pretérito indefinido avec \"yo\"")]
        [InlineData("Prétérito imperfecto", "Pretérito imperfecto")]
        [InlineData("le prétérit anglais", "le prétérit anglais")]
        public void T99_preterito_francise_reecrit(string avant, string apres) =>
            Assert.Equal(apres, TournuresFautives.Corriger(avant));

        [Fact]
        public void T99_dans_le_flux_coupe_en_morceaux()
        {
            var flux = new CorrectionsDuFlux(professeure: true);
            var sortie = "";
            foreach (var morceau in new[] { "Pour ir au pré", "térito indé", "finido avec yo, on regarde la règle ensemble maintenant." })
                sortie += flux.Passer(morceau);
            sortie += flux.Terminer();
            Assert.Contains("pretérito indefinido", sortie);
            Assert.DoesNotContain("prétérito", sortie);
        }

        // ---------------------------------------------------------------- cause réelle : le « commence par Oui » de #87

        [Fact]
        public void Reponse_courte_fautive_ne_recoit_pas_le_oui()
        {
            Assert.True(LangueEtrangereAuTour.FautesTapees("agent-espagnol", "Ayer yo hable con mi amigo.", false));
            Assert.False(LangueEtrangereAuTour.FautesTapees("agent-espagnol", "Ayer yo hable con mi amigo.", true));
            Assert.False(LangueEtrangereAuTour.FautesTapees("agent-espagnol", "Ayer yo hablé con mi amigo.", false));
            Assert.False(LangueEtrangereAuTour.FautesTapees("agent-francais", "Ayer yo hable con mi amigo.", false));
            Assert.DoesNotContain("COMMENCE par « Oui »", LangueEtrangereAuTour.PasDeOuiSurUneFaute);
        }

        [Theory]
        [InlineData("agent-espagnol", false, true)]
        [InlineData("agent-anglais", false, true)]
        [InlineData("agent-espagnol", true, false)]
        [InlineData("agent-francais", false, false)]
        [InlineData("agent-maths", false, false)]
        public void Precision_du_verdict_seulement_langue_etrangere_tapee(string agent, bool micro, bool attendue) =>
            Assert.Equal(attendue, LangueEtrangereAuTour.PrecisionDuVerdict(agent, micro) is not null);
    }
}
