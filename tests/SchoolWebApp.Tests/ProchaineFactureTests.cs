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
    /// Le prochain prélèvement dans « Mon forfait » (Camara, 07/12/2026). Cas réel : la famille Graa, montée de Starter
    /// à Duo le 7/12 — 66,82 € de complément, 19,02 € de Starter non utilisé, 69,90 € de Duo : 117,70 € le 6/01.
    /// </summary>
    public class ProchaineFactureTests
    {
        private sealed class FauxStripe : HttpMessageHandler
        {
            public string? Corps;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
            {
                if (requete.RequestUri!.AbsolutePath != "/v1/invoices/create_preview")
                    throw new InvalidOperationException($"Appel Stripe inattendu : {requete.RequestUri}");
                Corps = WebUtility.UrlDecode(await requete.Content!.ReadAsStringAsync(ct));

                const string json = """
                    {"object":"invoice","amount_due":11770,"total":11770,"starting_balance":0,
                     "period_end":1799222400,"next_payment_attempt":1799222400,"total_discount_amounts":[],
                     "lines":{"object":"list","data":[
                       {"object":"line_item","amount":6682,"period":{"start":1796601600,"end":1799193600},
                        "parent":{"type":"subscription_item_details","subscription_item_details":{"proration":true}},
                        "pricing":{"type":"price_details","price_details":{"price":"price_duo","product":"prod_duo"}}},
                       {"object":"line_item","amount":-1902,"period":{"start":1796601600,"end":1799193600},
                        "parent":{"type":"subscription_item_details","subscription_item_details":{"proration":true}},
                        "pricing":{"type":"price_details","price_details":{"price":"price_starter","product":"prod_starter"}}},
                       {"object":"line_item","amount":6990,"period":{"start":1799193600,"end":1801872000},
                        "parent":{"type":"subscription_item_details","subscription_item_details":{"proration":false}},
                        "pricing":{"type":"price_details","price_details":{"price":"price_duo","product":"prod_duo"}}}
                     ]}}
                    """;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
        }

        private static (CaisseStripeService, FauxStripe) Caisse(string? abonnement = "sub_graa")
        {
            var stripe = new FauxStripe();
            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.AbonnementStripeCourantAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(abonnement);
            abonnements.Setup(a => a.GetOffresAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
            [
                new OffreTarif { Code = "STARTER", Libelle = "Starter", StripePrixMensuelId = "price_starter" },
                new OffreTarif { Code = "DUO", Libelle = "Duo", StripePrixMensuelId = "price_duo" },
            ]);

            var caisse = new CaisseStripeService(
                abonnements.Object, Mock.Of<IParentRepository>(), Mock.Of<ICreditsFichesRepository>(),
                Options.Create(new OptionsStripe { CleSecrete = "sk_test_faux" }), Mock.Of<ITelegramService>(),
                NullLogger<CaisseStripeService>.Instance)
            {
                FabriqueClient = () => new StripeClient("sk_test_faux", httpClient: new SystemNetHttpClient(new HttpClient(stripe))),
            };
            return (caisse, stripe);
        }

        [Fact]
        public async Task La_montee_de_gamme_des_Graa_se_lit_ligne_par_ligne()
        {
            var (caisse, stripe) = Caisse();

            var facture = await caisse.ProchaineFactureAsync(9);

            Assert.NotNull(facture);
            Assert.Contains("subscription=sub_graa", stripe.Corps);
            Assert.Equal(11770, facture!.MontantCentimes);
            Assert.Collection(facture.Lignes,
                l => { Assert.Equal("complement", l.Nature); Assert.Equal("Duo", l.Formule); Assert.Equal(6682, l.MontantCentimes); },
                l => { Assert.Equal("deduction", l.Nature); Assert.Equal("Starter", l.Formule); Assert.Equal(-1902, l.MontantCentimes); },
                l => { Assert.Equal("formule", l.Nature); Assert.Equal("Duo", l.Formule); Assert.Equal(6990, l.MontantCentimes); });
        }

        [Fact]
        public async Task Sans_abonnement_Stripe_rien_n_est_demande()
        {
            var (caisse, stripe) = Caisse(abonnement: null);

            Assert.Null(await caisse.ProchaineFactureAsync(9));
            Assert.Null(stripe.Corps);
        }
    }
}
