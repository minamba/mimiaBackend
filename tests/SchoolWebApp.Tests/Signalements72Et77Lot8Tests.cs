using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// KO du retest du lot 8 (Adam, 30/11/2026, prod 1.0.0+26c5fef), messages EXACTS des fils joints aux signalements
    /// (fil-lot8-f72.txt, fil-lot8-m77.txt).
    ///
    /// #72 : « Oui, « froid » est bien le contraire de « chaud » ! Jour. » → « oui » → « Oui, « jour » et « nuit » vont bien
    /// ensemble ! ». Le fait « ne répond à aucune question » partait bien (diagnostic : FaitSansReponse non nul, aucun juge
    /// avant lui), mais le modèle a repris l'ouverture « Oui, … ! » de son message. Le fait nomme maintenant le mot donné
    /// (« Jour ») et impose une relance en question.
    ///
    /// #77 : « Avant 1000, et après 500. Mets la flèche du 700 sur le dessin. » était lu « 500, mets-la » : la lecture des
    /// nombres s'ouvrait sur 500 (image + « lis ce nombre à voix haute ») et remplaçait le dessin, deux tours de suite.
    /// </summary>
    public class Signalements72Et77Lot8Tests
    {
        // ───────────── #72 ─────────────
        private const string P72_2 = "Toute ta dictée est déjà corrigée, « sac », « pot », « rue », « nez » et « chat » sont tous justes !\n\n[TABLEAU_EFFACE]\n\nOn passe aux contraires. Chaud.";
        private const string P72_3 = "Ah, tu n'as plus envie de répondre à celle-ci, pas de souci !\n\n[ARDOISE]\ngrand → petit\nchaud → ?\n[/ARDOISE]\n\nRegarde comment il fait dehors en été, et comment il fait en hiver : qu'est-ce qui est le contraire de « chaud » ?";
        private const string P72_4 = "Oui, « froid » est bien le contraire de « chaud » !\n\nJour.";
        private const string P72_5 = "Oui, « jour » et « nuit » vont bien ensemble !\n\nFroid.";

        [Fact]
        public void Lot8_72_etape4_oui_apres_jour_le_fait_nomme_jour_et_interdit_oui()
        {
            var fait = CalculAuTableau.FaitSansReponse(new[] { P72_2, P72_3, P72_4 }, "oui");
            Assert.NotNull(fait);
            Assert.Contains("ce n'est PAS une réponse pour « Jour »", fait);
            Assert.Contains("NE COMMENCE PAS par « Oui »", fait);
            Assert.Contains("« Quel est le contraire de « jour » ? »", fait);
            Assert.DoesNotContain("nuit", fait);
        }

        [Fact]
        public void Lot8_72_etape5_oui_apres_froid_le_fait_nomme_froid()
        {
            var fait = CalculAuTableau.FaitSansReponse(new[] { P72_3, P72_4, P72_5 }, "oui");
            Assert.NotNull(fait);
            Assert.Contains("pour « Froid »", fait);
            Assert.Contains("ne redonne pas un mot déjà trouvé", fait);
            Assert.DoesNotContain("chaud", fait);
        }

        [Fact]
        public void Lot5_72_message_d_adrien_nomme_grand()
        {
            var fait = CalculAuTableau.FaitSansReponse(new[] { "D'accord, on fait ça. Je te donne un mot, et tu me dis son contraire. Grand." }, "oui");
            Assert.NotNull(fait);
            Assert.Contains("pour « Grand »", fait);
            Assert.DoesNotContain("petit", fait);
        }

        [Theory]
        // Pas de mot donné à la fin : l'ancien fait (sans mot) reste.
        [InlineData("Les contraires, c'est deux mots qui veulent dire l'inverse. C'est parti.")]
        [InlineData("Je te donne un mot et tu me dis son contraire. Voilà.")]
        [InlineData("Bravo, tu as tout trouvé !")]
        [InlineData("Le chat dort sur le canapé, et la souris en profite pour sortir de son trou.")]
        public void Lot8_72_sans_mot_donne_ancien_fait(string professeur)
        {
            var fait = CalculAuTableau.FaitSansReponse(new[] { professeur }, "oui");
            Assert.NotNull(fait);
            Assert.Contains("ton dernier message n'en posait pas", fait);
            Assert.DoesNotContain("PAS une réponse pour", fait);
        }

        [Theory]
        // Une vraie question : pas de fait « aucune question » (inchangé).
        [InlineData("Oui, « froid » est bien le contraire de « chaud » ! Quel est le contraire de « jour » ?")]
        [InlineData("Jour. Dis-moi si « nuit » est son contraire.")]
        public void Lot8_72_contre_cas_question(string professeur)
        {
            var fait = CalculAuTableau.FaitSansReponse(new[] { professeur }, "oui");
            Assert.True(fait is null || !fait.Contains("AUCUNE QUESTION"));
        }

        [Fact]
        public void Lot8_72_une_vraie_reponse_ne_recoit_rien()
        {
            Assert.Null(CalculAuTableau.FaitApresUneAttente(new[] { P72_4 }, "nuit"));
        }

        // ───────────── #77 ─────────────
        private const string Eleve77_3 = "Avant 1000, et après 500. Mets la flèche du 700 sur le dessin.";
        private const string Eleve77_4 = "Mais 700 est plus près de 500 que de 1000, non ? Et sur le tableau il y a juste 500, pas la flèche du 700.";

        [Theory]
        [InlineData(Eleve77_3)]
        [InlineData(Eleve77_4)]
        [InlineData("Après 500. Mets le point sur 700.")]
        [InlineData("C'est 700, mets l'image de la droite.")]
        public void Lot8_77_messages_exacts_pas_de_demande_d_affichage(string eleve)
        {
            Assert.Null(LectureDesNombres.NombreDemande(eleve, "CE1", pourquoiPas: false));
            Assert.Null(LectureDesNombres.CanoniqueDemande(eleve));
        }

        [Fact]
        public void Lot8_77_message_exact_n_ouvre_pas_la_lecture()
        {
            var recents = new List<(string?, string?, bool?)>
            {
                ("assistant", "Je te la redessine tout de suite, Adam.\n\n[ARDOISE]\n0         500        1000\n|----------|----------|\n           ↑\n          500\n[/ARDOISE]\n\nOn a déjà placé 500 au milieu. Compte avec moi à partir de 500 : 500, 600, 700... Est-ce que tu arrives à 700 avant ou après d'arriver à 1000 ?", null),
            };
            Assert.False(LectureDesNombres.EnCours(recents, Eleve77_3, "CE1"));
        }

        [Theory]
        // Contre-cas : les vraies demandes « nombre puis verbe + pronom » restent lues (#51).
        [InlineData("Je préfère le 34, affiche-le s'il te plaît.", "34")]
        [InlineData("trente-quatre, montre-le-moi", "34")]
        [InlineData("Le 34, mets le au tableau", "34")]
        [InlineData("Le 34, écris-le.", "34")]
        [InlineData("Le 34 et montre le moi", "34")]
        [InlineData("Le 34, affiche la", "34")]
        public void Lot8_77_contre_cas_vraies_demandes(string eleve, string attendu)
        {
            Assert.Equal(attendu, LectureDesNombres.CanoniqueDemande(eleve));
        }
    }
}
