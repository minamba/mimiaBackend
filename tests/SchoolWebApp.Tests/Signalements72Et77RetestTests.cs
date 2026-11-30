using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// KO du retest du lot 5 (Adam, 30/11/2026), messages EXACTS des fiches adam-ko-72 / adam-ko-77.
    ///
    /// #72 : Adrien « D'accord, on fait ça. Je te donne un mot, et tu me dis son contraire. Grand. », l'élève « oui » →
    /// « Oui, « petit » est le contraire de « grand » ! ». Le fait #72 ne lisait qu'une question d'ATTENTE (« Prête ? ») :
    /// ici il n'y a AUCUNE question, donc aucun fait. Un « oui » seul ne répond à rien quand le dernier message ne pose
    /// aucune question.
    ///
    /// #77 : Nora demande si 700 est avant ou après 500 ; l'élève « Après. Mets la flèche du 700 sur le dessin. » →
    /// « Pas encore, Adam. Recomptons ensemble : 498, 499, 500... ». Le juge de SUITE lisait « après 500 ? » comme « quel
    /// nombre vient juste après 500 » (attendu 501) et jugeait le 700 de la demande FAUX. Une question à choix « avant ou
    /// après N » (ou « X vient-il après N ? ») n'est pas une question de suite.
    /// </summary>
    public class Signalements72Et77RetestTests
    {
        // ───────────── #72 ─────────────

        private const string Adrien72 = "D'accord, on fait ça. Je te donne un mot, et tu me dis son contraire. Grand.";

        [Fact]
        public void Ko72_oui_au_mot_donne_sans_question_recoit_le_fait()
        {
            var fait = CalculAuTableau.FaitSansReponse(new[] { Adrien72 }, "oui");
            Assert.NotNull(fait);
            Assert.Contains("NE RÉPOND À AUCUNE QUESTION", fait);
            Assert.Contains("ne valide rien", fait);
            Assert.DoesNotContain("petit", fait);
        }

        [Theory]
        [InlineData("ok")]
        [InlineData("d'accord")]
        [InlineData("Oui !")]
        [InlineData("ouii 👍")]
        public void Ko72_autres_acquiescements_seuls(string eleve)
        {
            Assert.NotNull(CalculAuTableau.FaitApresUneAttente(new[] { Adrien72 }, eleve));
        }

        [Theory]
        // Une vraie question fermée : « oui » y répond (#78 et suivants gardent la main).
        [InlineData("Est-ce que « petit » est le contraire de « grand » ?")]
        [InlineData("Tu as compris la règle ?")]
        // Pas de « ? » mais une question indirecte ou un choix oui/non : « oui » est une vraie réponse.
        [InlineData("Dis-moi si « petit » est le contraire de « grand ».")]
        [InlineData("Réponds par oui ou par non : « petit » est le contraire de « grand ».")]
        [InlineData("Vrai ou faux : le contraire de grand est petit.")]
        // Évaluation, dictée : leurs propres règles.
        [InlineData("On commence la dictée. Premier mot : chat.")]
        [InlineData("[DEBUT_EVALUATION] Premier mot : grand.")]
        public void Ko72_contre_cas_pas_de_fait(string professeur)
        {
            Assert.Null(CalculAuTableau.FaitApresUneAttente(new[] { professeur }, "oui"));
        }

        [Theory]
        // L'élève répond vraiment : rien ne change.
        [InlineData("petit")]
        [InlineData("oui petit")]
        [InlineData("je sais pas")]
        public void Ko72_vraie_reponse_pas_de_fait(string eleve)
        {
            Assert.Null(CalculAuTableau.FaitApresUneAttente(new[] { Adrien72 }, eleve));
        }

        [Fact]
        public void Ko72_l_ancienne_question_d_attente_garde_son_fait()
        {
            var fait = CalculAuTableau.FaitApresUneAttente(
                new[] { "Je te donne un mot, et tu me dis son contraire. Prête ?\n[ARDOISE]grand[/ARDOISE]" }, "oui");
            Assert.NotNull(fait);
            Assert.Contains("« Prête ? »", fait);
        }

        // ───────────── #77 ─────────────

        private const string Eleve77 = "Après. Mets la flèche du 700 sur le dessin.";

        [Theory]
        [InlineData("Voilà ta droite ! 700, il est avant ou après 500 ?")]
        [InlineData("Regarde bien la droite. Est-ce que 700 vient avant ou après 500 ?")]
        [InlineData("Où se trouve 700 : avant ou après 500 ?")]
        [InlineData("Est-ce que 700 vient après 500 ?")]
        [InlineData("700 est-il après 500 ?")]
        [InlineData("Selon toi, 700 se trouve après ou avant 500 ?")]
        public void Ko77_question_avant_ou_apres_n_est_pas_une_suite(string nora)
        {
            var messages = new[]
            {
                "Montre-moi où se trouve le nombre 6.",
                "[ARDOISE]\n0         500        1000\n|----------|----------|\n           ↑\n          500\n[/ARDOISE]\n" + nora,
            };
            var v = CalculAuTableau.Juger(messages, Eleve77);
            Assert.True(v is null || v.Jugement != CalculAuTableau.Jugement.Faux,
                $"verdict inattendu : {v?.Jugement} (attendu {v?.Attendu}) pour « {nora} »");
            Assert.Null(CalculAuTableau.ReponseCherchee(messages, Eleve77));
        }

        // Question EXACTE de Nora (journal d'Adam, m77/journal.txt, 02:35:35) + réponse « Après » seule → pas FAUX.
        private const string Nora77Exacte = "Maintenant, dis-moi : 700, c'est avant ou après 500 ?";

        [Theory]
        [InlineData("Après")]
        [InlineData("Après.")]
        [InlineData(Eleve77)]
        public void Ko77_question_exacte_de_Nora_apres_est_juste(string eleve)
        {
            var messages = new[]
            {
                "[ARDOISE]\n0         500        1000\n|----------|----------|\n           ↑\n          500\n[/ARDOISE]\n" + Nora77Exacte,
            };
            var v = CalculAuTableau.Juger(messages, eleve);
            Assert.True(v is null || v.Jugement != CalculAuTableau.Jugement.Faux,
                $"verdict inattendu : {v?.Jugement} (attendu {v?.Attendu}) pour « {eleve} »");
            Assert.Null(CalculAuTableau.ReponseCherchee(messages, eleve));
        }

        [Theory]
        // Contre-cas : les vraies questions de suite restent jugées.
        [InlineData("Quel nombre vient juste après 500 ?", "501", "700")]
        [InlineData("Et après 73 ?", "74", "80")]
        [InlineData("Qu'est-ce qui vient avant 80 ?", "79", "70")]
        public void Ko77_contre_cas_la_suite_reste_jugee(string nora, string attendu, string faux)
        {
            var v = CalculAuTableau.Juger(new[] { nora }, faux);
            Assert.NotNull(v);
            Assert.Equal(CalculAuTableau.Jugement.Faux, v!.Jugement);
            Assert.Equal(attendu, v.Attendu);
        }
    }
}
