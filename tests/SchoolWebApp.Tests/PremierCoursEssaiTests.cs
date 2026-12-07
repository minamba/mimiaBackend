using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Reco 2 (Min's, 07/12/2026) : le bouton « Lancer mon 1er cours » ne s'affiche qu'en essai avec des minutes
    /// encore là. Même règle que le refus EssaiEpuise du quota (pot de la famille OU part de l'enfant à zéro).
    /// </summary>
    public class PremierCoursEssaiTests
    {
        private const int EleveId = 42;
        private const int ParentId = 7;

        private static AccesForfaitService Service(EtatQuota? etat)
        {
            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.GetEtatQuotaAsync(ParentId, It.IsAny<CancellationToken>())).ReturnsAsync(etat);
            var credits = new Mock<ICreditsFichesRepository>();
            credits.Setup(c => c.ParentDeLEleveAsync(EleveId, It.IsAny<CancellationToken>())).ReturnsAsync(ParentId);
            return new AccesForfaitService(abonnements.Object, new Mock<IParentRepository>().Object, credits.Object,
                Options.Create(new ExemptionFacturation()));
        }

        private static EtatQuota Essai(int potConsomme = 0, int enfantConsomme = 0) => new()
        {
            EstEssai = true,
            MinutesAllouees = 30,
            MinutesConsommees = potConsomme,
            Enfants = [new QuotaEnfant { EleveId = EleveId, MinutesPlafond = 30, MinutesConsommees = enfantConsomme }],
        };

        [Fact]
        public async Task Essai_neuf_le_bouton_est_propose() =>
            Assert.True(await Service(Essai()).EssaiRestantPourEleveAsync(EleveId));

        [Fact]
        public async Task Essai_epuise_par_la_famille_pas_de_bouton() =>
            Assert.False(await Service(Essai(potConsomme: 30)).EssaiRestantPourEleveAsync(EleveId));

        [Fact]
        public async Task Part_de_l_enfant_epuisee_pas_de_bouton() =>
            Assert.False(await Service(Essai(enfantConsomme: 30)).EssaiRestantPourEleveAsync(EleveId));

        [Fact]
        public async Task Abonne_payant_pas_de_bouton()
        {
            var etat = Essai();
            etat.EstEssai = false;
            Assert.False(await Service(etat).EssaiRestantPourEleveAsync(EleveId));
        }

        [Fact]
        public async Task Sans_abonnement_pas_de_bouton() =>
            Assert.False(await Service(null).EssaiRestantPourEleveAsync(EleveId));
    }
}
