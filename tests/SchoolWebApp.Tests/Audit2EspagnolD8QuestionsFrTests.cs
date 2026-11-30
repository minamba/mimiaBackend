using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Audit espagnol 2 (D8, 🟡 3 d'Ismail) : une question EN FRANÇAIS qui cite un mot espagnol (« C'est quoi un medico ? »,
    /// « Comment on écrit pelicula en espagnol ? ») recevait le fait ÉCRIT (✗ au tableau), « pas de Oui », ou la branche
    /// « question de vocabulaire » qui parle d'article. Le mot cité n'est plus une faute tapée.
    /// </summary>
    public class Audit2EspagnolD8QuestionsFrTests
    {
        private const string Agent = "agent-espagnol";
        private const string MessageD8 = "El sabado fui al cine y vi una pelicula con mis amigos.";

        private static string? Fait(string message) =>
            LangueEtrangereAuTour.Fait(Agent, "TROISIEME", message, "¿Qué hiciste el sábado?", null, false);

        private static string Filtrer(FormeJusteGarde garde, string sortie)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += 5) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(5, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        // ---------------------------------------------------------------- questions en français : le mot cité n'est pas une faute

        [Theory]
        [InlineData("C'est quoi un medico ?")]
        [InlineData("c'est quoi un medico?")]
        [InlineData("C’est quoi un medico")]
        [InlineData("Comment on écrit pelicula en espagnol ?")]
        [InlineData("comment on ecrit pelicula en espagnol")]
        [InlineData("Ça veut dire quoi pelicula ?")]
        [InlineData("pelicula ça veut dire quoi ?")]
        [InlineData("Qu'est-ce que ça veut dire, sabado ?")]
        [InlineData("Comment on dit medico en français ?")]
        [InlineData("Que veut dire medico ?")]
        [InlineData("medico, ça s'écrit comment ?")]
        [InlineData("Comment ça se prononce, pelicula ?")]
        public void Question_en_francais_le_mot_cite_n_est_pas_une_faute(string message)
        {
            Assert.Empty(LangueEtrangereAuTour.FautesTapeesEspagnol(message));
            Assert.False(LangueEtrangereAuTour.FautesTapees(Agent, message, false));
            var fait = Fait(message) ?? string.Empty;
            Assert.DoesNotContain("[ÉCRIT DE L'ÉLÈVE", fait);
            Assert.DoesNotContain("article", fait);
        }

        [Fact]
        public void La_garde_ne_remet_pas_le_mot_cite_sans_accent_dans_la_reponse_du_prof()
        {
            var garde = FormeJusteGarde.Pour([], "C'est quoi un medico ?")!;
            Assert.DoesNotContain("medico", garde.MotsGardes, StringComparer.OrdinalIgnoreCase);
            const string sortie = "Un [ES]médico[/ES] es un doctor : la persona que te cura. Se escribe médico, con tilde.";
            Assert.Equal(sortie, Filtrer(garde, sortie));
            Assert.Equal(0, garde.Remplacements);
        }

        // ---------------------------------------------------------------- contre-cas : les fautes restent

        [Fact]
        public void D8_exact_reponse_espagnole_fautive_inchangee()
        {
            var fautes = LangueEtrangereAuTour.FautesTapeesEspagnol(MessageD8);
            Assert.Equal(LangueEtrangereAuTour.FautesEspagnol(MessageD8), fautes);
            Assert.Contains(fautes, f => f.Tape == "sabado");
            Assert.Contains(fautes, f => f.Tape == "pelicula");
            Assert.True(LangueEtrangereAuTour.FautesTapees(Agent, MessageD8, false));
            Assert.Contains("[ÉCRIT DE L'ÉLÈVE", Fait(MessageD8));
        }

        [Theory]
        // Phrase espagnole avec « ? » : pas une question en français.
        [InlineData("Que es un medico?")]
        [InlineData("¿Que es un medico?")]
        [InlineData("Mi padre es medico.")]
        public void Phrase_espagnole_fautive_meme_interrogative_reste_fautive(string message)
        {
            Assert.Contains(LangueEtrangereAuTour.FautesTapeesEspagnol(message), f => f.Tape == "medico");
            Assert.True(LangueEtrangereAuTour.FautesTapees(Agent, message, false));
        }

        [Fact]
        public void Phrase_espagnole_juste_avec_accents_aucune_faute()
        {
            Assert.Empty(LangueEtrangereAuTour.FautesTapeesEspagnol("¿Qué es un médico?"));
        }

        // v2 (🟠 d'Ismail) : message mixte SANS point — seul le mot cité sort, la faute de la réponse reste.
        [Theory]
        [InlineData("Fui al cine el sabado, comment on dit film en espagnol ?", "sabado")]
        [InlineData("Ayer comi con mi familia, comment on dit dessert ?", "comi")]
        [InlineData("Mi padre es medico, c'est quoi doctor ?", "medico")]
        [InlineData("El sabado fui al cine c'est quoi pelicula", "sabado")]
        [InlineData("el sabado fui al cine comment on dit film", "sabado")]
        [InlineData("Comment on dit film, fui al cine el sabado", "sabado")]
        [InlineData("je sais pas ce que ça veut dire mais el sabado fui al cine", "sabado")]
        [InlineData("El sabado fui al cine, c'est quoi une pelicula ?", "sabado")]
        public void Message_mixte_sans_point_la_faute_de_la_reponse_reste(string message, string faute)
        {
            var fautes = LangueEtrangereAuTour.FautesTapeesEspagnol(message);
            Assert.Contains(fautes, f => f.Tape == faute);
            Assert.True(LangueEtrangereAuTour.FautesTapees(Agent, message, false));
            Assert.Contains("[ÉCRIT DE L'ÉLÈVE", Fait(message) ?? "");
        }

        [Fact]
        public void Message_mixte_sans_point_le_mot_cite_seul_sort()
        {
            var fautes = LangueEtrangereAuTour.FautesTapeesEspagnol("El sabado fui al cine c'est quoi pelicula");
            Assert.Contains(fautes, f => f.Tape == "sabado");
            Assert.DoesNotContain(fautes, f => f.Tape == "pelicula");
        }

        [Theory]
        [InlineData("Comment on traduit pelicula ?")]
        [InlineData("c koi un medico")]
        [InlineData("c quoi pelicula ?")]
        public void Tournures_ajoutees_traduit_et_c_koi(string message) =>
            Assert.False(LangueEtrangereAuTour.FautesTapees(Agent, message, false));

        [Fact]
        public void Message_mixte_la_reponse_espagnole_reste_jugee_le_mot_de_la_question_non()
        {
            const string message = "El sabado fui al cine. C'est quoi une pelicula ?";
            var fautes = LangueEtrangereAuTour.FautesTapeesEspagnol(message);
            Assert.Contains(fautes, f => f.Tape == "sabado");
            Assert.DoesNotContain(fautes, f => f.Tape == "pelicula");
            Assert.True(LangueEtrangereAuTour.FautesTapees(Agent, message, false));
        }

        [Fact]
        public void Mot_cite_dans_la_question_ET_tape_dans_sa_reponse_reste_une_faute()
        {
            const string message = "C'est quoi un medico ? Yo quiero ser medico.";
            Assert.Contains(LangueEtrangereAuTour.FautesTapeesEspagnol(message), f => f.Tape == "medico");
        }

        [Theory]
        // #95 v3 : il PROPOSE une forme (genre) : la question de vocabulaire reste.
        [InlineData("la voiture, en espagnol, c'est bien la coche ?")]
        [InlineData("c'est bien la coche ?")]
        public void Question_de_vocabulaire_95_inchangee(string message)
        {
            Assert.Equal(LangueEtrangereAuTour.FautesEspagnol(message), LangueEtrangereAuTour.FautesTapeesEspagnol(message));
            Assert.NotEmpty(LangueEtrangereAuTour.FautesTapeesEspagnol(message));
            Assert.Contains("[ÉCRIT DE L'ÉLÈVE", Fait(message));
        }

        [Theory]
        // Il propose une forme sans accent : ce n'est pas une demande de sens ou d'écriture, la faute reste.
        [InlineData("c'est bien pelicula ?")]
        [InlineData("en espagnol on dit pelicula ?")]
        public void Proposition_d_une_forme_fautive_reste_une_faute(string message)
        {
            Assert.Contains(LangueEtrangereAuTour.FautesTapeesEspagnol(message), f => f.Tape == "pelicula");
        }

        [Theory]
        // Réponses courtes (#104, #95) : inchangées.
        [InlineData("Me yamo Adam.")]
        [InlineData("Hablo un poco espanol.")]
        [InlineData("Mi madre esta cansada.")]
        public void Reponses_courtes_inchangees(string message)
        {
            Assert.Equal(LangueEtrangereAuTour.FautesEspagnol(message), LangueEtrangereAuTour.FautesTapeesEspagnol(message));
            Assert.NotEmpty(LangueEtrangereAuTour.FautesTapeesEspagnol(message));
        }
    }
}
