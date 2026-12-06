using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// L'ENCART PARRAINAGE DE /tarifs (Min's 4709, 06/12/2026) : la grille publique porte les deux pourcentages réglés
    /// dans l'administration ; `parrainage` vaut null (encart masqué) si un pourcentage est à 0 ou si la lecture échoue.
    /// La grille reste servie dans tous les cas. Aucune base.
    /// </summary>
    public class TarifsParrainageTests
    {
        private static AbonnementsController Controleur()
        {
            var abos = new Mock<IAbonnementRepository>();
            abos.Setup(a => a.GetOffresAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<OffreTarif>());
            abos.Setup(a => a.GetOffresRechargeAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<OffreRechargeTarif>());
            return new AbonnementsController(abos.Object, Mock.Of<IChatContexteResolver>(),
                Options.Create(new ExemptionFacturation()), NullLogger<AbonnementsController>.Instance);
        }

        private static JsonElement Lire(IActionResult resultat)
        {
            var ok = Assert.IsType<OkObjectResult>(resultat);
            return JsonSerializer.SerializeToElement(ok.Value);
        }

        private static Mock<ICodesPromoService> Reglages(int filleul, int parrain)
        {
            var codes = new Mock<ICodesPromoService>();
            codes.Setup(c => c.ReglagesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ReglagesParrainage(filleul, parrain));
            return codes;
        }

        [Fact]
        public async Task Reglages_15_10_sont_dans_la_grille()
        {
            var json = Lire(await Controleur().Offres(default, Reglages(10, 15).Object));
            var p = json.GetProperty("parrainage");
            Assert.Equal(15, p.GetProperty("PourcentageParrain").GetInt32());
            Assert.Equal(10, p.GetProperty("PourcentageFilleul").GetInt32());
            Assert.True(json.TryGetProperty("formules", out _));
        }

        [Theory]
        [InlineData(0, 15)]
        [InlineData(10, 0)]
        [InlineData(0, 0)]
        public async Task Un_pourcentage_a_zero_masque_l_encart(int filleul, int parrain)
        {
            var json = Lire(await Controleur().Offres(default, Reglages(filleul, parrain).Object));
            Assert.Equal(JsonValueKind.Null, json.GetProperty("parrainage").ValueKind);
        }

        [Fact]
        public async Task Reglages_illisibles_la_grille_reste_et_l_encart_se_masque()
        {
            var codes = new Mock<ICodesPromoService>();
            codes.Setup(c => c.ReglagesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("base"));
            var json = Lire(await Controleur().Offres(default, codes.Object));
            Assert.Equal(JsonValueKind.Null, json.GetProperty("parrainage").ValueKind);
            Assert.True(json.TryGetProperty("formules", out _));
        }
    }
}
