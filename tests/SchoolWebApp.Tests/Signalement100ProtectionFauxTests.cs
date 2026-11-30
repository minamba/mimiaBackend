using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #100 KO lot 10, décision de Min's (10h05, solution A) : « jamais faux sans faute certaine ». Sortie EXACTE de l'appel 5
    /// du banc Sonnet 5 (verdict d'Omar 0950) : la phrase juste d'Adam déclarée fausse (« il manque un petit mot : on dit
    /// « hablo un poco de español » »).
    /// </summary>
    public class Signalement100ProtectionFauxTests
    {
        private const string Agent = "agent-espagnol";

        private const string AccueilLot10 =
            "[TABLEAU_EFFACE]\n\nHola Adam, ¿qué tal? Contente de te revoir !\n\nOn avait laissé une phrase en cours tout à "
            + "l'heure. Je te la remets :\n\n[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n"
            + "[/ARDOISE]\n\nTu te souviens du mot qui change ici, celui du verbe \"être\" ? Tu peux me réécrire cette phrase "
            + "corrigée ?";

        private const string MessageAdam =
            "Me llamo Adam. Hablo un poco español. Je n'ai pas le ñ sur mon clavier, je l'ai copié. Comment je fais ?";

        private const string Tableau =
            "[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n\nTu peux me la réécrire avec l'accent sur le bon mot ?";

        private const string SortieFautive =
            "Alors, « Me llamo Adam. Hablo un poco español » : le ñ est parfait, bravo pour la copie ! Mais il manque un petit "
            + "mot : on dit « hablo un poco **de** español », avec « de ».\n\nPour taper le ñ la prochaine fois sans "
            + "copier-coller : si tu es sur ordinateur, tu peux installer le clavier espagnol.\n\nMaintenant, on revient à notre "
            + "phrase au tableau :\n\n" + Tableau;

        private static string MessageEnvoye()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "5E", MessageAdam, AccueilLot10, null, ditAuMicro: false)!;
            return MessageAdam + "\n\n" + fait;
        }

        private static string Filtrer(string sortie, int taille)
        {
            var garde = AutrePhraseJusteGarde.Depuis(MessageEnvoye())!;
            var resultat = "";
            for (var i = 0; i < sortie.Length; i += taille)
                resultat += garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i)));
            return resultat + garde.Terminer();
        }

        [Fact]
        public void Le_fait_dit_que_le_code_ne_voit_aucune_faute()
        {
            Assert.Contains("« Me llamo Adam. Hablo un poco español. ». " + LangueEtrangereAuTour.AucuneFauteVue, MessageEnvoye());
        }

        [Fact]
        public void Pas_de_repere_quand_le_code_voit_une_faute()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "5E", "Me llamo Adam. Tengo doce anos.", AccueilLot10, null, ditAuMicro: false) ?? "";
            Assert.Contains("IL A ÉCRIT UNE AUTRE PHRASE", fait);
            Assert.DoesNotContain(LangueEtrangereAuTour.AucuneFauteVue, fait);
            Assert.Null(AutrePhraseJusteGarde.Depuis("x\n\n" + fait));
        }

        [Theory]
        [InlineData(100000)]
        [InlineData(7)]
        [InlineData(1)]
        public void Sortie_exacte_du_banc_la_faute_inventee_devient_c_est_juste(int taille)
        {
            var r = Filtrer(SortieFautive, taille);
            Assert.DoesNotContain("il manque un petit mot", r);
            Assert.DoesNotContain("poco **de**", r);
            Assert.Contains("le ñ est parfait, bravo pour la copie ! Et ta phrase est juste, telle que tu l'as écrite !\n\n", r);
            Assert.Contains("Pour taper le ñ la prochaine fois", r);
            Assert.EndsWith(Tableau, r);                                  // le tableau et sa ligne ✗ ne bougent pas
        }

        [Fact]
        public void Faute_inventee_dans_la_premiere_phrase_donne_le_verdict_cite()
        {
            var r = Filtrer("Presque ! Il faut dire « Hablo un poco de español ». Pour le ñ, appuie longtemps sur n.\n\n" + Tableau, 5);
            Assert.StartsWith("Presque ! « Me llamo Adam. Hablo un poco español » : c'est juste, telle que tu l'as écrite ! Pour le ñ", r);
        }

        [Theory]
        // Bonne réponse : rien ne change.
        [InlineData("« Me llamo Adam. Hablo un poco español. » : c'est juste ! Pour le ñ, appuie longtemps sur n.\n\n")]
        // Variante présentée comme variante, pas comme faute.
        [InlineData("C'est juste ! On peut aussi dire « hablo un poco de español ».\n\n")]
        // Un vrai mot ajouté (article) : jamais touché par le code.
        [InlineData("Attention, on dit « me llamo Adam y hablo un poco español ».\n\n")]
        public void Ne_touche_pas_au_reste(string debut)
        {
            Assert.Equal(debut + Tableau, Filtrer(debut + Tableau, 3));
        }

        [Fact]
        public void Apres_le_tableau_rien_n_est_filtre()
        {
            var suite = Tableau + "\n\nIl manque un accent, on dit « hablo un poco de español » plus souvent.";
            Assert.Equal("Bravo !\n\n" + suite, Filtrer("Bravo !\n\n" + suite, 4));
        }

        [Theory]
        [InlineData("me gusta el fútbol", "me gusta fútbol", false)]    // vraie faute : article manquant
        [InlineData("hablo un poco de español", "hablo un poco español", true)]
        [InlineData("hablo un poco español", "hablo un poco de español", true)]
        [InlineData("un poco de agua", "un poco agua", false)]          // « de » obligatoire hors langue
        [InlineData("yo me llamo adam", "me llamo adam", true)]
        [InlineData("hablo el español", "hablo español", true)]
        [InlineData("yo soy estudiante", "yo es estudiante", false)]    // substitution : pas une variante
        public void Variantes_facultatives_connues(string cite, string eleve, bool attendu)
        {
            static List<string> M(string s) => s.Split(' ').ToList();
            Assert.Equal(attendu, AutrePhraseJusteGarde.VarianteFacultative(M(cite), M(eleve)));
        }

        [Fact]
        public void Sans_le_fait_pas_de_garde()
        {
            Assert.Null(AutrePhraseJusteGarde.Depuis(MessageAdam));
            Assert.Null(AutrePhraseJusteGarde.Depuis(null));
        }
    }
}
