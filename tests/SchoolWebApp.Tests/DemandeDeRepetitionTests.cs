using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;
using SchoolWebApp.Api.Services.Voix;
using DomainMessage = SchoolWebApp.Domain.Models.Message;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Audit espagnol 2, D7 (30/11/2026) : « On peut faire de la répétition orale ? Tu me dis une petite phrase en espagnol
    /// et je la répète. » — le professeur annonçait l'exercice puis s'arrêtait. Cas figés dans
    /// revues/audit-espagnol-2/D7/cas.md avant le code.
    /// </summary>
    public class DemandeDeRepetitionTests
    {
        private const string MessageD7 =
            "On peut faire de la répétition orale ? Tu me dis une petite phrase en espagnol et je la répète.";

        [Theory]
        [InlineData(MessageD7)]
        [InlineData("Je veux m'entraîner à l'oral : donne-moi un mot à répéter.")]
        [InlineData("On peut travailler la prononciation ?")]
        [InlineData("on fait de la répétition")]
        [InlineData("Tu me donnes des phrases à répéter ?")]
        public void La_demande_de_repetition_recoit_le_fait(string message)
        {
            Assert.True(DemandeDeRepetition.Concerne("agent-espagnol", message));
        }

        [Theory]
        [InlineData("Tu peux répéter ?")]
        [InlineData("Je répète : el perro")]
        [InlineData("el perro")]
        [InlineData("J'ai pas compris, tu peux répéter la phrase ?")]
        [InlineData("Peux-tu répéter plus lentement ?")]
        [InlineData("Comment dit-on vert ?")]
        public void Ce_qui_n_est_pas_une_demande_d_exercice_ne_recoit_rien(string message)
        {
            Assert.False(DemandeDeRepetition.Concerne("agent-espagnol", message));
        }

        [Theory]
        [InlineData("agent-maths")]
        [InlineData("agent-francais")]
        [InlineData("agent-histoire-geo")]
        public void Hors_langues_etrangeres_rien(string agent)
        {
            Assert.False(DemandeDeRepetition.Concerne(agent, MessageD7));
        }

        [Fact]
        public void Les_autres_langues_ont_leur_balise()
        {
            Assert.True(DemandeDeRepetition.Concerne("agent-anglais", MessageD7));
            Assert.Contains("[EN]…[/EN]", DemandeDeRepetition.Fait("agent-anglais"));
            Assert.Contains("[ES]…[/ES]", DemandeDeRepetition.Fait("agent-espagnol"));
        }

        /// <summary>Le format demandé par le fait est bien celui que lit le micro (CibleADire).</summary>
        [Fact]
        public void Le_format_demande_est_lu_par_CibleADire()
        {
            var sortie = "¡Vamos, Adam! Écoute bien et répète. Répète après moi : [ES]Me llamo Adam.[/ES]";
            Assert.Equal("me llamo adam", PrononciationEnLangue.CibleADire(sortie, "es")?.ToLowerInvariant().Trim('.', ' '));
        }

        /// <summary>Banc du 30/11 (D7v2, 3e) : l'ordre écrit en espagnol, « después de mí », est lu lui aussi.</summary>
        [Fact]
        public void Repite_despues_de_mi_est_lu_par_CibleADire()
        {
            var sortie = "¡Perfecto! Vamos a trabajar la pronunciación un poquito.\n\n[ARDOISE]\nRepite después de mí\n[/ARDOISE]\n\n"
                +"Repite después de mí: [ES]Mi hermano tiene quince años.[/ES]";
            Assert.NotNull(PrononciationEnLangue.CibleADire(sortie, "es"));
        }

        [Fact]
        public void Le_message_D7_charge_l_expression_orale()
        {
            Assert.Contains(PromptsPedagogiques.ExerciceLangue.ExpressionOrale,
                DetecteurExercicesLangue.Concernes([], MessageD7));
            Assert.Contains(PromptsPedagogiques.ExerciceLangue.ExpressionOrale,
                DetecteurExercicesLangue.Concernes([], "ok\n\n" + DemandeDeRepetition.Fait("agent-espagnol")));
        }

        [Fact]
        public void Repete_tout_seul_ne_charge_pas_l_expression_orale()
        {
            DomainMessage[] historique =
            [
                new DomainMessage { Role = "assistant", Contenu = "Écoute bien : [ES]el perro[/ES]. Répète !" },
                new DomainMessage { Role = "user", Contenu = "el perro" },
                new DomainMessage { Role = "assistant", Contenu = "¡Sí! Tu peux répéter encore une fois ? Et la prononciation du r ?" },
            ];
            Assert.DoesNotContain(PromptsPedagogiques.ExerciceLangue.ExpressionOrale,
                DetecteurExercicesLangue.Concernes(historique, "el perro"));
        }

        // D7 v2 (🟠 d'Omar, revues/audit-espagnol-2/omar/) : un REFUS de l'exercice ne déclenche ni le fait ni la section.
        [Theory]
        [InlineData("Je veux pas faire de répétition, on peut faire du vocabulaire ?")]
        [InlineData("Pas de répétition aujourd'hui, on fait une dictée ?")]
        [InlineData("J'en ai marre de la répétition, on peut faire autre chose ?")]
        [InlineData("Stop la répétition, on passe à la suite ?")]
        [InlineData("On a déjà fait la répétition hier, on peut faire autre chose ?")]
        [InlineData("Arrête la répétition orale, on fait les verbes ?")]
        [InlineData("Je n'ai pas envie de travailler la prononciation, tu peux me faire un exercice écrit ?")]
        public void Un_refus_de_la_repetition_ne_recoit_rien(string message)
        {
            Assert.False(DemandeDeRepetition.Concerne("agent-espagnol", message));
            Assert.DoesNotContain(PromptsPedagogiques.ExerciceLangue.ExpressionOrale,
                DetecteurExercicesLangue.Concernes(new List<DomainMessage>(), message));
        }

        [Theory]
        [InlineData("Je veux plus de vocabulaire, on fait de la répétition orale ?")]
        [InlineData("Pas les verbes, on fait de la répétition orale ?")]
        [InlineData("J'aime pas la grammaire mais on peut travailler la prononciation ?")]
        public void Une_vraie_demande_avec_une_negation_ailleurs_recoit_le_fait(string message)
        {
            Assert.True(DemandeDeRepetition.Concerne("agent-espagnol", message));
            Assert.Contains(PromptsPedagogiques.ExerciceLangue.ExpressionOrale,
                DetecteurExercicesLangue.Concernes(new List<DomainMessage>(), message));
        }
    }
}
