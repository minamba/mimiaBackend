using System.Text;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// D11 (audit espagnol 2, tranché par Min's le 04/12/2026) : la question de compréhension orale en espagnol suit la
    /// classe. 5e : en français. 4e : en espagnol simple, redonnée en français s'il bloque. 3e : en espagnol. À tous les
    /// niveaux, la réponse de l'élève est acceptée en français OU en espagnol. Avant : la consigne d'écoute disait
    /// « questionne en français » à tous, et le fait « LANGUE DE CE MESSAGE » (moitié en espagnol dès la 3e, ou dès qu'il
    /// écrit en espagnol) demandait les questions en espagnol — contradiction relevée en audit 2.
    /// </summary>
    public class D11QuestionComprehensionParNiveauTests
    {
        private const string Agent = "agent-espagnol";
        private static readonly PromptsPedagogiques.ExerciceLangue[] Ecoute = [PromptsPedagogiques.ExerciceLangue.Ecoute];

        private static string Consigne(string? niveau, string agent = Agent) =>
            PromptsPedagogiques.ExercicesLangue(agent, Ecoute, niveau);

        // ---------------------------------------------------------------- consigne d'écoute par niveau

        [Theory]
        [InlineData("CINQUIEME", "EN FRANÇAIS (il est en 5e)")]
        [InlineData("5E", "EN FRANÇAIS (il est en 5e)")]
        [InlineData("SIXIEME", "EN FRANÇAIS (il est en 6e)")]
        [InlineData("QUATRIEME", "EN ESPAGNOL SIMPLE (il est en 4e)")]
        [InlineData("TROISIEME", "EN ESPAGNOL (il est en 3e)")]
        [InlineData("SECONDE", "EN ESPAGNOL (il est en seconde)")]
        public void Consigne_d_ecoute_espagnol_donne_la_langue_de_la_question_de_sa_classe(string niveau, string attendu)
        {
            var c = Consigne(niveau);
            Assert.Contains("- QUESTIONNE APRÈS, " + attendu, c);
            Assert.DoesNotContain("QUESTIONNE APRÈS, EN FRANÇAIS. La compréhension se vérifie", c);
            Assert.Contains("SA RÉPONSE EST ACCEPTÉE EN FRANÇAIS OU EN ESPAGNOL", c);
            Assert.Contains("[ES]", c);
            Assert.DoesNotContain("{BALISE}", c);
        }

        [Fact]
        public void Quatrieme_redonne_la_question_en_francais_s_il_bloque_troisieme_reste_en_espagnol()
        {
            Assert.Contains("redonne-la EN FRANÇAIS", Consigne("QUATRIEME"));
            Assert.DoesNotContain("redonne-la EN FRANÇAIS", Consigne("TROISIEME"));
            Assert.Contains("redis-la plus simplement, en espagnol", Consigne("TROISIEME"));
            Assert.DoesNotContain("redonne-la EN FRANÇAIS", Consigne("CINQUIEME"));
        }

        [Theory]
        [InlineData("QUATRIEME")]
        [InlineData("TROISIEME")]
        public void Question_en_espagnol_dans_sa_balise_avec_les_mots_que_l_ecran_affiche(string niveau)
        {
            // ardoise.js (QUESTION_SUR_L_ECOUTE) n'affiche une question [ES] posée juste après le passage que si elle porte
            // « según el texto » ou « lo que has entendido » : sinon elle est cachée comme une suite du passage.
            var c = Consigne(niveau);
            Assert.Contains("PROPRE balise [ES]", c);
            Assert.Contains("« Según el texto, … »", c);
            Assert.Contains("« Dime lo que has entendido »", c);
        }

        [Fact]
        public void Cinquieme_question_hors_de_la_balise()
        {
            var c = Consigne("CINQUIEME");
            Assert.Contains("hors de la balise [ES]", c);
            Assert.DoesNotContain("Según el texto", c);
        }

        [Theory]
        [InlineData("agent-anglais", "TROISIEME")]
        [InlineData("agent-anglais", "CINQUIEME")]
        [InlineData(Agent, null)]
        [InlineData(Agent, "")]
        [InlineData(Agent, "CP")]
        public void Autres_langues_et_classe_inconnue_consigne_commune_inchangee_a_l_octet(string agent, string? niveau)
        {
            Assert.Equal(PromptsPedagogiques.ExercicesLangue(agent, Ecoute), PromptsPedagogiques.ExercicesLangue(agent, Ecoute, niveau));
            Assert.Contains("QUESTIONNE APRÈS, EN FRANÇAIS. La compréhension se vérifie", PromptsPedagogiques.ExercicesLangue(agent, Ecoute, niveau));
        }

        [Fact]
        public void La_puce_remplacee_existe_bien_dans_la_consigne_commune()
        {
            // Garde contre une retouche de la consigne qui casserait le Replace en silence.
            Assert.Contains(PromptsPedagogiques.QuestionneEnFrancais, Consigne(null));
            Assert.Single(Consigne("TROISIEME").Split("- QUESTIONNE APRÈS").Skip(1));
        }

        [Fact]
        public void Sans_exercice_d_ecoute_rien_ne_change()
        {
            var dictee = new[] { PromptsPedagogiques.ExerciceLangue.Dictee };
            Assert.Equal(PromptsPedagogiques.ExercicesLangue(Agent, dictee), PromptsPedagogiques.ExercicesLangue(Agent, dictee, "TROISIEME"));
            Assert.Equal(string.Empty, PromptsPedagogiques.ExercicesLangue(Agent, [], "TROISIEME"));
        }

        // ---------------------------------------------------------------- rappel du tour (écoute ouverte)

        [Theory]
        [InlineData("CINQUIEME", "EN FRANÇAIS")]
        [InlineData("QUATRIEME", "EN ESPAGNOL SIMPLE")]
        [InlineData("TROISIEME", "EN ESPAGNOL (")]
        public void Rappel_du_tour_passe_avant_LANGUE_DE_CE_MESSAGE(string niveau, string attendu)
        {
            var r = LangueEtrangereAuTour.RappelQuestionDeComprehension(Agent, niveau);
            Assert.NotNull(r);
            Assert.StartsWith("[QUESTION DE COMPRÉHENSION — QUESTIONNE APRÈS, " + attendu, r);
            Assert.Contains("passe avant « LANGUE DE CE MESSAGE »", r);
            Assert.EndsWith("]", r);
            Assert.True(r!.Length < 700, $"rappel trop long : {r.Length} car.");
        }

        [Theory]
        [InlineData("agent-anglais", "TROISIEME")]
        [InlineData("agent-francais", "CINQUIEME")]
        [InlineData(Agent, null)]
        public void Pas_de_rappel_hors_espagnol_ou_classe_inconnue(string agent, string? niveau) =>
            Assert.Null(LangueEtrangereAuTour.RappelQuestionDeComprehension(agent, niveau));

        // ---------------------------------------------------------------- cas figés : 5e/4e/3e × réponse FR/ES

        public static TheoryData<string, string> NiveauxEtReponses => new()
        {
            { "CINQUIEME", "Ana se lève à sept heures et elle va au collège à vélo avec son frère." },
            { "CINQUIEME", "Ana se levanta a las siete y va al instituto en bici." },
            { "QUATRIEME", "Ana se lève à sept heures et elle va au collège à vélo avec son frère." },
            { "QUATRIEME", "Ana se levanta a las siete y va al instituto en bici." },
            { "TROISIEME", "Ana se lève à sept heures et elle va au collège à vélo avec son frère." },
            { "TROISIEME", "Ana se levanta a las siete y va al instituto en bici." },
        };

        private const string ProfAvecPassage =
            "Écoute bien, je te lis un court texte.\n\n[ES]Ana se levanta a las siete. Desayuna con su hermano y va al instituto en bici.[/ES]";

        [Theory]
        [MemberData(nameof(NiveauxEtReponses))]
        public void Reponse_FR_ou_ES_acceptee_le_rappel_le_dit_et_le_fait_du_tour_ne_reclame_pas_l_autre_langue(string niveau, string reponse)
        {
            var rappel = LangueEtrangereAuTour.RappelQuestionDeComprehension(Agent, niveau)!;
            Assert.Contains("SA RÉPONSE EST ACCEPTÉE EN FRANÇAIS OU EN ESPAGNOL", rappel);
            Assert.Contains("tu ne lui demandes pas de répondre dans l'autre langue", rappel);

            var fait = LangueEtrangereAuTour.Fait(Agent, niveau, reponse, ProfAvecPassage, null, false) ?? string.Empty;
            // Sa réponse juste n'est pas une faute tapée, et aucun fait ne lui demande de la redire dans l'autre langue.
            Assert.DoesNotContain("✗", fait);
            Assert.DoesNotContain("réponds en français", fait, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("redis-le en espagnol", fait, StringComparison.OrdinalIgnoreCase);
        }

        // ---------------------------------------------------------------- garde de sortie : la question espagnole passe intacte

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        // Un mot en attente (« espanol » ✗) : la question espagnole du professeur, qui contient « español », reste intacte (#127).
        private static readonly List<(string Role, string? Contenu)> FilAvecMotEnAttente =
        [
            ("user", "Hablo un poco espanol."),
            ("assistant", "Casi.\n\n[ARDOISE]\nHablo un poco espanol.\n✗ « espanol » : il manque un signe sur une lettre\n[/ARDOISE]\n\nOn fait une compréhension orale ?"),
            ("user", "oui"),
        ];

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Question_espagnole_apres_le_passage_sort_intacte(int taille)
        {
            const string sortie = "Escucha bien. [ES]Ana habla español con su hermano y va al instituto en bici.[/ES]\n\n"
                + "[ES]Según el texto, ¿qué lengua habla Ana con su hermano? Dime lo que has entendido.[/ES]";
            var garde = FormeJusteGarde.Pour(FilAvecMotEnAttente, null);
            Assert.NotNull(garde);
            Assert.Equal(sortie, Filtrer(garde!, sortie, taille));
        }

        // ---------------------------------------------------------------- cas du coordinateur : « avec le ñ, c'est tout bon »

        // Le fil d'accueil du détecteur corpus « FormeJusteGarde.accueil-mots-en-attente.prof » (CorpusRejeuTests).
        private static readonly List<(string Role, string? Contenu)> FilAccueilCorpus =
        [
            ("user", "Ayer mi padre comio en casa. Mi madre esta cansada. Me yamo Adam, hablo espanol y frances."),
            ("assistant", "[ARDOISE]\nAyer mi padre comio en casa. Mi madre esta cansada. Me yamo Adam, hablo espanol y frances.\n"
                + "✗ « comio » : il manque un accent écrit\n✗ « esta » : il manque un accent écrit\n✗ « yamo » : graphie\n"
                + "✗ « espanol » : il manque un signe sur une lettre\n✗ « frances » : il manque un accent écrit\n[/ARDOISE]\n¿Lo corriges?"),
        ];

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Validation_avec_le_ene_montre_la_forme_juste(int taille)
        {
            // Corpus lot 17 (détecteur accueil-mots-en-attente.prof) : le lot 17 sortait « "Hablo un poco espanol" avec le ñ ».
            const string sortie = "Oui, parfait, \"Hablo un poco español\" avec le ñ, c'est tout bon ! Il reste deux mots à corriger.";
            var garde = FormeJusteGarde.Pour(FilAccueilCorpus, null, accueil: true);
            Assert.NotNull(garde);
            Assert.Equal(sortie, Filtrer(garde!, sortie, taille));
        }

        [Theory]
        [InlineData(7)]
        [InlineData(5000)]
        public void Contre_epreuve_sans_validation_la_forme_tapee_est_remise_a_l_accueil(int taille)
        {
            // Même phrase sans « parfait / c'est tout bon » : règle inversée inchangée (la forme juste ne sort pas).
            const string sortie = "La dernière fois, tu as écrit \"Hablo un poco español\" avec le ñ.";
            Assert.DoesNotContain("español", Filtrer(FormeJusteGarde.Pour(FilAccueilCorpus, null, accueil: true)!, sortie, taille));
        }

        [Theory]
        [InlineData(7)]
        [InlineData(5000)]
        public void En_seance_valider_SA_phrase_jamais_corrigee_ne_donne_toujours_pas_la_reponse(int taille)
        {
            // Il n'a tapé que « espanol » : « parfait, "Hablo un poco español" avec le ñ » lui donnerait la réponse
            // (EnCorrection, inchangé, la remplace par l'indice).
            const string sortie = "Oui, parfait, \"Hablo un poco español\" avec le ñ, c'est tout bon !";
            Assert.DoesNotContain("español", Filtrer(FormeJusteGarde.Pour(FilAvecMotEnAttente, null)!, sortie, taille));
        }

        [Theory]
        [InlineData("Oui, parfait, \"Hablo un poco español\" avec le ñ, c'est tout bon !", true)]
        [InlineData("Bravo, « español » avec l'accent, c'est juste.", true)]
        [InlineData("Très bien, tu l'as écrit avec la tilde.", false)] // tout verbe « écrire » écarte l'exemption (prudence)
        [InlineData("Réécris \"español\" avec le ñ.", false)]
        [InlineData("Parfait ! Tu peux l'écrire avec le ñ ?", false)]
        [InlineData("Écris-le avec le ñ : \"español\".", false)]
        [InlineData("Parfait, \"español\", c'est tout bon !", false)] // ne nomme pas le signe : règle inchangée
        [InlineData("\"Hablo un poco español\" avec le ñ.", false)] // ne valide pas : règle inchangée
        public void ValideLeSigne_seulement_une_validation_qui_nomme_le_signe(string phrase, bool attendu) =>
            Assert.Equal(attendu, FormeJusteGarde.ValideLeSigne(phrase));

        [Theory]
        [InlineData(7)]
        [InlineData(5000)]
        public void Consigne_d_ecrire_avec_le_ene_ne_donne_toujours_pas_la_reponse(int taille)
        {
            const string sortie = "Réécris ta phrase \"Hablo un poco español\" avec le ñ.";
            var garde = FormeJusteGarde.Pour(FilAvecMotEnAttente, null);
            Assert.DoesNotContain("español", Filtrer(garde!, sortie, taille));
        }
    }
}
