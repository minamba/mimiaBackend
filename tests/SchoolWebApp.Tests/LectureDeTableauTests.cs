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

        // #86 v2 (Ismail) : adjectif inverse nommé → le plus petit nombre est la bonne réponse.
        [Theory]
        [InlineData("Chat : 4 kg\nChien : 12 kg\nLapin : 2 kg", "Quel animal est le plus léger ?", "le lapin", "le chien")]
        [InlineData("Léa : 9 ans\nTom : 7 ans\nNina : 11 ans", "Qui est le plus jeune ?", "Tom", "Nina")]
        [InlineData("Lundi : 12 degrés\nMardi : 4 degrés\nMercredi : 8 degrés", "Quel jour a été le plus froid ?", "mardi", "lundi")]
        [InlineData("Rouge : 15 cm\nBleu : 6 cm\nVert : 10 cm", "Quel ruban est le plus court ?", "le bleu", "le rouge")]
        [InlineData("Chat : 4 kg\nChien : 12 kg\nLapin : 2 kg", "Quel animal est le moins lourd ?", "le lapin", "le chien")]
        [InlineData("Chat : 4 kg\nChien : 12 kg\nLapin : 2 kg", "Quel animal est le moins léger ?", "le chien", "le lapin")]
        public void Adjectif_inverse_attend_la_plus_petite_ligne(string tableau, string question, string juste, string faux)
        {
            var prof = $"[ARDOISE]{tableau}[/ARDOISE]\n{question}";
            Assert.Equal(CalculAuTableau.Jugement.Juste, Juger(juste, prof)?.Jugement);
            Assert.Equal(CalculAuTableau.Jugement.Faux, Juger(faux, prof)?.Jugement);
        }

        // #86 v2 : adjectif hors liste blanche (le sens dépend de ce que mesure le tableau) → aucun verdict, ni juste ni faux.
        [Theory]
        [InlineData("Léa : 12 s\nTom : 9 s\nSam : 15 s", "Qui est le plus rapide ?")]
        [InlineData("Léa : 12 s\nTom : 9 s\nSam : 15 s", "Qui est le plus lent ?")]
        [InlineData("Léa : 12 s\nTom : 9 s\nSam : 15 s", "Qui a couru le plus vite ?")]
        [InlineData("Léa : 9 ans\nTom : 7 ans\nNina : 11 ans", "Qui est le plus vieux ?")]
        [InlineData("Lundi : 12 degrés\nMardi : 4 degrés\nMercredi : 8 degrés", "Quel jour a été le plus chaud ?")]
        public void Adjectif_hors_liste_pas_de_verdict(string tableau, string question)
        {
            var prof = $"[ARDOISE]{tableau}[/ARDOISE]\n{question}";
            Assert.Null(Juger("Tom", prof));
            Assert.Null(Juger("Sam", prof));
            Assert.Null(Juger("Léa", prof));
            Assert.Null(Juger("lundi", prof));
            Assert.Null(Juger("mardi", prof));
        }

        [Fact]
        public void Adjectif_aligne_et_plus_seul_attendent_la_plus_grande_ligne()
        {
            const string tableau = "[ARDOISE]Chat : 4 kg\nChien : 12 kg\nLapin : 2 kg[/ARDOISE]\n";
            Assert.Equal(CalculAuTableau.Jugement.Juste, Juger("le chien", tableau + "Quel animal est le plus lourd ?")?.Jugement);
            Assert.Equal(CalculAuTableau.Jugement.Faux, Juger("le lapin", tableau + "Quel animal est le plus lourd ?")?.Jugement);
            Assert.Equal(CalculAuTableau.Jugement.Juste, Juger("le chien", tableau + "Lequel pèse le plus ?")?.Jugement);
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

        // KO au retest d'Adam (29/11, prod c84624c) : tableau en colonnes SANS barre en début de ligne (« Chat        | 4 kg »).
        private const string TableauAnimaux =
            "[ARDOISE]Animal       | Poids\nChat         | 4 kg\nChien        | 15 kg\nCheval       | 500 kg\nLapin        | 2 kg[/ARDOISE]\n";

        [Theory]
        [InlineData(TableauAnimaux)]
        [InlineData("[ARDOISE]```\nAnimal | Poids\n-------|------\nChat   | 4 kg\nChien  | 15 kg\nCheval | 500 kg\nLapin  | 2 kg\n```[/ARDOISE]\n")]
        [InlineData("[ARDOISE]Animal\t| Poids\nChat\t| 4 kg\nChien\t| 15 kg\nCheval\t| 500 kg\nLapin\t| 2 kg[/ARDOISE]\n")]
        public void Ko_retest_adam_le_chien_n_est_pas_le_plus_lourd(string tableau)
        {
            var prof = tableau + "Regarde bien le tableau. Quel est l'animal le plus lourd ?";
            var v = Juger("Le chien, c'est le plus lourd.", prof);
            Assert.Equal(CalculAuTableau.Jugement.Faux, v?.Jugement);
            Assert.StartsWith("Cheval", v!.Attendu);
            Assert.Contains("4, 15, 500 et 2", v.Indice);
            Assert.Equal(CalculAuTableau.Jugement.Juste, Juger("Le cheval !", prof)?.Jugement);
            // À côté (justes chez Adam) : « le plus léger → Le lapin ».
            var leger = tableau + "Regarde bien le tableau. Quel est l'animal le plus léger ?";
            Assert.Equal(CalculAuTableau.Jugement.Juste, Juger("Le lapin", leger)?.Jugement);
            Assert.Equal(CalculAuTableau.Jugement.Faux, Juger("Le chat", leger)?.Jugement);
        }

        [Fact]
        public void Barres_sans_tableau_lisible_pas_de_verdict()
        {
            // Trois colonnes, ou deux lignes au même nom : on ne sait pas lire → le professeur juge seul.
            Assert.Null(Juger("le chien", "[ARDOISE]Chat | 4 | 30\nChien | 15 | 60[/ARDOISE] Quel animal est le plus lourd ?"));
            Assert.Null(Juger("le chien", "[ARDOISE]Chat | 4\nChat | 15[/ARDOISE] Quel animal est le plus lourd ?"));
        }

        // #86, verdict d'Ismail du 29/11 : « 1 000 » était lu 1 → « le chien » jugé JUSTE. Nombre à milliers ou à virgule
        // = on ne sait pas lire → aucun verdict (le professeur juge seul).
        [Theory]
        [InlineData("Cheval | 1 000 kg")]
        [InlineData("Cheval | 1 000 kg")]
        [InlineData("Cheval | 1 000 kg")]
        [InlineData("| Cheval | 12 500 kg |")]
        public void Milliers_en_colonnes_pas_de_verdict(string cheval)
        {
            var prof = "[ARDOISE]Animal | Poids\nChat | 4 kg\nChien | 15 kg\n" + cheval + "\nLapin | 2 kg[/ARDOISE] Quel est l'animal le plus lourd ?";
            Assert.Null(Juger("Le chien", prof));
            Assert.Null(Juger("Le cheval", prof));
        }

        [Theory]
        [InlineData("Cheval : 1 000 kg")]
        [InlineData("Cheval : 1 000 kg")]
        [InlineData("- Cheval = 12 500 kg")]
        public void Milliers_format_nom_deux_points_pas_de_verdict(string cheval)
        {
            var prof = "[ARDOISE]Chat : 4 kg\nChien : 15 kg\n" + cheval + "\nLapin : 2 kg[/ARDOISE] Quel est l'animal le plus lourd ?";
            Assert.Null(Juger("Le chien", prof));
            Assert.Null(Juger("Le cheval", prof));
        }

        [Theory]
        [InlineData("Poire | 3,50 €")]
        [InlineData("Poire | 3.5 €")]
        [InlineData("Poire : 3,50 €")]
        public void Decimale_pas_de_verdict(string poire)
        {
            var prof = "[ARDOISE]Pomme | 2 €\n" + poire + "\nBanane | 1 €[/ARDOISE] Quel est le fruit le plus cher ?";
            Assert.Null(Juger("La pomme", prof));
            Assert.Null(Juger("La poire", prof));
        }
    }
}
