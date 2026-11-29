using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #101 : après « je ne sais pas (la date) », le professeur ne redemande plus la date du contrôle et
    /// ne dit pas « c'est noté ». Le fait n'apparaît que dans ce cas (aucun jeton ailleurs).
    /// </summary>
    public class DateDeControleInconnueTests
    {
        private static List<(string? Role, string? Contenu)> Fil(params string[] alternance) =>
            alternance.Select((t, i) => ((string?)(i % 2 == 0 ? "user" : "assistant"), (string?)t)).ToList();

        // Seconde, élève 34 : les tours du signalement.
        private static readonly string[] Seconde =
        [
            "Hola, tengo un examen la semana próxima.",
            "Je note ça, c'est important ! Tu sais exactement quel jour ?",
        ];

        [Fact]
        public void Seconde_no_se_el_dia_au_tour_meme()
        {
            Assert.True(DateDeControleInconnue.Tient(Fil(Seconde), "No sé el día exacto. ¿Podemos seguir?"));
        }

        [Fact]
        public void Seconde_deux_tours_plus_tard_toujours_vrai()
        {
            var fil = Fil([.. Seconde,
                "No sé el día exacto.",
                "D'accord. Continuons : conjugue « hablar » au présent.",
                "hablo, hablas, habla",
                "Très bien !"]);
            Assert.True(DateDeControleInconnue.Tient(fil, "hablamos, habláis, hablan"));
        }

        [Fact]
        public void Troisieme_je_sais_pas_encore_la_date()
        {
            var fil = Fil("J'ai un contrôle d'espagnol bientôt.", "Super ! Il est prévu pour quand ?");
            Assert.True(DateDeControleInconnue.Tient(fil, "Je sais pas encore la date"));
        }

        [Theory]
        [InlineData("je sais pas")]
        [InlineData("Je ne sais pas encore.")]
        [InlineData("no sé")]
        [InlineData("aucune idée")]
        [InlineData("I don't know")]
        public void Reponse_courte_apres_question_de_date(string reponse)
        {
            var fil = Fil("J'ai une interro la semaine prochaine.", "Ton contrôle, c'est quel jour exactement ?");
            Assert.True(DateDeControleInconnue.Tient(fil, reponse));
        }

        [Fact]
        public void Phrase_complete_sans_question_avant()
        {
            Assert.True(DateDeControleInconnue.Tient(Fil(), "J'ai un contrôle mais je connais pas encore la date"));
        }

        [Fact]
        public void Bloc_ecrit_ensuite_eteint_le_fait()
        {
            var fil = Fil([.. Seconde,
                "No sé el día exacto.",
                "Pas de souci, tu l'ajouteras dans « Mes contrôles ».",
                "Ah si, es el viernes 4.",
                "C'est noté !\n[CONTROLE_PROGRAMME]\nsujet: examen\ndate: 2026-12-04\n[/CONTROLE_PROGRAMME]"]);
            Assert.False(DateDeControleInconnue.Tient(fil, "Vale, seguimos."));
        }

        [Theory]
        // « je sais pas » qui ne répond pas à une question de date.
        [InlineData("Combien font 7 fois 8 ?", "je sais pas")]
        [InlineData("Comment dit-on « chien » en espagnol ?", "Je ne sais pas, perro ?")]
        // Une date de rendez-vous qui n'est pas un contrôle.
        [InlineData("Tu te souviens quand on a vu le passé composé ?", "je sais pas quand")]
        public void Pas_de_fait_hors_contexte(string prof, string reponse)
        {
            Assert.False(DateDeControleInconnue.Tient(Fil("Bonjour", prof), reponse));
        }

        [Fact]
        public void Pas_de_fait_quand_l_eleve_donne_la_date()
        {
            Assert.False(DateDeControleInconnue.Tient(Fil(Seconde), "Es el jueves 3 de diciembre."));
        }

        [Fact]
        public void Je_sais_pas_long_sans_date_ne_declenche_pas()
        {
            var fil = Fil("J'ai un contrôle.", "Tu sais quel jour ?");
            Assert.False(DateDeControleInconnue.Tient(fil,
                "Je sais pas trop comment conjuguer les verbes irréguliers, tu peux m'aider avec ser et ir s'il te plaît ?"));
        }
    }
}
