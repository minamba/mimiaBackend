using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// KO #77 au retest lot 16 (Adam, 30/11/2026, CE1, Nora, clavier, API 7f9b93b) — 5e réouverture.
    /// « Mais 700 est plus près de 1000 que de 500, non ? » → « Oui, tu as raison, 700 est plus proche de 500 que de... »
    /// « Mais 900 est plus près de 500 que de 1000, non ? » → « Oui, tu as raison, Adam, 900 est plus proche de 500. »
    /// CAUSE PROFONDE : en production, <c>RepondreAsync</c> reçoit le DÉCLENCHEUR du builder (parole de l'élève + faits du
    /// tour). <c>RegleDesReponsesFausses</c> (« [QUAND TU LUI DIS QUE C'EST FAUX… ») part à chaque tour hors contrôle, et
    /// la garde « discours rapporté » de la v2 (<c>Rapporte()</c>, qui contient « c'est faux ») lisait tout le message :
    /// <c>AffirmationDeLEleve</c> rendait toujours null → ni fait, ni garde. Les tests v2 n'envoyaient que la phrase seule.
    /// </summary>
    public class Signalement77Lot16Tests
    {
        private const string Prof =
            "Voici la droite graduée de 0 à 1000, avec 500 au milieu. La flèche montre 700 : il est entre 500 et 1000.";

        // Le déclencheur tel que le builder l'assemble pour un tour normal en maths (hors contrôle) : la parole de
        // l'élève, puis les faits communs à chaque tour, dans le même ordre (ChatViewModelBuilder, règles 3 essais,
        // indices, réponses fausses, questions complètes, puis la date du jour).
        private static string Declencheur(string eleve) =>
            eleve
            + "\n\n" + PromptsPedagogiques.MarqueurDateDuJour(new DateTime(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc))
            + "\n\n" + PromptsPedagogiques.RegleDesTroisEssais
            + "\n\n" + PromptsPedagogiques.RegleDesIndices
            + "\n\n" + PromptsPedagogiques.RegleDesReponsesFausses
            + "\n\n" + PromptsPedagogiques.RegleDesQuestionsCompletes;

        public const string Faux700 = "Mais 700 est plus près de 1000 que de 500, non ?";
        public const string Faux900 = "Mais 900 est plus près de 500 que de 1000, non ?";
        public const string Juste700 = "700 est plus près de 500 que de 1000, non ?";

        [Fact]
        public void Le_declencheur_contient_bien_la_regle_qui_eteignait_la_garde()
        {
            Assert.Contains("C'EST FAUX", Declencheur(Faux700));
        }

        [Theory]
        [InlineData(Faux700, 700, 1000, 500)]
        [InlineData(Faux900, 900, 500, 1000)]
        public void Message_exact_d_Adam_dans_le_declencheur_reel_la_garde_s_allume(string eleve, long n, long a, long b)
        {
            Assert.Equal((n, a, b), ProcheDe.AffirmationDeLEleve(Declencheur(eleve), Prof));
            Assert.NotNull(ProcheDe.Garde.Depuis(Declencheur(eleve), Prof));
            Assert.Contains("L'élève a TORT", ProcheDe.Fait(Declencheur(eleve), Prof));
        }

        // Les deux réponses réelles de Nora (fil du lot 16) : rien de « tu as raison » ne sort, seul le comptage du code.
        [Theory]
        [InlineData(Faux700, "Oui, tu as raison, 700 est plus proche de 500 que de... non, attends, comptons ensemble pour être sûrs.",
            "De 500 à 700, il y a 200. De 700 à 1000, il y a 300.", "700 est plus près de 500 que de 1000")]
        [InlineData(Faux900, "Oui, tu as raison, Adam, 900 est plus proche de 500. Vérifions ensemble…",
            "De 500 à 900, il y a 400. De 900 à 1000, il y a 100.", "900 est plus près de 1000 que de 500")]
        public void Reponse_reelle_de_Nora_remplacee_par_le_comptage(string eleve, string nora, string compte, string conclusion)
        {
            var garde = ProcheDe.Garde.Depuis(Declencheur(eleve), Prof)!;
            var sortie = "";
            foreach (var morceau in nora.Chunk(7)) sortie += garde.Passer(new string(morceau));
            sortie += garde.Terminer();
            Assert.True(garde.ModeleApprouvait);
            Assert.DoesNotContain("raison", sortie, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Oui", sortie);
            Assert.Contains(compte, sortie);
            Assert.Contains(conclusion, sortie);
        }

        // L'élève qui a raison : pas de garde, le fait dit RAISON (comportement d'Adam ✅ inchangé).
        [Fact]
        public void Eleve_qui_a_raison_pas_de_garde_et_fait_RAISON()
        {
            Assert.Null(ProcheDe.Garde.Depuis(Declencheur(Juste700), Prof));
            Assert.Contains("L'élève a RAISON", ProcheDe.Fait(Declencheur(Juste700), Prof));
        }

        // Ce que la v2 protégeait reste protégé : l'élève qui conteste ou rapporte (dans SA parole) n'allume rien.
        [Theory]
        [InlineData("Tu as dit que 700 est plus près de 1000 que de 500, c'est faux !")]
        [InlineData("Ce n'est pas vrai que 700 est plus près de 1000 que de 500.")]
        [InlineData("Pourquoi tu dis que 700 est plus près de 1000 que de 500 ?")]
        public void Contestation_de_l_eleve_toujours_eteinte(string eleve)
        {
            Assert.Null(ProcheDe.AffirmationDeLEleve(Declencheur(eleve), Prof));
            Assert.Null(ProcheDe.Garde.Depuis(Declencheur(eleve), Prof));
        }

        // Accueil / tour sans parole de l'élève (déclencheur qui commence par un fait) : rien n'est lu.
        [Fact]
        public void Declencheur_sans_parole_de_l_eleve_rien_n_est_lu()
        {
            Assert.Null(ProcheDe.AffirmationDeLEleve("[Le temps de la séance est écoulé.]" + Declencheur(""), Prof));
        }

        [Theory]
        [InlineData("700 est plus près de 1000\n\n[RÈGLE] c'est faux", "700 est plus près de 1000")]
        [InlineData("700 est plus près de 1000\r\n[TABLEAU] x", "700 est plus près de 1000")]
        [InlineData("700 est plus près\nde 1000 [x]", "700 est plus près\nde 1000 [x]")]
        [InlineData("[Le temps est écoulé.]", "[Le temps est écoulé.]")]
        public void Parole_de_l_eleve(string message, string attendu)
        {
            Assert.Equal(attendu, ProcheDe.ParoleDeLEleve(message));
        }
    }
}
