using SchoolWebApp.Api.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #95 v3 (Ismail) : une phrase espagnole TAPÉE qui finit par « ? » n'est pas une question de vocabulaire →
    /// tableau imposé + ligne ✗, aucune forme juste, pas de « presque ». La vraie question (« c'est bien la coche ? ») ne change pas.
    /// </summary>
    public class Signalement95V3QuestionTests
    {
        private const string Agent = "agent-espagnol";

        private static string Fait(string message) =>
            LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", message, null, null, ditAuMicro: false) ?? "";

        [Theory]
        [InlineData("¿Estas lista para el examen?", new[] { "Estás", "estás" })]
        [InlineData("Como te yamas?", new[] { "llamas", "Llamas" })]
        [InlineData("¿Dónde estais?", new[] { "estáis", "Estáis" })]
        public void Phrase_espagnole_tapee_avec_point_d_interrogation_garde_le_tableau_impose(string message, string[] justes)
        {
            var f = Fait(message);
            Assert.Contains("[ÉCRIT DE L'ÉLÈVE", f);
            Assert.Contains("EXACTEMENT ces lignes", f);
            Assert.Contains("✗", f);
            Assert.DoesNotContain("presque", f);
            Assert.DoesNotContain("corrige l'article", f);
            foreach (var juste in justes) Assert.DoesNotContain(juste, f);
        }

        [Theory]
        [InlineData("la voiture, en espagnol, c'est bien la coche ?")]
        [InlineData("c'est bien la coche ?")]
        public void Question_de_vocabulaire_inchangee(string message)
        {
            var f = Fait(message);
            Assert.Contains("C'est une question : commence par « presque », dis que l'article ne va pas et fais-le chercher", f);
            Assert.DoesNotContain("EXACTEMENT ces lignes", f);
            Assert.DoesNotContain("el coche", f);
        }
    }
}
