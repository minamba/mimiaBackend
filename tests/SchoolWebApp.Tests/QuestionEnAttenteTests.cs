using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Audit espagnol 2, D6 et D14 (30/11/2026) : après une question de l'élève à côté de l'exercice, le professeur ne
    /// revenait pas à sa question en attente. Cas figés dans revues/audit-espagnol-2/D6-D14/cas.md avant le code.
    /// </summary>
    public class QuestionEnAttenteTests
    {
        private const string ProfD6 =
            "¡Sí, muy bien!\n\n[ARDOISE]\nbleu → azul\n[/ARDOISE]\n\nY ahora : comment dit-on « vert » en espagnol ?";
        private const string EleveD6 = "Attends, pourquoi on dit « el agua » alors que agua c'est féminin ?";
        private const string ProfD14 =
            "[TABLEAU_EFFACE]\n\n¡Hola Hugo! ¿Qué tal? Hoy seguimos con el pretérito. Cuéntame qué hiciste ayer, en dos frases.";
        private const string EleveD14 = "Antes, una pregunta: ¿cuál es la diferencia entre por y para?";
        private const string ProfMaths = "Bien ! Maintenant : combien font 7 × 8 ?";

        [Fact]
        public void D6_la_question_vert_est_citee()
        {
            Assert.Equal("Y ahora : comment dit-on « vert » en espagnol ?", QuestionEnAttente.Concerne(EleveD6, ProfD6));
        }

        [Fact]
        public void D14_la_consigne_du_preterit_est_citee()
        {
            Assert.Equal("Cuéntame qué hiciste ayer, en dos frases.", QuestionEnAttente.Concerne(EleveD14, ProfD14));
        }

        [Fact]
        public void Le_fait_cite_deux_fois_la_question_et_garde_la_regle_absolue()
        {
            var fait = QuestionEnAttente.Fait("Cuéntame qué hiciste ayer, en dos frases.");
            Assert.Equal(2, fait.Split("« Cuéntame qué hiciste ayer, en dos frases. »").Length - 1);
            Assert.Contains("ne la donne pas", fait);
        }

        [Theory]
        [InlineData("Attends, pourquoi 7 fois 8 c'est pareil que 8 fois 7 ?", ProfMaths)]
        [InlineData("C'est quoi la différence entre un sujet et un COD ?", "Quel est le sujet du verbe dans cette phrase ?")]
        [InlineData("Pourquoi c'est faux, j'avais mis un accent ?", "Non, regarde l'accent. Réessaie : comment dit-on « vert » ?")]
        [InlineData("J'ai une question : on dit comment « chien » en espagnol ?", ProfD6)]
        [InlineData("Je voudrais savoir pourquoi on dit « el agua » alors que c'est féminin ?", ProfD6)]
        [InlineData("Attends, ça veut dire quoi bird en français ?", ProfD6)]
        public void Positifs_tous_les_profs(string eleve, string prof)
        {
            Assert.NotNull(QuestionEnAttente.Concerne(eleve, prof));
        }

        [Theory]
        // K1 : il répond.
        [InlineData("verde", ProfD6)]
        [InlineData("verde ?", ProfD6)]
        [InlineData("C'est verde ?", ProfD6)]
        // K2 : réponse puis question.
        [InlineData("Verde. Et pourquoi on dit el agua alors ?", ProfD6)]
        // K3 : sa question EST la réponse.
        [InlineData("¿Cómo te llamas?", "Pose-moi une question en espagnol.")]
        [InlineData("Pourquoi il mange ?", "Transforme en question : Il mange. Quelle question obtiens-tu ?")]
        [InlineData("¿Cuál es tu color favorito?", "Traduis en espagnol : quelle est ta couleur préférée ?")]
        // K4 : maths.
        [InlineData("56 ?", ProfMaths)]
        [InlineData("c'est 56 ?", ProfMaths)]
        [InlineData("est-ce que c'est 56 ?", ProfMaths)]
        // K5 : demande d'aide sur la question en attente.
        [InlineData("Je trouve pas, c'est quoi ?", ProfD6)]
        [InlineData("c'est quoi la réponse ?", ProfD6)]
        [InlineData("Je sais pas, pourquoi c'est pas azul ?", ProfD6)]
        // K6 : aucune question en attente.
        [InlineData(EleveD6, "Bravo, c'est fini pour aujourd'hui.")]
        // K7 : sa question répond à « tu as des questions ? » / « que veux-tu faire ? ».
        [InlineData("Pourquoi on dit el agua alors que c'est féminin ?", "On a fini les couleurs. Tu as des questions ?")]
        [InlineData("Attends, on peut faire de la conjugaison ?", "¡Hola Adam! Hoy, on travaille ce que tu veux. ¿Qué quieres hacer?")]
        // Corpus (1re passe) : il demande une question ou une autre activité, ou propose une réponse (« pourquoi pas … »).
        [InlineData("4 kilos. Tu me poses encore une question sur le tableau ?", ProfMaths)]
        [InlineData("C'est fini l'histoire du chat ? Tu me poses une question dessus ?", ProfMaths)]
        [InlineData("Je préfère une autre question : tu peux me demander quel est l'animal le plus lourd ?", ProfMaths)]
        [InlineData("Maintenant je voudrais parler d'un objet : à quoi ça sert une paire de ciseaux et comment on l'utilise ?", ProfMaths)]
        [InlineData("On fait les nombres et les animaux ? Comment on dit chat et un, deux, trois ?", ProfD6)]
        [InlineData("Pose-moi une question : comment on dit « il s'appelle Pedro » en espagnol ? Je te réponds au micro.", ProfD6)]
        [InlineData("Pourquoi pas le 23 ?", ProfMaths)]
        public void Contre_cas_aucun_fait(string eleve, string prof)
        {
            Assert.Null(QuestionEnAttente.Concerne(eleve, prof));
        }

        // v2 (Omar, 🟠) : la question qui EST sa réponse, même après « attends » / « au fait » ou avec un mot interrogatif.
        [Theory]
        [InlineData("Attends, c'est 56 ?", ProfMaths)]
        [InlineData("Au fait, c'est 56 ?", ProfMaths)]
        [InlineData("Attends, est-ce que c'est 56 ?", ProfMaths)]
        [InlineData("Attends... c'est 12 ?", "Combien font 3 × 4 ?")]
        [InlineData("Attends, c'est verde ?", ProfD6)]
        [InlineData("Attends, c'est le chat le sujet ?", "Quel est le sujet du verbe dans cette phrase ?")]
        [InlineData("Est-ce que c'est 56 ? Pourquoi 7 fois 8 ça fait 56 ?", ProfMaths)]
        [InlineData("c'est 12 ? comment on sait que c'est 12 ?", "Combien font 3 × 4 ?")]
        [InlineData("Pourquoi c'est verde et pas verda ?", ProfD6)]
        [InlineData("Comment on écrit verde, avec un b ou un v ?", ProfD6)]
        [InlineData("Le sujet c'est le chat ? Pourquoi c'est pas la souris ?", "Quel est le sujet du verbe dans cette phrase ?")]
        [InlineData("Comment ça s'écrit 12 en lettres, douze ?", "Écris le nombre 12 en lettres.")]
        [InlineData("Attends, j'ai une question : c'est pas plutôt 54 ?", ProfMaths)]
        public void V2_question_qui_est_la_reponse_aucun_fait(string eleve, string prof)
        {
            Assert.Null(QuestionEnAttente.Concerne(eleve, prof));
        }

        // v2 (Omar, 🔴) : dictée — le texte caché ne doit jamais devenir la question citée, et aucun fait pendant une dictée.
        [Theory]
        [InlineData("Attends, comment ça s'écrit trésor ?", "C'est parti pour la dictée !\n\n[DICTEE]\nLe garçon trouve un trésor.\n[/DICTEE]")]
        [InlineData("Attends, comment on écrit chat ?", "Dictée ! Tu l'écris sur ton cahier ?\n\n[DICTEE]\nOù est mon chat ?\n[/DICTEE]")]
        [InlineData("Attends, pourquoi il y a un s ?", "Écoute bien.\n\n[DICTEE]\nLes enfants jouent. Explique-moi pourquoi tu ris.\n[/DICTEE]")]
        [InlineData("Attends, pourquoi on dit el agua alors que c'est féminin ?", "Écoute bien.\n\n[DICTEE]\nOù est mon chat ?\n[/DICTEE]")]
        [InlineData("Attends, pourquoi on dit el agua alors que c'est féminin ?", "Écris la phrase que je te dicte : Le chat dort sur le lit.")]
        [InlineData("Attends, pourquoi on dit el agua alors que c'est féminin ?", "Dictado : escribe lo que oyes.")]
        public void V2_dictee_aucun_fait(string eleve, string prof)
        {
            Assert.Null(QuestionEnAttente.Concerne(eleve, prof));
        }

        [Theory]
        [InlineData("Écoute bien.\n\n[DICTEE]\nLes enfants jouent. Explique-moi pourquoi tu ris.\n[/DICTEE]")]
        [InlineData("Dictée ! Tu l'écris sur ton cahier ?\n\n[DICTEE]\nOù est mon chat ?\n[/DICTEE]")]
        [InlineData("C'est parti !\n\n[DICTEE]\nLe garçon trouve un trésor.\n[/DICTEE]")]
        [InlineData("Écoute.\n[A_ECOUTER]Raconte-moi ta journée ?[/A_ECOUTER]")]
        public void V2_le_texte_cache_n_est_jamais_cite(string prof)
        {
            var attente = QuestionEnAttente.Attente(prof);
            var cache = prof[(prof.IndexOf(']') + 1)..prof.LastIndexOf('[')].Trim();
            Assert.True(attente is null || !attente.Contains(cache.Split('\n')[0].Trim()), attente);
            if (attente is not null)
                Assert.DoesNotContain(cache.Split('\n')[0].Trim(), QuestionEnAttente.Fait(attente));
        }

        [Fact]
        public void V2_dictee_ouverte_jusqu_a_la_correction()
        {
            var dictee = "On fait une dictée.\n[DICTEE]\nLe chat dort.\n[/DICTEE]";
            Assert.True(QuestionEnAttente.DicteeOuverte(new[] { ProfD6, dictee }));
            Assert.True(QuestionEnAttente.DicteeOuverte(new[] { dictee, "Mot suivant, prends ton temps." }));
            Assert.False(QuestionEnAttente.DicteeOuverte(new[] { dictee, "[DICTEE_CORRIGEE]\n0 faute\n[/DICTEE_CORRIGEE]\nBravo ! " + ProfMaths }));
            Assert.False(QuestionEnAttente.DicteeOuverte(new[] { dictee, "[TABLEAU_EFFACE]\n" + ProfMaths }));
            Assert.False(QuestionEnAttente.DicteeOuverte(new[] { ProfD6, ProfMaths }));
        }
    }
}
