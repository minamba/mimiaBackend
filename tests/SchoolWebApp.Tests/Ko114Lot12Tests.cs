using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #114 KO au retest du lot 12 (Adam, 30/11, 5e, élève de test) : Lucía pose la consigne en FRANÇAIS et l'ordre APRÈS le
    /// mot (« Écoute bien… : [ES]perro[/ES] ↵↵ À toi ! ») → 0 essai jugé au son sur 6, puis Lucía jugeait le son sur le
    /// texte (« Ton "rr" roulé était bien là »). Messages EXACTS du fil brut (pièce jointe 406, fil-brut.txt).
    /// </summary>
    public class Ko114Lot12Tests
    {
        // Les 6 consignes du retest + la 7e du même fil (« dernier essai »), texte complet du message du professeur.
        [Theory]
        [InlineData("Francés : c'est juste, avec l'accent qu'il faut !\n\nOn passe à la prononciation. Je te fais écouter un mot, tu répètes après moi.\n\n[ARDOISE]\nperro\n[/ARDOISE]\n\nÉcoute bien, le r est roulé fort ici : [ES]perro[/ES]\n\nÀ toi !", "perro")]
        [InlineData("¡Vale, Adam!\n\n[ARDOISE]\ncarro\n[/ARDOISE]\n\nÉcoute bien, même \"rr\" roulé fort : [ES]carro[/ES]\n\nÀ toi !", "carro")]
        [InlineData("D'accord, Adam, on réécoute ensemble.\n\n[ARDOISE]\ncarro\n[/ARDOISE]\n\nÉcoute bien le r roulé, bien fort au début : [ES]carro[/ES]\n\nÀ toi, essaie maintenant !", "carro")]
        [InlineData("\"Perro\" - ce n'est pas le mot que je t'ai demandé de répéter. On travaille sur \"carro\" !\n\n[ARDOISE]\ncarro\n[/ARDOISE]\n\nÉcoute encore une fois, bien attentivement cette fois : [ES]carro[/ES]\n\nÀ toi, répète \"carro\" !", "carro")]
        [InlineData("[TABLEAU_EFFACE]\n\nOn repart sur \"carro\" ?\n\n[ARDOISE]\ncarro\n[/ARDOISE]\n\nJe te le fais réécouter : [ES]carro[/ES]\n\nÀ toi !", "carro")]
        [InlineData("D'accord, Adam, on change de mot.\n\n[ARDOISE]\nperro\n[/ARDOISE]\n\nÉcoute bien, le r est roulé fort : [ES]perro[/ES]\n\nÀ toi, répète !", "perro")]
        [InlineData("« Gatto » n'est toujours pas « carro », Adam — c'était ta troisième erreur sur ce mot.\n\nRegarde bien la première lettre : on travaille sur un mot qui commence par le son \"k\", pas \"g\". Et il faut le rr roulé au milieu.\n\n[ARDOISE]\ncarro\n[/ARDOISE]\n\nJe te le fais réécouter une dernière fois : [ES]carro[/ES]\n\nÀ toi, c'est ton dernier essai sur ce mot !", "carro")]
        public void Fil_exact_retest_lot12_5e(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Mêmes formes, ordre après le mot, sur une ligne ou en espagnol (« ¡Te toca! », « ¡Ahora tú! »).
        [Theory]
        [InlineData("Écoute : [ES]el perro[/ES]. À toi !", "el perro")]
        [InlineData("Écoute bien : [ES]carro[/ES] À ton tour !", "carro")]
        [InlineData("Escucha bien: [ES]perro[/ES] ¡Te toca!", "perro")]
        [InlineData("Escucha: [ES]carro[/ES]\n\n¡Ahora tú!", "carro")]
        [InlineData("Voici le mot : [ES]perro[/ES]\n\nÀ toi, répète-le !", "perro")]
        [InlineData("Voici le mot : [ES]perro[/ES]. À toi, prononce-le bien !", "perro")]
        // Réponses EXACTES de Lucía au banc vrai modèle (claude-sonnet-5, 30/11) : les consignes suivantes restent jugées.
        [InlineData("Pas tout à fait, Adam, on réessaie tranquillement.\n\n[ARDOISE]\ncarro\n[/ARDOISE]\n\nÉcoute encore une fois, le rr vibre bien : [ES]carro[/ES]\n\nAllez, à toi, essaie encore une fois !", "carro")]
        [InlineData("Parfait, ce r roulé est tout à fait réussi !\n\nOn continue avec un autre mot, un peu plus long cette fois.\n\n[ARDOISE]\ncarro\n[/ARDOISE]\n\nÉcoute : [ES]carro[/ES]\n\nÀ toi de le répéter !", "carro")]
        [InlineData("Bien joué !\n\n[ARDOISE]\ncarro\n[/ARDOISE]\n\nÉcoute : [ES]carro[/ES]\n\nÀ toi de répéter !", "carro")]
        public void A_toi_apres_le_mot(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Non-régression : « À toi » qui n'est PAS une demande de redire le mot.
        [Theory]
        [InlineData("Voici un exemple : [ES]Yo como una manzana[/ES]. À toi !")]                          // pas d'écoute, pas d'ordre : faire SA phrase
        [InlineData("Écoute bien la question : [ES]¿Cómo te llamas?[/ES]\n\nÀ toi !")]                     // une question
        [InlineData("Écoute la phrase : [ES]Yo ___ de Madrid[/ES] À toi !")]                              // un trou
        [InlineData("Écoute bien : [ES]perro[/ES]\n\nÀ toi, traduis-le en français !")]                   // une traduction
        [InlineData("Écoute bien : [ES]perro[/ES]\n\nÀ toi, écris-le au tableau !")]                      // écrire
        [InlineData("Écoute bien : [ES]perro[/ES]\n\nÀ toi, fais une phrase avec ce mot !")]              // une phrase à inventer
        [InlineData("Écoute bien : [ES]perro[/ES] À toi de l'écrire !")]                                 // « à toi de » + autre verbe
        [InlineData("Écoute : [ES]perro[/ES] veut dire « chien ». À toi !")]                             // le sens, balise loin
        [InlineData("Écoute bien : [ES]perro[/ES]\n\nÀ toi : ça veut dire quoi ?")]                       // une question de sens
        [InlineData("[ES]El coche[/ES], c'est la voiture. À toi !")]                                      // cas d'Omar (v2), toujours null
        [InlineData("Écoute : [ES]ser[/ES] ou [ES]estar[/ES] ? À toi !")]                                // un choix
        [InlineData("Écoute bien : [ES]perro[/ES]\n\nÀ toi ! Et dis-moi ce que tu as mangé hier.")]       // autre consigne après
        public void A_toi_qui_n_est_pas_une_repetition(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // 🟠 d'Ismail (v2) : consignes ordinaires d'un cours de langue avec « À toi » après le mot — production,
        // transformation, compréhension. Toutes prises pour une prononciation sur 9df3ec6.
        [Theory]
        [InlineData("Écoute : [ES]Me llamo Lucía[/ES]. À toi, présente-toi !")]
        [InlineData("Très bonne prononciation ! Maintenant, pour décrire ta famille, je commence : [ES]Tengo un hermano[/ES]. À toi !")]
        [InlineData("Écoute la phrase et dis-moi ce que tu as compris : [ES]Ana va al cine[/ES]. À toi !")]
        [InlineData("Écoute bien : [ES]perro[/ES]. À toi, mets-le au pluriel !")]
        [InlineData("Écoute bien : [ES]el gato[/ES]. À toi, épelle-le !")]
        [InlineData("Tu as bien écouté l'histoire. Le mot important était [ES]la playa[/ES]. À toi, raconte-moi la suite !")]
        [InlineData("Bonne prononciation ! Nouveau mot à apprendre : [ES]la casa[/ES]. À toi, utilise-le !")]
        public void A_toi_consigne_ordinaire_d_Ismail(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // 🟠 d'Ismail (v3) : modèle de phrase + « À toi » seul, ou « essaie » de production — null (sur 1be8681 : cible).
        [Theory]
        [InlineData("Écoute ma réponse : [ES]Tengo doce años[/ES]. À toi !")]
        [InlineData("Écoute comment je décris mon frère : [ES]Mi hermano es alto[/ES]. À toi !")]
        [InlineData("Écoute ma phrase : [ES]Me gusta el fútbol[/ES]. À toi, essaie avec ton sport préféré !")]
        [InlineData("Écoute bien : [ES]perro[/ES]. À toi, essaie de le mettre au pluriel !")]
        public void A_toi_modele_ou_production_v3(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // v3 (Ismail) : ses 5 nouveaux positifs restent jugés au son.
        [Theory]
        [InlineData("Je te le refais écouter : [ES]jirafa[/ES]\n\nÀ toi !", "jirafa")]
        [InlineData("Écoute bien la jota : [ES]jirafa[/ES]\n\nÀ ton tour !", "jirafa")]
        [InlineData("Écoute encore : [ES]carro[/ES]\n\nÀ toi, redis-le !", "carro")]
        [InlineData("Encore une fois, écoute : [ES]perro[/ES]\n\nAllez, à toi !", "perro")]
        [InlineData("Bravo pour le mot d'avant !\nÉcoute bien celui-ci : [ES]el perro[/ES] ¡Te toca!", "el perro")]
        public void A_toi_positifs_v3(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Seconde (élève 34) : « Repite: X. » reste jugé (4/4 au retest).
        [Theory]
        [InlineData("[ES]Repite: gato.[/ES]", "gato")]
        [InlineData("[ES]Muy bien. Repite: jirafa.[/ES]", "jirafa")]
        [InlineData("[ES]Vale. Repite: perro.[/ES]", "perro")]
        public void Seconde_repite_toujours_juge(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Fil exact : la cible se lit aussi par CibleDuFil (chemin du relais), message d'avant compris.
        [Fact]
        public void Fil_exact_par_CibleDuFil()
        {
            var avant = "Je te le fais réécouter : [ES]carro[/ES]\n\nÀ toi !";
            var dernier = "D'accord, Adam, on change de mot.\n\n[ARDOISE]\nperro\n[/ARDOISE]\n\nÉcoute bien, le r est roulé fort : [ES]perro[/ES]\n\nÀ toi, répète !";
            Assert.Equal("perro", PrononciationEnLangue.CibleDuFil([avant, dernier], "es"));
        }

        // 🟠 du retest : sans verdict de l'outil, le professeur ne juge JAMAIS la prononciation (« ton rr roulé était bien là »).
        [Fact]
        public void Dit_au_micro_sans_verdict_le_prof_ne_juge_pas_la_prononciation()
        {
            var fait = ReponseDiteAuMicro.Fait(true, "ESPAGNOL");
            Assert.NotNull(fait);
            Assert.Contains("n'entends pas sa voix", fait);
            Assert.Contains("r roulé", fait);
            Assert.Null(ReponseDiteAuMicro.Fait(false, "ESPAGNOL"));
        }
    }
}
