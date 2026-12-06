using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Stripe;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// PARRAIN EN ABONNEMENT ANNUEL (Min's, 06/12/2026) : chaque filleul payé = % parrain × prix MENSUEL de sa formule,
    /// en euros sur sa prochaine facture annuelle, plafonné à 100 % de cette facture, le reste reporté. Le parrain
    /// mensuel ne change pas. Stripe est simulé (aucun appel réseau).
    /// </summary>
    public class ParrainAnnuelTests
    {
        private const string Sub = "sub_parrain";
        private const long FamilleMensuel = 9900;   // 99 €/mois (exemple de la décision de Min's)
        private const long FamilleAnnuel = 108900;  // 1 089 €/an

        /// <summary>Un faux Stripe : un abonnement, des coupons, et le journal des écritures.</summary>
        private sealed class FauxStripe : HttpMessageHandler
        {
            public string Intervalle = "month";
            public long PrixArticle = FamilleMensuel;
            public string? CouponPose;
            public readonly List<string> CouponsCrees = [];
            public readonly List<string> MisesAJour = [];

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
            {
                var chemin = requete.RequestUri!.AbsolutePath;
                var corps = requete.Content is null ? string.Empty : WebUtility.UrlDecode(await requete.Content.ReadAsStringAsync(ct));

                if (chemin == $"/v1/subscriptions/{Sub}" && requete.Method == HttpMethod.Get) return Json(Abonnement());
                if (chemin == $"/v1/subscriptions/{Sub}") { MisesAJour.Add(corps); return Json(Abonnement()); }
                if (chemin.StartsWith("/v1/coupons/", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.NotFound)
                    {
                        Content = new StringContent("{\"error\":{\"type\":\"invalid_request_error\",\"code\":\"resource_missing\",\"message\":\"No such coupon\"}}", Encoding.UTF8, "application/json"),
                    };
                if (chemin == "/v1/coupons") { CouponsCrees.Add(corps); return Json("{\"id\":\"c\",\"object\":\"coupon\"}"); }

                throw new InvalidOperationException($"Appel Stripe inattendu : {requete.Method} {chemin}");
            }

            private string Abonnement()
            {
                var remise = CouponPose is null ? string.Empty
                    : $"{{\"id\":\"di_1\",\"object\":\"discount\",\"source\":{{\"type\":\"coupon\",\"coupon\":\"{CouponPose}\"}}}}";
                return $$$"""
                    {"id":"{{{Sub}}}","object":"subscription","discounts":[{{{remise}}}],
                     "items":{"object":"list","data":[{"id":"si_1","object":"subscription_item","quantity":1,
                       "price":{"id":"price_famille_{{{Intervalle}}}","object":"price","unit_amount":{{{PrixArticle}}},
                                "recurring":{"interval":"{{{Intervalle}}}","interval_count":1} } } ] } }
                    """;
            }

            private static HttpResponseMessage Json(string json) =>
                new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }

        private static (CodesPromoService Service, Mock<ICodesPromoRepository> Codes, FauxStripe Stripe)
            Service(int pointsEnAttente, bool annuel, string? abonnementCourant = Sub)
        {
            var stripe = new FauxStripe
            {
                Intervalle = annuel ? "year" : "month",
                PrixArticle = annuel ? FamilleAnnuel : FamilleMensuel,
            };

            var codes = new Mock<ICodesPromoRepository>();
            codes.Setup(c => c.ReductionsEnAttenteAsync(9, It.IsAny<CancellationToken>()))
                .ReturnsAsync(pointsEnAttente <= 0 ? [] : [new ParrainageInfo(1, 9, 5, 10, 15, pointsEnAttente, DateTime.UtcNow)]);

            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.AbonnementStripeCourantAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(abonnementCourant);
            abonnements.Setup(a => a.GetOffresAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
            [
                new OffreTarif { Code = "SOLO", PrixMensuelCentimes = 3990, PrixAnnuelCentimes = 43890, StripePrixAnnuelId = "price_solo_year" },
                new OffreTarif { Code = "FAMILLE", PrixMensuelCentimes = (int)FamilleMensuel, PrixAnnuelCentimes = (int)FamilleAnnuel, StripePrixAnnuelId = "price_famille_year" },
            ]);

            var service = new CodesPromoService(
                codes.Object, new Mock<IReglageRepository>().Object, abonnements.Object, new Mock<IParentRepository>().Object,
                Options.Create(new OptionsStripe { CleSecrete = "sk_test_faux" }), NullLogger<CodesPromoService>.Instance)
            {
                FabriqueClient = () => new StripeClient("sk_test_faux", httpClient: new SystemNetHttpClient(new HttpClient(stripe))),
            };

            return (service, codes, stripe);
        }

        [Fact]
        public async Task Parrain_mensuel_inchange_15_pourcent_de_sa_prochaine_facture()
        {
            var (service, codes, stripe) = Service(15, annuel: false);

            Assert.True(await service.PoserReductionsDuParrainAsync(9));

            var coupon = Assert.Single(stripe.CouponsCrees);
            Assert.Contains("id=mimia-parrain-15", coupon);
            Assert.Contains("percent_off=15", coupon);
            Assert.DoesNotContain("amount_off", coupon);
            codes.Verify(c => c.ConsommerAsync(9, 15, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Parrain_mensuel_au_dela_de_100_le_reste_attend()
        {
            var (service, codes, stripe) = Service(105, annuel: false);

            Assert.True(await service.PoserReductionsDuParrainAsync(9));

            Assert.Contains("percent_off=100", Assert.Single(stripe.CouponsCrees));
            codes.Verify(c => c.ConsommerAsync(9, 100, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Parrain_annuel_un_filleul_14_85_euros_sur_sa_facture_annuelle()
        {
            var (service, codes, stripe) = Service(15, annuel: true);

            Assert.True(await service.PoserReductionsDuParrainAsync(9));

            var coupon = Assert.Single(stripe.CouponsCrees);
            Assert.Contains("id=mimia-parrain-an-15-9900", coupon);
            Assert.Contains("amount_off=1485", coupon);
            Assert.Contains("currency=eur", coupon);
            Assert.Contains("duration=once", coupon);
            Assert.DoesNotContain("percent_off", coupon);
            Assert.Contains("discounts[0][coupon]=mimia-parrain-an-15-9900", Assert.Single(stripe.MisesAJour));
            codes.Verify(c => c.ConsommerAsync(9, 15, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Parrain_annuel_sept_filleuls_103_95_euros()
        {
            var (service, codes, stripe) = Service(7 * 15, annuel: true);

            Assert.True(await service.PoserReductionsDuParrainAsync(9));

            var coupon = Assert.Single(stripe.CouponsCrees);
            Assert.Contains("amount_off=10395", coupon);
            codes.Verify(c => c.ConsommerAsync(9, 105, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Parrain_annuel_un_coupon_deja_pose_s_additionne()
        {
            // 6 filleuls déjà posés (90 points = 89,10 €), un 7e arrive : le coupon est remplacé par 103,95 €.
            var (service, codes, stripe) = Service(15, annuel: true);
            stripe.CouponPose = "mimia-parrain-an-90-9900";

            Assert.True(await service.PoserReductionsDuParrainAsync(9));

            Assert.Contains("amount_off=10395", Assert.Single(stripe.CouponsCrees));
            var maj = Assert.Single(stripe.MisesAJour);
            Assert.DoesNotContain("discount]=di_1", maj); // l'ancien coupon de parrain est retiré
            codes.Verify(c => c.ConsommerAsync(9, 15, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Parrain_annuel_plafond_100_pourcent_de_la_facture_le_reste_est_reporte()
        {
            // 1 089 € / 99 € = 11 mois = 1 100 points au plus. 80 filleuls = 1 200 points : 1 100 posés, 100 attendent.
            var (service, codes, stripe) = Service(80 * 15, annuel: true);

            Assert.True(await service.PoserReductionsDuParrainAsync(9));

            Assert.Contains($"amount_off={FamilleAnnuel}", Assert.Single(stripe.CouponsCrees));
            codes.Verify(c => c.ConsommerAsync(9, 1100, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Parrain_en_essai_sans_facture_la_reduction_reste_en_attente()
        {
            var (service, codes, stripe) = Service(15, annuel: true, abonnementCourant: null);

            Assert.False(await service.PoserReductionsDuParrainAsync(9));

            Assert.Empty(stripe.CouponsCrees);
            codes.Verify(c => c.ConsommerAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData(false, 0, 100)]
        [InlineData(true, 9900, 1100)]   // Famille : 1 089 € / 99 €
        [InlineData(true, 3990, 1100)]   // Solo : 438,90 € / 39,90 €
        [InlineData(true, 0, 0)]
        public void Le_plafond_en_points_suit_la_facture(bool annuel, long mensuel, int attendu)
        {
            var facture = mensuel == 3990 ? 43890 : FamilleAnnuel;
            Assert.Equal(attendu, CodesPromoService.PlafondEnPoints(new CodesPromoService.RythmeParrain(annuel, mensuel, facture)));
        }

        [Theory]
        [InlineData(15, 9900, 1485)]
        [InlineData(105, 9900, 10395)]
        [InlineData(15, 3990, 599)]      // 5,985 € arrondi au centime supérieur
        public void Le_montant_est_le_pourcentage_du_prix_mensuel(int points, long mensuel, long attendu) =>
            Assert.Equal(attendu, CodesPromoService.MontantEnCentimes(points, mensuel));

        [Fact]
        public void Le_coupon_annuel_se_relit_en_points()
        {
            var abonnement = new Subscription
            {
                Discounts = [new Discount { Id = "di_2", Source = new DiscountSource { CouponId = "mimia-parrain-an-105-9900" } }],
            };
            Assert.Equal(105, CodesPromoService.PourcentageParrainPose(abonnement));
        }

        [Fact]
        public void Le_courriel_parle_en_euros_au_parrain_annuel_et_en_pourcent_au_mensuel()
        {
            var annuel = new CodesPromoService.RythmeParrain(true, FamilleMensuel, FamilleAnnuel);

            Assert.Equal(("14,85 €", "103,95 €"), CodesPromoService.TextesReduction(15, 105, annuel));
            Assert.Equal(("15 %", "105 % (100 % sur votre prochaine facture, le reste sur les suivantes)"),
                CodesPromoService.TextesReduction(15, 105, CodesPromoService.RythmeParrain.Mensuel));
            Assert.Equal(("15 %", "15 %"), CodesPromoService.TextesReduction(15, 15, null));

            var (_, totale) = CodesPromoService.TextesReduction(15, 1200, annuel);
            Assert.StartsWith("1 188,00 € (1 089,00 € sur votre prochaine facture", totale);
        }
    }
}
