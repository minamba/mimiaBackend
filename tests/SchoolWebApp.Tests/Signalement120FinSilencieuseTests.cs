using System.Reflection;
using SchoolWebApp.Api.Builders.impl;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #120 (Adam, espagnol 3e et 5e, 30/11/2026) — deux au revoir de suite.
    ///
    /// Le professeur fait son bilan et salue dans les 90 dernières secondes ; à zéro, l'annonce « fin »
    /// faisait tout redire (« Le temps est écoulé, Adam ! … ¡Hasta pronto! »). L'écran demande désormais la
    /// FIN SILENCIEUSE : le tour ne dépose que les traces, et AUCUN texte ne part vers l'élève ni ne reste
    /// dans le message persisté. Ces tests figent la partie serveur de cette garantie (sans modèle, sans base).
    /// </summary>
    public class Signalement120FinSilencieuseTests
    {
        // La réponse que le modèle a RÉELLEMENT écrite au 2e tour (fil-lot15-5e.txt, 16:36:13), blocs de fin compris.
        private const string SecondTour5e =
            "Le temps est écoulé, Adam ! Tu as bien consolidé l'accent sur está et l'accord féminin de cansada "
            + "aujourd'hui. On reprendra francés et un peu de répétition orale la prochaine fois. ¡Hasta pronto!\n\n"
            + "[FICHE]\nnotion: Respecter l'accent tonique\ndomaine: Phonologie\netat: en cours\n[/FICHE]\n\n"
            + "[RAPPORT]\nAdam a consolidé l'accent écrit.\n[/RAPPORT]\n\n[FIN_SEANCE]";

        private static string SansTexteLibre(string contenu) =>
            (string)typeof(ChatViewModelBuilder)
                .GetMethod("SansTexteLibre", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, [contenu])!;

        [Fact]
        public void La_consigne_silencieuse_interdit_tout_texte_et_demande_les_blocs()
        {
            var consigne = PromptsPedagogiques.Accueil(TypeAccueil.FinSeanceSilencieuse);

            Assert.Contains("ta conclusion est DÉJÀ dite", consigne);
            Assert.Contains("N'écris AUCUNE phrase", consigne);
            Assert.Contains("[RAPPORT]", consigne);
            Assert.Contains("[FIN_SEANCE]", consigne);
            // Ce n'est PAS la consigne de fin habituelle (qui fait conclure et saluer).
            Assert.DoesNotContain("Termine en le saluant", consigne);
            Assert.NotEqual(PromptsPedagogiques.Accueil(TypeAccueil.FinSeance), consigne);
        }

        [Fact]
        public void Le_message_persiste_ne_garde_que_les_blocs()
        {
            var persiste = SansTexteLibre(SecondTour5e);

            Assert.DoesNotContain("Le temps est écoulé", persiste);
            Assert.DoesNotContain("Hasta pronto", persiste);
            Assert.StartsWith("[FICHE]", persiste);
            Assert.Contains("[RAPPORT]", persiste);
            Assert.EndsWith("[FIN_SEANCE]", persiste);
        }

        [Fact]
        public void Le_type_est_distinct_et_stable()
        {
            Assert.Equal(13, (int)TypeAccueil.FinSeanceSilencieuse);
            Assert.True(Enum.GetValues<TypeAccueil>().Count(t => (int)t == 13) == 1);
        }
    }
}
