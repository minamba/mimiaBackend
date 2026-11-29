using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #86 (Adam, CE1, lire un tableau) : « La pomme » validée comme fruit préféré par le plus d'élèves
    /// alors que le tableau donne Fraise 7 &gt; Pomme 5. Juge seul, sans base ni modèle.
    /// </summary>
    public class LectureDeTableauTests
    {
        private const string Message86 =
            "Voici un petit tableau à lire !\n[ARDOISE]Fruits préférés de la classe\nPomme : 5 élèves\nBanane : 3 élèves\nFraise : 7 élèves[/ARDOISE]\n"
            + "Regarde bien. Quel est le fruit préféré par le plus d'élèves ?";

        private static CalculAuTableau.Verdict? Juger(string reponse, params string[] prof) => LectureDeTableau.Juger(prof, reponse);

        [Theory]
        [InlineData("La pomme, c'est le plus.")]
        [InlineData("pomme")]
        [InlineData("La banane")]
        [InlineData("les pommes")]
        public void Une_autre_ligne_que_la_plus_grande_est_fausse(string reponse)
        {
            var v = Juger(reponse, Message86);
            Assert.NotNull(v);
            Assert.Equal(CalculAuTableau.Jugement.Faux, v!.Jugement);
            Assert.StartsWith("Fraise", v.Attendu);
            Assert.Contains("5, 3 et 7", v.Indice);
            Assert.DoesNotContain("Fraise", v.Indice);
            Assert.Contains("FAUX", CalculAuTableau.Fait(v));
        }

        [Theory]
        [InlineData("La fraise !")]
        [InlineData("fraises")]
        [InlineData("C'est la Fraise avec 7")]
        [InlineData("la fraise ?")]
        public void La_plus_grande_ligne_est_juste(string reponse)
        {
            var v = Juger(reponse, Message86);
            Assert.Equal(CalculAuTableau.Jugement.Juste, v?.Jugement);
        }

        [Fact]
        public void Le_moins_attend_la_plus_petite_ligne()
        {
            var prof = Message86.Replace("par le plus d'élèves", "par le moins d'élèves");
            Assert.Equal(CalculAuTableau.Jugement.Juste, Juger("la banane", prof)?.Jugement);
            Assert.Equal(CalculAuTableau.Jugement.Faux, Juger("la fraise", prof)?.Jugement);
        }

        [Fact]
        public void Le_tableau_du_message_d_avant_et_la_question_ensuite()
        {
            var tableau = "[ARDOISE]| Fruit | Élèves |\n|---|---|\n| Pomme | 5 |\n| Banane | 3 |\n| Fraise | 7 |[/ARDOISE]\nTu as bien lu ?";
            Assert.Equal(CalculAuTableau.Jugement.Faux, Juger("la pomme", tableau, "Super. Alors, quel fruit a le plus de votes ?")?.Jugement);
        }

        [Fact]
        public void Une_seule_ligne_sur_une_ligne_avec_des_barres_obliques()
        {
            var prof = "[ARDOISE]Fruits préférés : Pomme : 5 élèves / Banane : 3 élèves / Fraise : 7 élèves[/ARDOISE] Quel fruit est le plus aimé ?";
            // « Fruits préférés : Pomme : 5 » ne se lit pas (titre collé) : il reste Banane et Fraise, « pomme » n'est pas jugée.
            Assert.Equal(CalculAuTableau.Jugement.Juste, Juger("la fraise", prof)?.Jugement);
            Assert.Null(Juger("la pomme", prof));
        }

        [Fact]
        public void Entre_deux_lignes_citees_on_ne_compare_qu_elles()
        {
            var prof = Message86.Replace("Quel est le fruit préféré par le plus d'élèves ?", "Entre la pomme et la banane, laquelle a le plus d'élèves ?");
            Assert.Equal(CalculAuTableau.Jugement.Juste, Juger("la pomme", prof)?.Jugement);
            Assert.Equal(CalculAuTableau.Jugement.Faux, Juger("la banane", prof)?.Jugement);
        }

        [Theory]
        // Question fermée sur une seule ligne, combien, rang, autre question à la fin, plusieurs lignes, négation, égalité.
        [InlineData("Est-ce que la pomme est le fruit le plus aimé ?", "oui la pomme")]
        [InlineData("Combien d'élèves ont choisi le fruit le plus aimé ?", "la pomme")]
        [InlineData("Quel est le deuxième fruit le plus aimé ?", "la pomme")]
        [InlineData("Quel fruit est le plus aimé ? Tu veux un indice ?", "la pomme")]
        [InlineData("Quel fruit est le plus aimé ?", "pomme ou fraise")]
        [InlineData("Quel fruit est le plus aimé ?", "pas la pomme")]
        [InlineData("Quel fruit est le plus aimé ?", "je sais pas")]
        public void Pas_de_verdict_quand_ce_n_est_pas_sur(string question, string reponse)
        {
            var prof = Message86.Replace("Quel est le fruit préféré par le plus d'élèves ?", question);
            Assert.Null(Juger(reponse, prof));
        }

        [Fact]
        public void Egalite_en_tete_pas_de_verdict()
        {
            var prof = Message86.Replace("Fraise : 7", "Fraise : 5");
            Assert.Null(Juger("la pomme", prof));
        }

        [Fact]
        public void Tableau_efface_ou_calcul_pas_de_verdict()
        {
            Assert.Null(Juger("la pomme", Message86.Replace("Quel est le fruit préféré par le plus d'élèves ?", "Bravo !"),
                "[TABLEAU_EFFACE] Quel fruit est le plus aimé ?"));
            Assert.Null(Juger("Léa", "[ARDOISE]Léa : 5 + 3\nTom : 4 + 2[/ARDOISE] Qui a le plus de billes ?"));
        }
    }
}
