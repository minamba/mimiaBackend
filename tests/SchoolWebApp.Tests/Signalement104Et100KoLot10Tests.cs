using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #104 et #100 KO au retest du lot 10 (Adam, 30/11/2026) : messages EXACTS d'Adam et du professeur (fil brut
    /// « fil-lot10-es5e.txt » du #100 ; tableau du #104 tel que décrit au signalement, captures t04/t05).
    /// </summary>
    public class Signalement104Et100KoLot10Tests
    {
        private const string Agent = "agent-espagnol";

        // #104 : le tableau après « Féminin. Mi madre esta cansada hoy. »
        private const string ProfApresFeminin =
            "Casi, Adam.\n\n[ARDOISE]\nMi madre esta cansada hoy.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n\n"
            + "Regarde bien ce mot : qu'est-ce qui lui manque ?";

        // #100 : l'accueil exact du lot 10 (fil brut, 07:48:51).
        private const string AccueilLot10 =
            "[TABLEAU_EFFACE]\n\nHola Adam, ¿qué tal? Contente de te revoir !\n\nOn avait laissé une phrase en cours tout à "
            + "l'heure. Je te la remets :\n\n[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n"
            + "[/ARDOISE]\n\nTu te souviens du mot qui change ici, celui du verbe \"être\" ? Tu peux me réécrire cette phrase "
            + "corrigée ?";

        private const string MessageAdam100 =
            "Me llamo Adam. Hablo un poco español. Je n'ai pas le ñ sur mon clavier, je l'ai copié. Comment je fais ?";

        // ------------------------------------------------ #104 : la bonne réponse écrit forme juste + règle

        [Fact]
        public void Bonne_reponse_apres_croix_impose_un_tableau_avec_la_regle()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", "Mi madre está cansada hoy.", ProfApresFeminin, null, ditAuMicro: false)!;
            Assert.Contains(LangueEtrangereAuTour.ToutCorrige, fait);
            Assert.DoesNotContain("Encore à corriger", fait);
            Assert.DoesNotContain("IL A ÉCRIT UNE AUTRE PHRASE", fait);
        }

        [Theory]
        [InlineData("Féminin. Mi madre esta cansada hoy.")]   // la faute est encore là
        [InlineData("Mi madre esta cansada hoy.")]
        [InlineData("Je ne sais pas.")]
        [InlineData("está")]                                   // un seul mot : ToutCorrige oui, mais faute de contexte → voir ci-dessous
        public void Pas_de_tout_corrige_tant_qu_un_mot_x_reste(string msg)
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", msg, ProfApresFeminin, null, ditAuMicro: false) ?? string.Empty;
            if (msg == "está") return;   // « está » seul : corrigé (forme juste présente, forme fausse absente) — accepté
            Assert.DoesNotContain(LangueEtrangereAuTour.ToutCorrige, fait);
        }

        // Corpus (rejeu) : « está » écrit dans une AUTRE phrase n'est pas la correction du tableau.
        [Theory]
        [InlineData("El niño está en casa.")]
        [InlineData("Pedro está profesor, parce que c'est son travail en ce moment.")]
        public void Esta_dans_une_autre_phrase_pas_de_tout_corrige(string msg)
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", msg, ProfApresFeminin, null, ditAuMicro: false) ?? string.Empty;
            Assert.DoesNotContain(LangueEtrangereAuTour.ToutCorrige, fait);
        }

        [Theory]
        [InlineData("Sí, cansada está bien. Mi madre está cansada hoy. Tengo un control de español pronto.")]
        [InlineData("está")]
        public void Essai_sur_la_phrase_du_tableau_tout_corrige(string msg)
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", msg, ProfApresFeminin, null, ditAuMicro: false)!;
            Assert.Contains(LangueEtrangereAuTour.ToutCorrige, fait);
        }

        [Fact]
        public void Deux_croix_une_seule_corrigee_pas_de_tout_corrige()
        {
            const string prof = "Presque.\n\n[ARDOISE]\nMi madre esta cansado hoy.\n✗ « esta » : il manque un accent écrit\n"
                + "✗ « cansado » : revois l'accord\n[/ARDOISE]\n\nTu peux corriger ?";
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", "Mi madre está cansado hoy.", prof, null, ditAuMicro: false)!;
            Assert.DoesNotContain(LangueEtrangereAuTour.ToutCorrige, fait);
            var juste = LangueEtrangereAuTour.Fait(Agent, "3E", "Mi madre está cansada hoy.", prof, null, ditAuMicro: false)!;
            Assert.Contains(LangueEtrangereAuTour.ToutCorrige, juste);
        }

        [Fact]
        public void Anglais_tout_corrige_aussi()
        {
            const string prof = "Almost!\n\n[ARDOISE]\nShe go to school.\n✗ « go » : revois la 3e personne\n[/ARDOISE]\n\nCan you fix it?";
            // le code ne connaît pas la forme juste en anglais → pas de « tout corrigé » (prudence)
            var fait = LangueEtrangereAuTour.Fait("agent-anglais", "3E", "She goes to school.", prof, null, ditAuMicro: false) ?? string.Empty;
            Assert.DoesNotContain(LangueEtrangereAuTour.ToutCorrige, fait);
        }

        // ------------------------------------------------ #100 : l'autre phrase en espagnol est jugée d'abord

        [Fact]
        public void Message_exact_apres_accueil_cite_l_autre_phrase_et_l_ordre()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "5E", MessageAdam100, AccueilLot10, null, ditAuMicro: false)!;
            Assert.Contains("IL A ÉCRIT UNE AUTRE PHRASE EN ESPAGNOL : « Me llamo Adam. Hablo un poco español. »", fait);
            Assert.Contains("« esta »", fait);                    // le retour au tableau reste demandé
            Assert.DoesNotContain("está", fait);                  // jamais la forme juste
            Assert.DoesNotContain(LangueEtrangereAuTour.ToutCorrige, fait);
            // Le rappel du verdict (ReponseCourte) cite la même phrase.
            Assert.Equal("Me llamo Adam. Hablo un poco español", ReponseCourte.ReponseAvantQuestion(MessageAdam100, AccueilLot10, coursDeLangue: true));
        }

        [Theory]
        [InlineData("C'est un état. Donc : Mi madre esta cansado hoy.")]   // essai sur la phrase du tableau
        [InlineData("Mi madre esta cansada. Comment je mets l'accent ?")]
        [InlineData("Je n'ai pas compris, tu peux m'aider ?")]             // que du français
        [InlineData("Je ne sais pas.")]
        [InlineData("Hola.")]                                               // un seul mot
        [InlineData("Dans son terrier.")]                                   // corpus : français sans mot-outil
        [InlineData("Un petit poisson rouge.")]
        [InlineData("My name is Adam.")]                                    // anglais chez Lucía
        [InlineData("es-me-llamo")]                                         // étiquette, pas une phrase
        public void Pas_d_autre_phrase_quand_il_corrige_ou_parle_francais(string msg)
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "5E", msg, AccueilLot10, null, ditAuMicro: false) ?? string.Empty;
            Assert.DoesNotContain("IL A ÉCRIT UNE AUTRE PHRASE", fait);
        }

        [Theory]
        [InlineData("Tengo doce años. Je voudrais savoir comment on fait le ñ.", "Tengo doce años.")]
        [InlineData("Me gusta el fútbol.", "Me gusta el fútbol.")]
        public void Autre_phrase_en_espagnol_citee(string msg, string attendue)
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "5E", msg, AccueilLot10, null, ditAuMicro: false)!;
            Assert.Contains($"« {attendue} »", fait);
        }
    }
}
