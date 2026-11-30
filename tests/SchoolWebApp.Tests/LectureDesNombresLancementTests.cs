using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LE PROFESSEUR LANCE LUI-MÊME LA LECTURE (Camara, 30/11/2026, Zakariya au CP) : « On repart sur la lecture des nombres,
    /// Zakariya ! Regarde bien ce nouveau nombre. » + un nombre au tableau, sans « oui » de l'enfant. Le nombre était retiré,
    /// le tableau restait vide. Désormais : annonce = le nombre reste ; sans annonce, il part, et l'annonce orpheline aussi.
    /// </summary>
    public class LectureDesNombresLancementTests
    {
        private const string Maths = "nora-maths";
        private const string Balise = "[LECTURE_IMAGE:nombre]73[/LECTURE_IMAGE]";

        private static bool Permis(string? message = "Je vois rien au tableau.", bool controle = false, string slug = Maths) =>
            LectureDesNombres.LancementPermis(slug, "CP", controle, message);

        [Theory]
        [InlineData("On repart sur la lecture des nombres, Zakariya !")]
        [InlineData("On repart sur la lecture des nombres, Zakariya ?")]
        [InlineData("Tu veux qu'on lise des nombres ?")]
        [InlineData("On continue la lecture des nombres.")]
        [InlineData("On va lire des nombres !")]
        public void L_annonce_est_reconnue(string phrase)
        {
            Assert.True(LectureDesNombres.LanceLaLecture(phrase));
        }

        [Theory]
        [InlineData("Bravo, tu lis très bien les nombres !")]
        [InlineData("On a fait la lecture des nombres hier.")]
        [InlineData("Regarde bien ce nouveau nombre.")]
        [InlineData("On lit des énoncés de problèmes.")]
        public void Ce_qui_n_annonce_pas_la_lecture(string phrase)
        {
            Assert.False(LectureDesNombres.LanceLaLecture(phrase));
        }

        [Fact]
        public void Le_cas_de_Zakariya_garde_son_nombre()
        {
            var texte = "On repart sur la lecture des nombres, Zakariya !\n\nRegarde bien ce nouveau nombre.\n\n[ARDOISE]\n" + Balise + "\n[/ARDOISE]";
            Assert.True(LectureDesNombres.GardeSonNombre(texte, Permis()));
            Assert.Equal("73", LectureDesNombres.Affiche(texte)?.Cible);
        }

        [Fact]
        public void Sans_annonce_le_nombre_recopie_part_avec_son_annonce_et_le_tableau_vide()
        {
            var texte = "Super, bien joué !\n\nRegarde bien ce nouveau nombre.\n\n[ARDOISE]\n" + Balise + "\n[/ARDOISE]";
            Assert.False(LectureDesNombres.GardeSonNombre(texte, Permis()));

            var propre = LectureDesNombres.SansBaliseHorsLecture(texte, out var retire);
            Assert.True(retire);
            Assert.Equal("Super, bien joué !", propre);
        }

        [Fact]
        public void Un_tableau_vide_et_son_annonce_partent_meme_sans_balise()
        {
            var propre = LectureDesNombres.SansBaliseHorsLecture(
                "Ah oui, pardon Zakariya ! Regarde bien ce nombre.\n\n[ARDOISE]\n\n[/ARDOISE]", out var retire);
            Assert.True(retire);
            Assert.Equal("Ah oui, pardon Zakariya !", propre);
        }

        [Fact]
        public void Un_texte_sans_tableau_ni_balise_revient_tel_quel()
        {
            const string texte = "Combien font 5 + 3 ?";
            Assert.Equal(texte, LectureDesNombres.SansBaliseHorsLecture(texte, out var retire));
            Assert.False(retire);
        }

        [Theory]
        [InlineData("On arrête les nombres", false)]
        [InlineData("Je veux un autre exercice", false)]
        [InlineData("Maintenant on fait une addition", false)]
        [InlineData("oui", true)]
        public void Le_lancement_suit_la_demande_de_l_eleve(string message, bool attendu)
        {
            Assert.Equal(attendu, Permis(message));
        }

        [Fact]
        public void Jamais_pendant_un_controle_ni_hors_des_maths()
        {
            Assert.False(Permis(controle: true));
            Assert.False(Permis(slug: "lina-francais"));
        }

        [Fact]
        public void Le_filtre_du_flux_laisse_passer_le_nombre_annonce()
        {
            var filtre = new FiltreBaliseNombreHorsLecture(retenirTout: false, lancementPermis: true);
            var sortie = filtre.Passer("On repart sur la lecture des nombres ! [ARDOISE][LECTURE_IMAGE:nom")
                + filtre.Passer("bre]73[/LECTURE_IMAGE][/ARDOISE]") + filtre.Terminer();
            Assert.Contains(Balise, sortie);
            Assert.True(filtre.AGarde);
        }

        [Fact]
        public void Le_filtre_retire_toujours_un_nombre_sans_annonce()
        {
            var filtre = new FiltreBaliseNombreHorsLecture(retenirTout: false, lancementPermis: true);
            var sortie = filtre.Passer("Bravo ! [ARDOISE]" + Balise) + filtre.Passer("[/ARDOISE]") + filtre.Terminer();
            Assert.DoesNotContain("LECTURE_IMAGE", sortie);
            Assert.True(filtre.ARetire);
        }

        [Fact]
        public void Le_filtre_qui_retient_tout_garde_aussi_le_nombre_annonce()
        {
            var filtre = new FiltreBaliseNombreHorsLecture(retenirTout: true, lancementPermis: true);
            filtre.Passer("On repart sur la lecture des nombres ! [ARDOISE]" + Balise + "[/ARDOISE]");
            Assert.Contains(Balise, filtre.Terminer());
        }
    }
}
