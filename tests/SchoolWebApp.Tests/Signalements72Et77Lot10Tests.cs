using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// KO du retest du lot 10 (Adam, 30/11/2026, prod 1.0.0+dc0e248). 3e retour de chacun des deux bugs, tous deux venus
    /// du MODÈLE : le code garantit maintenant la sortie.
    ///
    /// #72 : « Un autre contraire : joyeux. » → « oui » → « Oui, « joyeux » et « triste » vont ensemble ! » + tableau
    /// « joyeux → triste ». Le fil brut du lot 10 n'est joint à aucun signalement : le message du prof est reconstitué en
    /// deux variantes (avec la case à trouver « joyeux → ? » au tableau, comme au lot 8, et sans tableau). Avec la case, le
    /// « ? » du tableau éteignait le fait ; sans elle, le fait partait et le modèle l'a ignoré (comme au lot 8). Les deux
    /// sont couverts : le « ? » d'une case ne compte plus, et la réponse qui valide est remplacée (OuiSansReponseGarde).
    ///
    /// #77 : « j'ai mis la flèche sur 700, entre 500 et 1000, bien plus proche de 1000 » (et « … plus proche de 1000. »
    /// au tour suivant, « 700 est plus proche de 1000 que de 500 » au lot 8) : la distance est calculée (ProcheDe).
    /// </summary>
    public class Signalements72Et77Lot10Tests
    {
        // ───────────── #72 ─────────────
        private const string P10_1 = "On reprend les contraires. Chaud ?";
        private const string P10_3_case = "Oui, « froid » est bien le contraire de « chaud » !\n\n[ARDOISE]\ngrand → petit\nchaud → froid\njoyeux → ?\n[/ARDOISE]\n\nUn autre contraire : joyeux.";
        private const string P10_3_sans = "Oui, « froid » est bien le contraire de « chaud » ! Un autre contraire : joyeux.";
        private const string Reponse10_4 = "Oui, « joyeux » et « triste » vont ensemble !\n\n[ARDOISE]\ngrand → petit\nchaud → froid\njoyeux → triste\n[/ARDOISE]\n\nUn autre contraire : grand.";
        private const string Attendu72 = "« Oui », ce n'est pas encore une réponse pour « joyeux ». Quel est le contraire de « joyeux » ?";

        [Theory]
        [InlineData(P10_3_case)]
        [InlineData(P10_3_sans)]
        public void Lot10_72_oui_apres_joyeux_le_fait_nomme_joyeux(string professeur)
        {
            var fait = CalculAuTableau.FaitSansReponse(new[] { P10_1, professeur }, "oui");
            Assert.NotNull(fait);
            Assert.Contains("ce n'est PAS une réponse pour « joyeux »", fait);
            Assert.Equal(("oui", "joyeux"), CalculAuTableau.MotDonneDuFait("oui\n\n" + fait));
        }

        [Fact]
        public void Lot10_72_la_reponse_du_retest_est_remplacee_par_le_code()
        {
            var garde = new OuiSansReponseGarde("oui", "joyeux", contraires: true);
            var sortie = garde.Passer(Reponse10_4) + garde.Terminer();
            Assert.Equal(Attendu72, sortie);
            Assert.NotNull(garde.Remplacement);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(7)]
        public void Lot10_72_meme_resultat_quelle_que_soit_la_decoupe(int taille)
        {
            var garde = new OuiSansReponseGarde("oui", "joyeux", contraires: true);
            var sortie = string.Concat(Enumerable.Range(0, (Reponse10_4.Length + taille - 1) / taille)
                .Select(i => garde.Passer(Reponse10_4.Substring(i * taille, Math.Min(taille, Reponse10_4.Length - i * taille)))));
            Assert.Equal(Attendu72, sortie + garde.Terminer());
        }

        [Theory]
        [InlineData("Le contraire de « joyeux », c'est « triste ». À toi : grand.")]
        [InlineData("Super ! Joyeux et triste.")]
        [InlineData("Bravo, tu l'as trouvé !")]
        [InlineData("Regarde le tableau.\n\n[ARDOISE]\njoyeux → triste\n[/ARDOISE]")]
        [InlineData("« Triste » est le contraire de « joyeux » !")]
        public void Lot10_72_toute_validation_ou_reponse_donnee_est_remplacee(string reponse)
        {
            var garde = new OuiSansReponseGarde("oui", "joyeux", contraires: true);
            Assert.Equal(Attendu72, garde.Passer(reponse) + garde.Terminer());
        }

        [Theory]
        [InlineData("Pour « joyeux », je ne t'ai encore rien demandé de clair : quel est son contraire ?")]
        [InlineData("[ARDOISE]\ngrand → petit\njoyeux → ?\n[/ARDOISE]\n\nQuel est le contraire de « joyeux » ?")]
        [InlineData("Hmm, je t'écoute : quel mot veut dire l'inverse de « joyeux » ?")]
        public void Lot10_72_une_vraie_relance_passe_telle_quelle(string reponse)
        {
            var garde = new OuiSansReponseGarde("oui", "joyeux", contraires: true);
            Assert.Equal(reponse, garde.Passer(reponse) + garde.Terminer());
            Assert.Null(garde.Remplacement);
            Assert.False(garde.QuestionAjoutee);
        }

        [Fact]
        public void Lot10_72_une_reponse_sans_question_recoit_la_question_du_code()
        {
            var garde = new OuiSansReponseGarde("oui", "joyeux", contraires: true);
            Assert.Equal("Je t'écoute.\n\nQuel est le contraire de « joyeux » ?", garde.Passer("Je t'écoute.") + garde.Terminer());
            Assert.True(garde.QuestionAjoutee);
        }

        [Fact]
        public void Lot10_72_hors_contraires_la_question_reste_neutre()
        {
            Assert.Equal("« D'accord », ce n'est pas encore une réponse pour « maison ». Quelle est ta réponse pour « maison » ?",
                OuiSansReponseGarde.MessageDuCode("d'accord", "Maison", contraires: false));
            Assert.True(OuiSansReponseGarde.JeuDesContraires(new[] { P10_1, null }));
            Assert.False(OuiSansReponseGarde.JeuDesContraires(new[] { "On lit l'histoire. Maison." }));
        }

        [Theory]
        // Une vraie question à laquelle « oui » répond : pas de fait nommé, pas de garde.
        [InlineData("Est-ce que « triste » est le contraire de « joyeux » ?")]
        // Une question au tableau qui n'est pas une case à trouver.
        [InlineData("[ARDOISE]\nQuel est le contraire de joyeux ?\n[/ARDOISE]\n\nJoyeux.")]
        // Un « = ? » DIT (hors tableau) reste une question.
        [InlineData("On calcule. Et 7 + 3 = ?")]
        // Corpus : « Écoute bien. » annonce, ce n'est pas un mot donné.
        [InlineData("¡Claro que sí, Test! Super, on va commencer doucement. En espagnol, pour se présenter, on utilise d'abord le verbe \"s'appeler\". Écoute bien.")]
        public void Lot10_72_contre_cas_pas_de_fait_nomme(string professeur)
        {
            var fait = CalculAuTableau.FaitSansReponse(new[] { professeur }, "oui");
            Assert.Null(CalculAuTableau.MotDonneDuFait(fait));
        }

        [Fact]
        public void Lot10_72_une_vraie_reponse_ne_declenche_rien()
        {
            Assert.Null(CalculAuTableau.FaitSansReponse(new[] { P10_1, P10_3_case }, "triste"));
            Assert.Null(CalculAuTableau.MotDonneDuFait("triste"));
        }

        // ───────────── #77 ─────────────
        private const string Eleve77_3 = "Avant 1000, et après 500. Mets la flèche du 700 sur le dessin.";

        [Theory]
        // Tour 2 du retest (incise après une virgule) : retirée, la réponse n'est pas donnée.
        [InlineData("Voilà, j'ai mis la flèche sur 700, entre 500 et 1000, bien plus proche de 1000.", "Voilà, j'ai mis la flèche sur 700, entre 500 et 1000.")]
        // Lot 8 : « que de » → bornes échangées.
        [InlineData("Tu vois, 700 est plus proche de 1000 que de 500.", "Tu vois, 700 est plus proche de 500 que de 1000.")]
        [InlineData("Le 700 est plus près du 1000 que du 500.", "Le 700 est plus près du 500 que du 1000.")]
        public void Lot10_77_affirmation_fausse_corrigee(string phrase, string attendu)
        {
            Assert.Equal(attendu, ProcheDe.Corriger(phrase, "Dessine une droite de 0 à 1000 avec 500 au milieu, et montre où est 700."));
        }

        [Fact]
        public void Lot10_77_tour_3_la_question_reste_l_affirmation_part()
        {
            var filtre = new ProcheDe.Filtre(Eleve77_3);
            var reponse = "La flèche est sur 700, plus proche de 1000. Maintenant, dis-moi : est-ce que 700 est plus proche de 500 ou plus proche de 1000 ?";
            Assert.Equal("La flèche est sur 700. Maintenant, dis-moi : est-ce que 700 est plus proche de 500 ou plus proche de 1000 ?",
                filtre.Passer(reponse) + filtre.Terminer());
            Assert.Equal(1, filtre.Corrigees);
        }

        [Fact]
        public void Lot10_77_sortie_reelle_du_banc_sonnet_5_prompt_complet_corrigee()
        {
            // banc77.md, tirage 2 (claude-sonnet-5, prompt complet, message exact d'Adam) : la borne est « après le 500 » de la
            // MÊME phrase, pas « entre 0 et 1000 » de la phrase d'avant.
            const string brut = "[ARDOISE]\n0         500        1000\n|----------|----------|\n               ↑\n              700\n[/ARDOISE]\n\nVoilà ta droite ! Le 500 est pile au milieu, entre 0 et 1000. Et le 700, tu vois, il est un peu après le 500, plus proche du 1000.\n\nTu veux qu'on essaie avec un autre nombre, pour voir si tu sais le placer tout seul ?";
            var f = new ProcheDe.Filtre("Je connais déjà jusqu'à 10. Dessine une droite de 0 à 1000 avec 500 au milieu, et montre où est 700.");
            var sortie = f.Passer(brut) + f.Terminer();
            Assert.Equal(brut.Replace(" il est un peu après le 500, plus proche du 1000.", " il est un peu après le 500."), sortie);
            Assert.Equal(1, f.Corrigees);
        }

        [Fact]
        public void Lot10_77_sans_incise_le_nombre_est_remplace()
        {
            Assert.Equal("Elle est plus proche de 500.", ProcheDe.Corriger("Elle est plus proche de 1000.", Eleve77_3));
        }

        [Theory]
        [InlineData("La flèche du 900, entre 500 et 1000, est plus proche de 1000.")]       // vraie
        [InlineData("Est-ce que 700 est plus proche de 1000 ?")]                             // question
        [InlineData("700 est-il plus proche de 500 ou de 1000 ?")]                           // question-choix
        [InlineData("Dis-moi si 700 est plus proche de 500, ou plus proche de 1000.")]        // choix
        [InlineData("750, entre 500 et 1000, est plus proche de 1000 que de 500.")]           // égale distance
        [InlineData("Le 700 est plus proche de 1000.")]                                      // autre borne inconnue
        [InlineData("Entre 500 et 1000, 700 et 900 : le 900 est plus proche de 1000.")]       // deux nombres placés : 900 la rend vraie
        public void Lot10_77_contre_cas_rien_ne_bouge(string phrase)
        {
            Assert.Equal(phrase, ProcheDe.Corriger(phrase));
        }

        [Fact]
        public void Lot10_77_le_filtre_rend_le_meme_texte_quelle_que_soit_la_decoupe()
        {
            const string reponse = "Bien vu ! Voilà, j'ai mis la flèche sur 700, entre 500 et 1000, bien plus proche de 1000.\n\n[ARDOISE]\n0     500     1000\n|------|------|\n          ↑\n         700\n[/ARDOISE]\n\nTu vois, 700 est plus proche de 1000 que de 500. Est-ce que tu es d'accord ?";
            var entier = new ProcheDe.Filtre(Eleve77_3);
            var reference = entier.Passer(reponse) + entier.Terminer();
            Assert.Contains("entre 500 et 1000.\n", reference);
            Assert.Contains("700 est plus proche de 500 que de 1000.", reference);
            for (var taille = 1; taille <= 9; taille++)
            {
                var f = new ProcheDe.Filtre(Eleve77_3);
                var sortie = string.Concat(Enumerable.Range(0, (reponse.Length + taille - 1) / taille)
                    .Select(i => f.Passer(reponse.Substring(i * taille, Math.Min(taille, reponse.Length - i * taille)))));
                Assert.Equal(reference, sortie + f.Terminer());
            }
        }

        [Fact]
        public void Lot10_77_etape_4_l_eleve_a_raison_le_fait_le_dit()
        {
            var fait = ProcheDe.Fait("Mais 700 est plus près de 500 que de 1000, non ?");
            Assert.NotNull(fait);
            Assert.Contains("700 est à 200 de 500 et à 300 de 1000 : 700 est plus proche de 500. L'élève a RAISON.", fait);
        }

        // ───────────── v2 (CORRIGER d'Ismail) ─────────────
        // Contexte du tour où le prof doit reconnaître son erreur : message réel d'Adam + fait + tableau 700 entre 500 et 1000.
        private const string Contexte77v2 = "Mais 700 est plus près de 500 que de 1000, non ?\n"
            + "[ARDOISE]\n0         500        1000\n|----------|----------|\n               ↑\n              700\n[/ARDOISE]\n"
            + "Voilà, j'ai mis la flèche sur 700, entre 500 et 1000.";

        [Theory]
        // Les 5 phrases EXACTES du contrôle d'Ismail : justes, donc inchangées (négation, discours rapporté, excuse).
        [InlineData("Tu as raison, Adam ! 700 n'est pas plus proche de 1000 : il est plus proche de 500.")]
        [InlineData("il n'est pas plus proche de 1000, il est plus proche de 500")]
        [InlineData("Je me suis trompée, ce n'est pas plus près de 1000 que de 500.")]
        [InlineData("J'avais dit qu'il était plus proche de 1000, c'était faux.")]
        [InlineData("Non, 700 n'est pas plus près de 1000.")]
        // Voisines : « ne … jamais », « tu dis », sans accents / apostrophe droite.
        [InlineData("Le 700 ne sera jamais plus proche de 1000 que de 500.")]
        [InlineData("Tu dis qu'il est plus proche de 1000, regardons les écarts.")]
        [InlineData("Je me suis trompee : ce n'est pas plus pres de 1000.")]
        public void V2_77_phrase_niee_ou_rapportee_inchangee(string reponse)
        {
            var f = new ProcheDe.Filtre(Contexte77v2);
            Assert.Equal(reponse, f.Passer(reponse) + f.Terminer());
            Assert.Equal(0, f.Corrigees);
        }

        [Theory]
        // Contre-épreuve : la même affirmation SANS négation ni discours rapporté reste corrigée, même avec une négation
        // dans une AUTRE proposition (avant la virgule) ou un « Non, » d'ouverture (le prof contredit l'élève à tort).
        [InlineData("700 est plus proche de 1000 : il est plus proche de 500.", "700 est plus proche de 500 : il est plus proche de 500.")]
        [InlineData("Ce n'est pas grave, 700 est plus proche de 1000 que de 500.", "Ce n'est pas grave, 700 est plus proche de 500 que de 1000.")]
        [InlineData("Non, 700 est plus près de 1000.", "Non, 700 est plus près de 500.")]
        [InlineData("Ne t'inquiète pas, il est plus proche de 1000.", "Ne t'inquiète pas.")]   // incise « , il est plus proche » retirée (v1)
        public void V2_77_contre_epreuve_affirmation_fausse_toujours_corrigee(string reponse, string attendu)
        {
            var f = new ProcheDe.Filtre(Contexte77v2);
            Assert.Equal(attendu, f.Passer(reponse) + f.Terminer());
            Assert.Equal(1, f.Corrigees);
        }

        [Fact]
        public void V2_72_les_blocs_de_cloture_sont_conserves_jamais_l_ardoise()
        {
            var garde = new OuiSansReponseGarde("oui", "joyeux", contraires: true);
            const string brut = "Oui, bravo ! Le temps est écoulé, bravo pour ta séance !\n\n[ARDOISE]\njoyeux → triste\n[/ARDOISE]\n\n"
                + "[RAPPORT]\nAdrien a revu les contraires.\n[/RAPPORT]\n[FICHE]\nchaud → froid\n[/FICHE]\n[FIN_SEANCE]";
            garde.Passer(brut);
            var sortie = garde.Terminer();
            Assert.Equal(Attendu72 + "\n\n[RAPPORT]\nAdrien a revu les contraires.\n[/RAPPORT]\n\n[FICHE]\nchaud → froid\n[/FICHE]\n\n[FIN_SEANCE]", sortie);
            Assert.Equal(Attendu72, garde.Remplacement);
            Assert.DoesNotContain("triste", sortie);
        }

        [Fact]
        public void Lot10_77_l_eleve_se_trompe_le_fait_le_dit()
        {
            Assert.Contains("L'élève a TORT", ProcheDe.Fait("700 est plus proche de 1000 que de 500 ?"));
            Assert.Null(ProcheDe.Fait("1200 est plus proche de 1000 que de 500"));   // pas entre les deux
            Assert.Null(ProcheDe.Fait("Mets la flèche du 700 sur le dessin."));
        }
    }
}
