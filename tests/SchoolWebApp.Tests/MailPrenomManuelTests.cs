using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// « BONJOUR + PRÉNOM » À L'ENVOI MANUEL (Min's, 04/12/2026) : le prénom du parent est nettoyé (espaces, majuscule
    /// initiale) ; absent, « Bonjour {{prenom}}, » devient « Bonjour, » — jamais « Bonjour , ». Aucun accès base.
    /// </summary>
    public class MailPrenomManuelTests
    {
        private static DiffusionService Service() =>
            new(
                Mock.Of<IServiceScopeFactory>(),
                new JetonDesabonnement(
                    new ConfigurationBuilder().AddInMemoryCollection(
                        new Dictionary<string, string?> { ["Courrier:CleDesabonnement"] = "cle-de-test-uniquement-0123456789" }).Build(),
                    Mock.Of<Microsoft.Extensions.Hosting.IHostEnvironment>(h => h.EnvironmentName == "Production"),
                    Microsoft.Extensions.Options.Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                    NullLogger<JetonDesabonnement>.Instance),
                NullLogger<DiffusionService>.Instance);

        [Theory]
        [InlineData("camille", "Camille")]
        [InlineData("  Camille  ", "Camille")]
        [InlineData("jean-pierre", "Jean-Pierre")]
        [InlineData("marie  claire", "Marie Claire")]
        [InlineData("Élodie", "Élodie")]
        [InlineData("élodie", "Élodie")]
        [InlineData("", "")]
        [InlineData("   ", "")]
        [InlineData(null, "")]
        public void Prenom_nettoye(string? brut, string attendu) =>
            Assert.Equal(attendu, DiffusionService.PrenomAffiche(brut));

        [Theory]
        [InlineData("camille", "Bonjour Camille,")]
        [InlineData(null, "Bonjour,")]
        [InlineData("  ", "Bonjour,")]
        public void Formule_bonjour(string? prenom, string attendu)
        {
            var variables = new Dictionary<string, ValeurVariable> { ["prenom"] = new(DiffusionService.PrenomAffiche(prenom)) };
            Assert.Equal(attendu, Service().RemplacerVariables("Bonjour {{prenom}},", variables));
        }

        [Fact]
        public void Corps_html_sans_prenom_sans_espace_orpheline()
        {
            var variables = new Dictionary<string, ValeurVariable> { ["prenom"] = new(string.Empty) };
            var html = Service().ComposerCorps("Bonjour {{prenom}},\n\nMerci pour votre essai.", 0, variables);
            Assert.Contains("Bonjour,", html);
            Assert.DoesNotContain("Bonjour ,", html);
            Assert.DoesNotContain("{{", html);
        }
    }
}
