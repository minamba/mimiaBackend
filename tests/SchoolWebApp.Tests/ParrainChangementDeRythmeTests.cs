using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Stripe;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// CONTRÔLE ISMAIL (06/12/2026) — « Passer à l'année » avec un coupon de parrain en % déjà posé : la facture annuelle
    /// reçoit des EUROS (15 points × 99 € = 14,85 €), jamais un pourcentage (15 % × 1 089 € = 163,35 €, interdit par
    /// la décision 4716). Le chemin testé est le vrai : CaisseStripeService.ChangerDeFormuleAsync. Stripe est simulé.
    /// </summary>
    public class ParrainChangementDeRythmeTests
    {
        private const string Sub = "sub_parrain";

        private sealed class FauxStripe : HttpMessageHandler
        {
            public string Intervalle = "month";
            public readonly List<string> CouponsPoses = [];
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
                var remises = string.Join(",", CouponsPoses.Select((c, i) =>
                    $"{{\"id\":\"di_{i + 1}\",\"object\":\"discount\",\"source\":{{\"type\":\"coupon\",\"coupon\":\"{c}\"}}}}"));
                return $$$"""
                    {"id":"{{{Sub}}}","object":"subscription","discounts":[{{{remises}}}],
                     "items":{"object":"list","data":[{"id":"si_1","object":"subscription_item","quantity":1,
                       "price":{"id":"price_famille_{{{Intervalle}}}","object":"price","unit_amount":9900,
                                "recurring":{"interval":"{{{Intervalle}}}","interval_count":1} } } ] } }
                    """;
            }

            private static HttpResponseMessage Json(string json) =>
                new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }

        private static (CaisseStripeService Caisse, FauxStripe Stripe, Mock<ICodesPromoRepository> Codes)
            Caisse(string periodiciteActuelle, int prixMensuelFamille = 9900)
        {
            var stripe = new FauxStripe { Intervalle = periodiciteActuelle == PeriodiciteAbonnement.Annuel ? "year" : "month" };
            StripeClient Client() => new("sk_test_faux", httpClient: new SystemNetHttpClient(new HttpClient(stripe)));

            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.AbonnementStripeCourantAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(Sub);
            abonnements.Setup(a => a.GetOffresAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
            [
                new OffreTarif
                {
                    Code = "FAMILLE", PrixMensuelCentimes = prixMensuelFamille, PrixAnnuelCentimes = prixMensuelFamille * 11,
                    StripePrixMensuelId = "price_famille_month", StripePrixAnnuelId = "price_famille_year",
                },
            ]);
            abonnements.Setup(a => a.GetEtatQuotaAsync(9, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new EtatQuota { OffreCode = "FAMILLE", Periodicite = periodiciteActuelle });
            abonnements.Setup(a => a.ChangerDeFormuleAsync(9, "FAMILLE", It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new EtatQuota { OffreCode = "FAMILLE" });

            var codesRepo = new Mock<ICodesPromoRepository>();
            var options = Options.Create(new OptionsStripe { CleSecrete = "sk_test_faux" });

            var codes = new CodesPromoService(
                codesRepo.Object, new Mock<IReglageRepository>().Object, abonnements.Object, new Mock<IParentRepository>().Object,
                options, NullLogger<CodesPromoService>.Instance) { FabriqueClient = Client };

            var caisse = new CaisseStripeService(
                abonnements.Object, new Mock<IParentRepository>().Object, new Mock<ICreditsFichesRepository>().Object,
                options, new Mock<ITelegramService>().Object, NullLogger<CaisseStripeService>.Instance, codes)
            { FabriqueClient = Client };

            return (caisse, stripe, codesRepo);
        }

        [Fact]
        public async Task Passage_a_l_annee_le_coupon_15_pourcent_devient_14_85_euros_dans_la_meme_mise_a_jour()
        {
            var (caisse, stripe, codes) = Caisse(PeriodiciteAbonnement.Mensuel);
            stripe.CouponsPoses.Add("mimia-parrain-15");

            Assert.NotNull(await caisse.ChangerDeFormuleAsync(9, "FAMILLE", PeriodiciteAbonnement.Annuel));

            var coupon = Assert.Single(stripe.CouponsCrees);
            Assert.Contains("id=mimia-parrain-an-15-9900", coupon);
            Assert.Contains("amount_off=1485", coupon);
            Assert.Contains("currency=eur", coupon);
            Assert.Contains("duration=once", coupon);
            Assert.DoesNotContain("percent_off", coupon);

            // UNE seule mise à jour : le tarif annuel ET le coupon en euros arrivent ensemble chez Stripe, avant la
            // facture immédiate du changement d'intervalle. Le coupon en % (di_1) n'y est plus.
            var maj = Assert.Single(stripe.MisesAJour);
            Assert.Contains("items[0][price]=price_famille_year", maj);
            Assert.Contains("discounts[0][coupon]=mimia-parrain-an-15-9900", maj);
            Assert.DoesNotContain("di_1", maj);
            Assert.DoesNotContain("discounts[0][coupon]=mimia-parrain-15&", maj + "&");

            // Les points étaient déjà consommés au moment de la pose : rien n'est re-consommé.
            codes.Verify(c => c.ConsommerAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Passage_a_l_annee_100_pourcent_devient_99_euros_jamais_l_annee_offerte()
        {
            var (caisse, stripe, _) = Caisse(PeriodiciteAbonnement.Mensuel);
            stripe.CouponsPoses.Add("mimia-parrain-100");

            await caisse.ChangerDeFormuleAsync(9, "FAMILLE", PeriodiciteAbonnement.Annuel);

            var coupon = Assert.Single(stripe.CouponsCrees);
            Assert.Contains("amount_off=9900", coupon);
            Assert.DoesNotContain("percent_off", coupon);
        }

        [Fact]
        public async Task La_difference_est_facturee_tout_de_suite_et_une_carte_refusee_ne_change_rien()
        {
            // Camara, 07/12/2026 : la famille Graa avait Duo sans avoir payé le complément, reporté au mois suivant.
            var (caisse, stripe, _) = Caisse(PeriodiciteAbonnement.Mensuel);

            await caisse.ChangerDeFormuleAsync(9, "FAMILLE", PeriodiciteAbonnement.Annuel);

            var miseAJour = Assert.Single(stripe.MisesAJour);
            Assert.Contains("proration_behavior=always_invoice", miseAJour);
            Assert.Contains("payment_behavior=error_if_incomplete", miseAJour);
        }

        [Fact]
        public async Task Les_autres_codes_promo_sont_gardes()
        {
            var (caisse, stripe, _) = Caisse(PeriodiciteAbonnement.Mensuel);
            stripe.CouponsPoses.Add("mimia-promo-3-10-once");
            stripe.CouponsPoses.Add("mimia-parrain-15");

            await caisse.ChangerDeFormuleAsync(9, "FAMILLE", PeriodiciteAbonnement.Annuel);

            var maj = Assert.Single(stripe.MisesAJour);
            Assert.Contains("discounts[0][discount]=di_1", maj);                       // le code promo reste
            Assert.Contains("discounts[1][coupon]=mimia-parrain-an-15-9900", maj);     // le parrain passe en euros
            Assert.DoesNotContain("di_2", maj);
        }

        [Fact]
        public async Task Sans_coupon_de_parrain_les_remises_ne_sont_pas_touchees()
        {
            var (caisse, stripe, _) = Caisse(PeriodiciteAbonnement.Mensuel);
            stripe.CouponsPoses.Add("mimia-promo-3-10-once");

            await caisse.ChangerDeFormuleAsync(9, "FAMILLE", PeriodiciteAbonnement.Annuel);

            Assert.Empty(stripe.CouponsCrees);
            var maj = Assert.Single(stripe.MisesAJour);
            Assert.Contains("items[0][price]=price_famille_year", maj);
            Assert.DoesNotContain("discounts", maj);
        }

        [Fact]
        public async Task Retour_au_mois_le_coupon_en_euros_redevient_un_pourcentage()
        {
            var (caisse, stripe, _) = Caisse(PeriodiciteAbonnement.Annuel);
            stripe.CouponsPoses.Add("mimia-parrain-an-15-9900");

            await caisse.ChangerDeFormuleAsync(9, "FAMILLE", PeriodiciteAbonnement.Mensuel);

            var coupon = Assert.Single(stripe.CouponsCrees);
            Assert.Contains("id=mimia-parrain-15", coupon);
            Assert.Contains("percent_off=15", coupon);
            var maj = Assert.Single(stripe.MisesAJour);
            Assert.Contains("items[0][price]=price_famille_month", maj);
            Assert.Contains("discounts[0][coupon]=mimia-parrain-15", maj);
        }

        [Fact]
        public async Task Passage_a_l_annee_prix_introuvable_le_pourcentage_est_retire_jamais_pose_sur_l_annuel()
        {
            var (caisse, stripe, _) = Caisse(PeriodiciteAbonnement.Mensuel, prixMensuelFamille: 0);
            stripe.CouponsPoses.Add("mimia-parrain-15");

            await caisse.ChangerDeFormuleAsync(9, "FAMILLE", PeriodiciteAbonnement.Annuel);

            Assert.Empty(stripe.CouponsCrees);
            var maj = Assert.Single(stripe.MisesAJour);
            Assert.DoesNotContain("mimia-parrain", maj);
            Assert.DoesNotContain("di_1", maj);
            Assert.Contains("discounts", maj); // liste vide envoyée : la remise en % est retirée
        }

        /// <summary>🟡 d'Ismail : parrain annuel dont le prix mensuel est introuvable → rien posé, réduction en attente.</summary>
        [Fact]
        public async Task Parrain_annuel_prix_mensuel_introuvable_la_reduction_reste_en_attente()
        {
            var stripe = new FauxStripe { Intervalle = "year" };
            var codes = new Mock<ICodesPromoRepository>();
            codes.Setup(c => c.ReductionsEnAttenteAsync(9, It.IsAny<CancellationToken>()))
                .ReturnsAsync([new ParrainageInfo(1, 9, 5, 10, 15, 15, DateTime.UtcNow)]);
            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.AbonnementStripeCourantAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(Sub);
            abonnements.Setup(a => a.GetOffresAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);   // aucune offre
            var service = new CodesPromoService(
                codes.Object, new Mock<IReglageRepository>().Object, abonnements.Object, new Mock<IParentRepository>().Object,
                Options.Create(new OptionsStripe { CleSecrete = "sk_test_faux" }), NullLogger<CodesPromoService>.Instance)
            {
                FabriqueClient = () => new StripeClient("sk_test_faux", httpClient: new SystemNetHttpClient(new HttpClient(stripe))),
            };

            Assert.False(await service.PoserReductionsDuParrainAsync(9));

            Assert.Empty(stripe.CouponsCrees);
            Assert.Empty(stripe.MisesAJour);
            codes.Verify(c => c.ConsommerAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
