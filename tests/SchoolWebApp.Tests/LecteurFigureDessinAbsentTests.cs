using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #79 (Adam, CE1 / Maths / Fractions) : « Regarde cette pizza : » au-dessus d'un tableau qui ne porte que
    /// la phrase « Pizza coupée en 2 parts égales », puis « Regarde bien le dessin de la pizza ». Le fait du tour dit au
    /// professeur que le tableau ne montre aucun dessin, et comment le tracer. Fonctions pures : aucune base.
    /// </summary>
    public class LecteurFigureDessinAbsentTests
    {
        private const string TourPizza =
            "Oui, 820 est plus grand, bravo !\n\nPour les fractions, on commence par la moitié. Regarde cette pizza :\n\n"
            + "[ARDOISE]\nPizza coupée en 2 parts égales\n[/ARDOISE]\n\n"
            + "Si je coupe une pizza en 2 parts égales et que je mange une part, j'ai mangé quelle fraction de la pizza ?";

        private const string TourDessinDeLaPizza =
            "Pas tout à fait, Adam. Regarde bien le dessin de la pizza : elle est coupée en combien de parts en tout ?";

        private const string PizzaTracee =
            "Regarde cette pizza :\n[ARDOISE]\n[FIGURE]\ndisque partagé en 2 parts égales, 1 coloriée\n[/FIGURE]\n[/ARDOISE]\n"
            + "Quelle fraction est coloriée ?";

        private static string? Fait(params string?[] messagesDuProf) => LecteurFigure.FaitDessinAbsent(messagesDuProf);

        [Fact]
        public void Le_tour_du_signalement_regarde_cette_pizza_sur_un_tableau_de_texte()
        {
            var fait = Fait("Regarde les dizaines de chaque nombre.\n[ARDOISE]\n820 et 802\n[/ARDOISE]", TourPizza);
            Assert.NotNull(fait);
            Assert.Contains("LE TABLEAU NE MONTRE AUCUN DESSIN", fait);
            Assert.Contains("« regarde cette pizza »", fait);
            Assert.Contains("disque partagé en 2 parts égales, 1 coloriée", fait);
        }

        [Fact]
        public void Le_tour_suivant_le_dessin_de_la_pizza_le_tableau_est_toujours_du_texte()
        {
            var fait = Fait(TourPizza, TourDessinDeLaPizza);
            Assert.NotNull(fait);
            Assert.Contains("« regarde bien le dessin »", fait);
        }

        [Theory]
        [InlineData("Observe ces parts : laquelle est la plus grande ?")]
        [InlineData("Voici le cercle partagé en 4.")]
        [InlineData("Regardez bien cette tablette de chocolat.")]
        [InlineData("Tu vois, le dessin au tableau montre 3 parts.")]
        [InlineData("Regarde l’image : combien de parts ?")]
        [InlineData("Voici le cercle partagé en 4 parts.")]
        [InlineData("Regarde la pizza partagée par Léo.")]
        [InlineData("Observe ces morceaux de tarte.")]
        [InlineData("Regarde le dessin de la tablette : 6 carreaux.")]
        [InlineData("Tu as bien regardé la pizza ?")]
        public void D_autres_renvois_a_un_dessin_sur_un_tableau_de_texte(string message)
        {
            Assert.NotNull(Fait("[ARDOISE]\n1/2 = la moitié\n[/ARDOISE]", message));
        }

        [Fact]
        public void Un_tableau_efface_ne_montre_plus_la_figure_d_avant()
        {
            Assert.NotNull(Fait(PizzaTracee, "[TABLEAU_EFFACE]\nRegarde ce triangle."));
        }

        [Fact]
        public void La_pizza_tracee_par_figure_rien_a_dire()
        {
            Assert.Null(Fait(PizzaTracee));
            Assert.Null(Fait(PizzaTracee, TourDessinDeLaPizza));
        }

        [Theory]
        [InlineData("Regarde ce schéma :\n[ARDOISE]\n<svg viewBox=\"0 0 400 300\"><circle cx=\"200\" cy=\"150\" r=\"100\"/></svg>\n[/ARDOISE]")]
        [InlineData("Regarde le schéma :\n[ARDOISE]\nSCHEMA:svt-respiratoire\n[/ARDOISE]")]
        [InlineData("Regarde ce triangle :\n[ARDOISE]\nVoici :\n[/ARDOISE]\n[ARDOISE]\n[FIGURE]\ntriangle ABC équilatéral\n[/FIGURE]\n[/ARDOISE]")]
        public void Un_svg_une_figure_de_la_bibliotheque_ou_une_des_ardoises_qui_dessine(string message)
        {
            Assert.Null(Fait(message));
        }

        [Theory]
        [InlineData("Fais un dessin sur ton cahier, puis envoie-moi une photo.")]
        [InlineData("Regarde bien ton dessin : la droite n'est pas droite.")]
        [InlineData("Regarde le schéma de ton exercice.")]
        [InlineData("Regarde l'image de 3 par la fonction f.")]
        [InlineData("Regarde l'image par f de 2.")]
        [InlineData("Regarde le carré de 5 : 25.")]
        [InlineData("Regarde ce triangle sur ton cahier.")]
        [InlineData("Regarde bien la figure : (AB) n'est pas perpendiculaire.")]
        [InlineData("Regarde les dizaines de chaque nombre : combien y a-t-il de dizaines dans 820 ?")]
        [InlineData("Si je coupe une pizza en 2 parts égales, quelle fraction ai-je mangée ?")]
        [InlineData("Voici la part de chacun : 4 bonbons.")]
        [InlineData("Regarde les parts de chacun : 3 et 3.")]
        [InlineData("Voilà la bonne forme : un demi.")]
        [InlineData("Regarde le dessin de ta sœur, sur ta photo.")]
        public void Ce_qui_n_est_pas_un_renvoi_a_un_dessin_du_tableau(string message)
        {
            Assert.Null(Fait("[ARDOISE]\n1/2\n[/ARDOISE]", message));
        }

        [Fact]
        public void Le_renvoi_ecrit_dans_le_tableau_lui_meme_ne_compte_pas()
        {
            Assert.Null(Fait("Voici la consigne.\n[ARDOISE]\nRegarde cette pizza et colorie la moitié.\n[/ARDOISE]"));
        }

        [Fact]
        public void Sans_message_du_professeur_rien()
        {
            Assert.Null(Fait());
            Assert.Null(Fait(TourPizza, null));
        }

        [Fact]
        public void La_syntaxe_rappelee_et_renvoyee_porte_les_fractions()
        {
            Assert.Contains(LecteurFigure.SyntaxeFractions, LecteurFigure.SyntaxeComplete);
            Assert.Contains("rectangle partagé en 3 parts égales, 2 coloriées", LecteurFigure.Fait(["ligne"]));
        }
    
        // ------------------------------------------------------------------ portée générique (04/12/2026, toutes matières)

        [Fact]
        public void Hors_maths_le_fait_part_aussi_mais_sans_la_syntaxe_FIGURE()
        {
            var fait = LecteurFigure.FaitDessinAbsent(
                ["Regarde ce schéma du cœur :\n[ARDOISE]\nLe cœur a 4 cavités.\n[/ARDOISE]"], enMaths: false, imagesALEcran: false);
            Assert.NotNull(fait);
            Assert.Contains("LE TABLEAU NE MONTRE AUCUN DESSIN", fait);
            Assert.Contains("SCHEMA:la-cle", fait);
            Assert.DoesNotContain("[FIGURE]", fait);
        }

        [Fact]
        public void Hors_maths_un_schema_de_la_bibliotheque_au_tableau_rien_a_dire()
        {
            Assert.Null(LecteurFigure.FaitDessinAbsent(
                ["Regarde ce schéma :\n[ARDOISE]\nSCHEMA:svt-respiratoire\n[/ARDOISE]"], enMaths: false, imagesALEcran: false));
        }

        [Theory]
        [InlineData("Bravo ! Regarde l'image : « jo » comme dans joker.")]
        [InlineData("Regarde bien le dessin : c'est un chat.")]
        [InlineData("Observe cette illustration, que vois-tu ?")]
        public void En_francais_et_en_anglais_l_image_ou_le_dessin_peut_etre_une_vraie_image_d_ecran(string message)
        {
            Assert.Null(LecteurFigure.FaitDessinAbsent([message], enMaths: false, imagesALEcran: true));
            // Contre-épreuve : la même phrase hors français/anglais déclenche.
            Assert.NotNull(LecteurFigure.FaitDessinAbsent([message], enMaths: false, imagesALEcran: false));
        }

        // ------------------------------------------------------------------ CORRIGER d'Ismail (04/12/2026)

        /// <summary>
        /// Point 1 : en français et en anglais, de VRAIES images (pizza 🍕 de la banque des sons, gâteau des mots illustrés,
        /// pizza / cake / circle / square / triangle en anglais) sont posées par des messages techniques filtrés de
        /// l'historique. Le fait les contredisait. Dans ces deux matières : aucun fait.
        /// </summary>
        [Theory]
        [InlineData("Regarde ce gâteau : on entend [o] à la fin.")]
        [InlineData("Regarde cette pizza : en anglais, on dit pizza aussi !")]
        [InlineData("Regarde ce triangle : en anglais, triangle.")]
        [InlineData("Observe ce carré : en anglais, on dit square.")]
        [InlineData("Regarde cette pizza : elle a 4 parts.")]
        [InlineData("Regarde l'image, puis observe ce schéma.")]
        public void En_francais_et_en_anglais_jamais_de_fait_une_vraie_image_peut_etre_a_l_ecran(string message)
        {
            Assert.Null(LecteurFigure.FaitDessinAbsent(["[ARDOISE]\nle son [o]\n[/ARDOISE]", message], enMaths: false, imagesALEcran: true));
            // Contre-épreuve : la même phrase, hors français et anglais, déclenche.
            Assert.NotNull(LecteurFigure.FaitDessinAbsent(["[ARDOISE]\nle son [o]\n[/ARDOISE]", message], enMaths: false, imagesALEcran: false));
        }

        /// <summary>Point 3 : les formes de Nora qui n'étaient pas lues.</summary>
        [Theory]
        [InlineData("Regarde, Adam, cette pizza est coupée en 2.")]
        [InlineData("Regarde : la pizza est coupée en 2.")]
        [InlineData("Sur le dessin, on voit 4 parts.")]
        [InlineData("Tu vois bien sur le dessin que la pizza a 4 parts.")]
        [InlineData("Regarde sur le dessin : 3 parts sont coloriées.")]
        [InlineData("Regarde les parts coloriées.")]
        [InlineData("Compte les parts sur la pizza du tableau.")]
        [InlineData("Sur la pizza dessinée, combien de parts ?")]
        public void Les_formes_de_Nora_ajoutees(string message)
        {
            Assert.NotNull(Fait("[ARDOISE]\n1/2 = la moitié\n[/ARDOISE]", message));
        }

        /// <summary>Point 4 : les fausses alertes.</summary>
        [Theory]
        [InlineData("Regarde la bande numérique : 78, 79, 80.")]
        [InlineData("Regarde bien la bande numérique au tableau.")]
        [InlineData("Voici le schéma de la phrase : sujet, verbe, complément.")]
        [InlineData("Regarde la tablette de chocolat que tu as chez toi.")]
        [InlineData("Regarde sur le dessin de ton cahier.")]
        [InlineData("Imagine une pizza coupée en 4. Regarde : chaque part est un quart.")]
        // CORRIGER n°2 d'Ismail : « sur / dans » + gâteau, pizza, tarte n'est pas un renvoi à un dessin.
        [InlineData("Maman a mis 12 bougies sur le gâteau.")]
        [InlineData("Sur la pizza, il y a 8 olives.")]
        [InlineData("Dans la tarte, on a coupé 6 parts.")]
        [InlineData("Dans ce gâteau, il y a 3 œufs.")]
        [InlineData("Combien de parts sur ce gâteau d'anniversaire ?")]
        // « sur ton cahier » plus loin dans la phrase : c'est celui de l'élève.
        [InlineData("Colorie les parts coloriées en bleu sur ton cahier.")]
        public void Les_fausses_alertes_corrigees(string message)
        {
            Assert.Null(Fait("[ARDOISE]\n1/2 = la moitié\n[/ARDOISE]", message));
        }

        [Fact]
        public void Une_droite_graduee_au_tableau_est_un_dessin()
        {
            const string droite = "Place 700.\n[ARDOISE]\n0          500        1000\n|----------|----------|\n[/ARDOISE]";
            Assert.Null(Fait(droite, "Regarde bien le dessin : la flèche montre 700."));
            Assert.True(LecteurFigure.DessinAuTableau([droite.Replace("\n", "\r\n")]));
            // Contre-épreuve : les mêmes nombres sans la règle ne sont pas un dessin.
            Assert.NotNull(Fait("[ARDOISE]\n0 500 1000\n[/ARDOISE]", "Regarde bien le dessin : la flèche montre 700."));
        }

        /// <summary>Point 5 : le rappel de chaque tour de géométrie retrouve sa taille d'avant (fractions hors rappel).</summary>
        [Fact]
        public void Le_rappel_de_chaque_tour_ne_grossit_pas()
        {
            Assert.DoesNotContain("disque partagé", LecteurFigure.Rappel);
            Assert.EndsWith("polygone ABCDE", LecteurFigure.Syntaxe);
        }

        /// <summary>Point 6 : hors maths, la clé proposée vient de la liste des planches donnée au professeur.</summary>
        [Fact]
        public void Hors_maths_la_cle_vient_de_la_liste_des_planches()
        {
            var fait = LecteurFigure.FaitDessinAbsent(["Regarde ce schéma du cœur."], enMaths: false, imagesALEcran: false);
            Assert.Contains("« LES PLANCHES QUE TU PEUX AFFICHER »", fait);
            Assert.Contains("jamais une clé absente de cette liste", fait);
        }

        [Theory]
        [InlineData("FRANCAIS", true)]
        [InlineData("anglais", true)]
        [InlineData("MATHS", false)]
        [InlineData("SVT", false)]
        [InlineData(null, false)]
        public void Les_matieres_qui_montrent_des_images_a_l_ecran(string? matiere, bool attendu)
        {
            Assert.Equal(attendu, LecteurFigure.ImagesALEcran(matiere));
        }
    }
}
