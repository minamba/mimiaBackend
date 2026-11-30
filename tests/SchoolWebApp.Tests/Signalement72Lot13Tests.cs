using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// KO retest #72 lot 13 (Adam, 30/11/2026, API 1.0.0+5a44847, CE1, Adrien, contraires). Messages du signalement :
    ///   1) prof « On reprend les contraires. Chaud, c'est le contraire de quoi ? » (tableau « chaud → ? ») ;
    ///   2) « oui » → « Oui, « froid » est bien le contraire de « chaud » ! » (réponse donnée, « oui » validé) ;
    ///   4) prof « Rapide, c'est le contraire de quoi ? » ; 5) « oui » → « Rapide, le contraire de rapide, c'est quoi ? » (OK) ;
    ///   6) « ouais » → « Bien ! Ouais, le contraire de rapide, c'est « lent ». » + [ARDOISE] rapide → lent.
    /// Le fil brut du lot 13 n'est pas joint au signalement (pièces admin vérifiées) : les messages sont ceux cités par Adam.
    /// Cause : le garde ne s'allumait que sur le FAIT, qui ne part pas quand le prof pose une vraie question. Désormais
    /// l'ÉTAT décide (acquiescement seul + mot attendu par une question ouverte) et le code répond toujours.
    /// </summary>
    public class Signalement72Lot13Tests
    {
        private const string P1 = "On reprend les contraires. Chaud, c'est le contraire de quoi ?\n\n[ARDOISE]\nchaud → ?\n[/ARDOISE]";
        private const string R2 = "Oui, « froid » est bien le contraire de « chaud » ! On reprend la dictée.";
        private const string P4 = "Rapide, c'est le contraire de quoi ?";
        private const string P5 = "Rapide, le contraire de rapide, c'est quoi ?";
        private const string R6 = "Bien ! Ouais, le contraire de rapide, c'est « lent ».\n\n[ARDOISE]\nrapide → lent\n[/ARDOISE]";

        private static OuiSansReponseGarde? Garde(string eleve, params string?[] profs) => OuiSansReponseGarde.Depuis(eleve, profs);

        private static string Sortie(OuiSansReponseGarde garde, string reponse) => garde.Passer(reponse) + garde.Terminer();

        // ───── Cas figés du retest ─────

        [Fact]
        public void Lot13_72_t02_oui_a_chaud_le_code_redemande_sans_donner_froid()
        {
            var garde = Garde("oui", "Les mots contraires ? Avec plaisir !", P1);
            Assert.NotNull(garde);
            var sortie = Sortie(garde!, R2);
            Assert.Equal("« Oui », ce n'est pas encore une réponse pour « chaud ». Quel est le contraire de « chaud » ?", sortie);
            Assert.DoesNotContain("froid", sortie);
            Assert.True(garde!.ModeleValidait);
        }

        [Theory]
        [InlineData(P4)]
        [InlineData(P5)]
        public void Lot13_72_t06_ouais_a_rapide_le_code_redemande_sans_donner_lent(string prof)
        {
            var garde = Garde("ouais", P1, prof);
            Assert.NotNull(garde);
            var sortie = Sortie(garde!, R6);
            Assert.Equal("« Ouais », ce n'est pas encore une réponse pour « rapide ». Quel est le contraire de « rapide » ?", sortie);
            Assert.DoesNotContain("lent", sortie);
        }

        [Theory]
        [InlineData("oui")]
        [InlineData("Oui !")]
        [InlineData("ouais")]
        [InlineData("ok")]
        [InlineData("OK")]
        [InlineData("d'accord")]
        [InlineData("D’accord.")]
        [InlineData("ouii")]
        [InlineData("oui 👍")]
        [InlineData("oui maîtresse")]
        [InlineData("oui\n\n[« oui » RÉPOND SEULEMENT À TA QUESTION « Prête ? » : ce n'est la réponse à rien…]")]
        public void Lot13_72_variantes_d_acquiescement_jamais_une_reponse(string eleve)
        {
            var garde = Garde(eleve, P4);
            Assert.NotNull(garde);
            var sortie = Sortie(garde!, "Bravo, c'est bien ça : lent !");
            Assert.EndsWith("ce n'est pas encore une réponse pour « rapide ». Quel est le contraire de « rapide » ?", sortie);
            Assert.DoesNotContain("lent", sortie);
        }

        [Theory]
        [InlineData("Ouais, le contraire de rapide, c'est lent. Et le contraire de grand ?")]   // mot sans guillemets ni tableau
        [InlineData("Lent ! Tu vois ?")]
        [InlineData("Rapide, le contraire de rapide, c'est quoi ?")]                            // relance juste : remplacée aussi
        [InlineData("")]
        public void Lot13_72_toute_sortie_du_modele_est_remplacee(string reponse)
        {
            var garde = Garde("ouais", P4)!;
            Assert.Equal("« Ouais », ce n'est pas encore une réponse pour « rapide ». Quel est le contraire de « rapide » ?",
                Sortie(garde, reponse));
        }

        [Theory]
        [InlineData("Chaud, c'est le contraire de quoi ?", "chaud")]
        [InlineData("Et rapide, c'est le contraire de quoi ?", "rapide")]
        [InlineData("Rapide, le contraire de rapide, c'est quoi ?", "rapide")]
        [InlineData("Le contraire de « grand », ce serait quoi ?", "grand")]
        [InlineData("Quel est le contraire de « léger » ?", "léger")]
        [InlineData("Et quel est le contraire d'heureux ?", "heureux")]
        [InlineData("Super ! Et le contraire de grand ?", "grand")]
        [InlineData("Ah, tu n'as plus envie de répondre à celle-ci, pas de souci ! Regarde comment il fait dehors en été, et comment il fait en hiver : qu'est-ce qui est le contraire de « chaud » ?", "chaud")]   // corpus réel
        [InlineData("C'est quoi le contraire de grand ?", "grand")]
        [InlineData("Bien. **Haut**, c'est le contraire de quoi ?", "haut")]
        [InlineData("Et celui-là, c'est le contraire de quoi ?\n\n[ARDOISE]\ngrand → petit\nchaud → ?\n[/ARDOISE]", "chaud")]
        [InlineData("Quel est son contraire ?\n\n[ARDOISE]\njoyeux → ?\n[/ARDOISE]", "joyeux")]
        public void Lot13_72_le_mot_de_la_question_ouverte(string prof, string mot)
        {
            Assert.Equal(mot, OuiSansReponseGarde.MotDeLaQuestionOuverte(prof));
        }

        // ───── Contre-cas : « oui » répond vraiment, ou l'élève a écrit autre chose ─────

        [Theory]
        [InlineData("Lent, c'est bien le contraire de rapide ?")]                         // question fermée
        [InlineData("Est-ce que « froid » est le contraire de « chaud » ?")]
        [InlineData("Est-ce que le contraire de chaud, c'est quoi ?")]
        [InlineData("Chaud, c'est le contraire de quoi ? Tu es prête ?")]                // la dernière question est une attente
        [InlineData("Tu veux faire les contraires ?")]
        [InlineData("On continue avec les contraires ?")]
        [InlineData("Combien font 3 fois 4 ?")]
        [InlineData("Oui, c'est le contraire de quoi ?")]                                // le mot attendu est « oui »
        [InlineData("Et le contraire de non ?")]                                         // « oui » est la bonne réponse
        [InlineData("C'est le contraire de quoi ?\n\n[ARDOISE]\ngrand → ?\nchaud → ?\n[/ARDOISE]")]   // deux cases : aucun mot sûr
        [InlineData("C'est le contraire de quoi ?")]                                     // aucun mot, aucun tableau
        [InlineData("Bravo ! Le contraire de chaud, c'est froid.")]                      // pas de question
        public void Lot13_72_contre_cas_le_garde_reste_eteint(string prof)
        {
            Assert.Null(Garde("oui", prof));
        }

        [Theory]
        [InlineData("froid")]
        [InlineData("lent je crois")]
        [InlineData("oui c'est lent")]
        [InlineData("chaud")]                       // l'élève affirme le faux : ce n'est pas un « oui », le garde n'y touche pas
        [InlineData("je sais pas")]
        [InlineData("")]
        public void Lot13_72_contre_cas_l_eleve_a_ecrit_autre_chose(string eleve)
        {
            Assert.Null(Garde(eleve, P4));
        }

        [Fact]
        public void Lot13_72_le_chemin_du_fait_reste_inchange()
        {
            // Mot donné sans question (lot 8/10) : le fait part, le garde s'allume par le fait comme avant.
            const string prof = "Oui, « froid » est bien le contraire de « chaud » ! Un autre contraire : joyeux.";
            var fait = CalculAuTableau.FaitSansReponse(new[] { prof }, "oui");
            var garde = Garde("oui\n\n" + fait, prof);
            Assert.NotNull(garde);
            Assert.Equal("« Oui », ce n'est pas encore une réponse pour « joyeux ». Quel est le contraire de « joyeux » ?",
                Sortie(garde!, "Oui, « triste » !"));
            // Hors jeu des contraires, le fait seul (pas de garde), comme avant.
            const string lecture = "On lit l'histoire. Maison.";
            Assert.Null(Garde("oui\n\n" + CalculAuTableau.FaitSansReponse(new[] { lecture }, "oui"), lecture));
        }

        [Fact]
        public void Lot13_72_la_cloture_de_seance_est_gardee()
        {
            var garde = Garde("ouais", P4)!;
            var sortie = Sortie(garde, R6 + "\n\n[RAPPORT]\nAdrien a revu les contraires.\n[/RAPPORT]\n[FIN_SEANCE]");
            Assert.EndsWith("[RAPPORT]\nAdrien a revu les contraires.\n[/RAPPORT]\n\n[FIN_SEANCE]", sortie);
            Assert.DoesNotContain("lent", sortie);
        }
    }
}
