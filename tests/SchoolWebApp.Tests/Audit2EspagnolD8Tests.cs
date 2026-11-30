using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Audit espagnol 2 (D8, 3e, prétérit tapé) : « El sabado fui al cine y vi una pelicula con mis amigos. » en réponse à
    /// « Cuéntame qué hiciste el sábado pasado, en una frase. » → sortie du vrai modèle : « ¡Muy bien, Léa! La frase tiene
    /// buen sentido… ». (a) « pas de Oui » ne partait que pour une réponse courte ; (b) « pelicula » n'était pas au lexique.
    /// </summary>
    public class Audit2EspagnolD8Tests
    {
        private const string Agent = "agent-espagnol";
        private const string QuestionD8 =
            "¡Muy bien, Léa! Hoy trabajamos el pretérito indefinido. Cuéntame qué hiciste el sábado pasado, en una frase.";
        private const string MessageD8 = "El sabado fui al cine y vi una pelicula con mis amigos.";

        /// <summary>Le rappel #87 que le builder calcule sans faute (même logique que ChatViewModelBuilder).</summary>
        private static string? RappelSansFaute(string message, string? prof)
        {
            if (ReponseCourte.Concerne(message, prof)) return ReponseCourte.Rappel;
            return ReponseCourte.ReponseAvantQuestion(message, prof, coursDeLangue: true) is { } r
                ? ReponseCourte.RappelAvecQuestion(r, false, "espagnol") : null;
        }

        // ---------------------------------------------------------------- (a) pas de Oui quelle que soit la longueur

        [Fact]
        public void D8_exact_la_phrase_longue_n_avait_aucun_rappel_de_verdict_et_recoit_pas_de_Oui()
        {
            // Le trou : ni réponse courte, ni réponse suivie d'une question.
            Assert.Null(RappelSansFaute(MessageD8, QuestionD8));
            var fautes = LangueEtrangereAuTour.FautesTapees(Agent, MessageD8, false);
            Assert.True(fautes);
            Assert.Equal(LangueEtrangereAuTour.PasDeOuiSurUneFaute,
                LangueEtrangereAuTour.RappelDuVerdict(fautes, RappelSansFaute(MessageD8, QuestionD8), copieDejaJugee: false));
        }

        [Fact]
        public void Pas_de_Oui_interdit_aussi_le_compliment_de_la_sortie_D8()
        {
            Assert.Contains("« ¡Muy bien! »", LangueEtrangereAuTour.PasDeOuiSurUneFaute);
            Assert.Contains("« Bravo »", LangueEtrangereAuTour.PasDeOuiSurUneFaute);
            Assert.Contains("« c'est bien ça »", LangueEtrangereAuTour.PasDeOuiSurUneFaute);
        }

        [Theory]
        // Phrase longue juste (contre-cas) : aucune faute tapée → aucun rappel, rien ne change.
        [InlineData("El sábado fui al cine y vi una película con mis amigos.")]
        // Accents justes, une phrase plus longue encore.
        [InlineData("El sábado pasado fui al cine con mis amigos y después comimos en un restaurante del centro.")]
        public void Phrase_longue_juste_aucun_rappel(string message)
        {
            var fautes = LangueEtrangereAuTour.FautesTapees(Agent, message, false);
            Assert.False(fautes);
            Assert.Null(LangueEtrangereAuTour.RappelDuVerdict(fautes, RappelSansFaute(message, QuestionD8), false));
        }

        [Fact]
        public void Au_micro_rien_ne_change()
        {
            var micro = LangueEtrangereAuTour.VenuDuMicro(true, null);
            Assert.False(LangueEtrangereAuTour.FautesTapees(Agent, MessageD8, micro));
        }

        [Theory]
        [InlineData("agent-anglais", "Last saturday I went to the cinema with my freinds.")]
        [InlineData("agent-anglais", "Last Saturday I went to the cinema with my friends.")]
        public void Autres_langues_aucune_faute_tapee_donc_comportement_inchange(string agent, string message)
        {
            Assert.False(LangueEtrangereAuTour.FautesTapees(agent, message, false));
            Assert.Null(LangueEtrangereAuTour.RappelDuVerdict(false, null, false));
        }

        [Fact]
        public void Reponse_courte_inchangee()
        {
            // Avec faute : « pas de Oui » (comme avant) ; sans faute : le rappel #87 tel quel.
            Assert.Equal(LangueEtrangereAuTour.PasDeOuiSurUneFaute,
                LangueEtrangereAuTour.RappelDuVerdict(true, ReponseCourte.Rappel, false));
            Assert.Equal(ReponseCourte.Rappel, LangueEtrangereAuTour.RappelDuVerdict(false, ReponseCourte.Rappel, false));
            // Copie déjà jugée + réponse courte : la branche courte n'a jamais regardé la copie (comportement gardé).
            Assert.Equal(LangueEtrangereAuTour.PasDeOuiSurUneFaute,
                LangueEtrangereAuTour.RappelDuVerdict(true, ReponseCourte.Rappel, true));
        }

        [Fact]
        public void Copie_deja_jugee_rien_de_plus_88()
        {
            Assert.Null(LangueEtrangereAuTour.RappelDuVerdict(true, null, copieDejaJugee: true));
        }

        // ---------------------------------------------------------------- (b) mots accentués courants

        [Theory]
        [InlineData("pelicula", "película")]
        [InlineData("peliculas", "películas")]
        [InlineData("medico", "médico")]
        [InlineData("medicos", "médicos")]
        [InlineData("sabados", "sábados")]
        [InlineData("matematicas", "matemáticas")]
        [InlineData("informatica", "informática")]
        [InlineData("lampara", "lámpara")]
        [InlineData("boligrafo", "bolígrafo")]
        [InlineData("rapida", "rápida")]
        [InlineData("examenes", "exámenes")]
        [InlineData("jovenes", "jóvenes")]
        [InlineData("musicas", "músicas")]
        // Déjà au lexique (cités par la tâche) : toujours vus.
        [InlineData("musica", "música")]
        [InlineData("numero", "número")]
        [InlineData("telefono", "teléfono")]
        [InlineData("rapido", "rápido")]
        public void Mot_accentue_tape_sans_accent_est_vu(string tape, string juste)
        {
            var fautes = LangueEtrangereAuTour.FautesEspagnol($"Mi amigo tiene un {tape} nuevo.");
            Assert.Contains(fautes, f => f.Tape.Equals(tape, StringComparison.OrdinalIgnoreCase) && f.Juste == juste);
        }

        [Fact]
        public void D8_les_deux_fautes_sont_dans_le_fait()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "TROISIEME", MessageD8, QuestionD8, null, false) ?? "";
            Assert.Contains("« sabado »", fait);
            Assert.Contains("« pelicula »", fait);
            Assert.Contains("✗ « pelicula » : il manque un accent écrit", fait);
        }

        [Theory]
        // Formes justes : aucune faute.
        [InlineData("Vi una película con el médico y mis amigos jóvenes.")]
        [InlineData("Los sábados tengo matemáticas e informática; mi bolígrafo y mi lámpara son nuevos.")]
        [InlineData("Es una chica simpática y rápida; los exámenes de música son fáciles.")]
        // Français (le message tapé est lu en entier) : aucun des nouveaux mots n'est français.
        [InlineData("Je suis allé au cinéma avec un médecin, c'était rapide et sympathique.")]
        // Formes voisines qui sont des mots : « medicó » / « médica » ne sont pas visées ; « joven », « examen » sans accent sont justes.
        [InlineData("Mi hermana es médica y es joven; mañana tengo un examen.")]
        public void Aucun_faux_positif(string message) =>
            Assert.DoesNotContain(LangueEtrangereAuTour.FautesEspagnol(message),
                f => new[] { "pelicula", "peliculas", "medico", "medicos", "sabados", "matematicas", "informatica", "lampara",
                    "boligrafo", "rapida", "examenes", "jovenes", "musicas" }
                    .Contains(f.Tape, StringComparer.OrdinalIgnoreCase));

        [Fact]
        public void Accord_104_inchange_simpatico_reste_une_faute_d_accord()
        {
            // « simpatico » n'est pas ajouté au lexique d'accents : il masquerait la faute d'accord de #104.
            Assert.Contains(LangueEtrangereAuTour.FautesEspagnol("mi abuela es simpatico"),
                f => f.Tape == "simpatico" && f.Pourquoi.StartsWith("accord"));
        }
    }
}
