using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Stripe;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// PARRAIN ANNUEL v3 (Min's 4751) — DESCENTE DE GAMME + CHANGEMENT DE RYTHME (Duo mensuel → Solo annuel). Ce chemin
    /// passe par le calendrier Stripe : la nouvelle phase (1re facture annuelle) doit recevoir des EUROS (15 points × 39,90 €
    /// = 5,99 €), jamais le coupon en %. Aussi : points au-delà du plafond / coupon retiré → remis EN ATTENTE (chemin
    /// immédiat), et le vrai dépôt `RendreAsync` (base en mémoire). Stripe est simulé, aucune écriture en base réelle.
    /// </summary>
    public class ParrainDescenteTests
    {
        private const string Sub = "sub_parrain";
        private const string Calendrier = "sub_sched_1";

        private sealed class FauxStripe : HttpMessageHandler
        {
            public string Intervalle = "month";
            public string Formule = "duo";
            public int PrixMensuel = 6990;
            public readonly List<string> CouponsPoses = [];
            public readonly List<string> CouponsCrees = [];
            public readonly List<string> MisesAJour = [];
            public readonly List<string> Calendriers = [];
            public bool RefuserMiseAJour;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
            {
                var chemin = requete.RequestUri!.AbsolutePath;
                var corps = requete.Content is null ? string.Empty : WebUtility.UrlDecode(await requete.Content.ReadAsStringAsync(ct));

                if (chemin == $"/v1/subscriptions/{Sub}" && requete.Method == HttpMethod.Get) return Json(Abonnement());
                if (chemin == $"/v1/subscriptions/{Sub}" && RefuserMiseAJour)
                    return new HttpResponseMessage(HttpStatusCode.BadRequest)
                    {
                        Content = new StringContent("{\"error\":{\"type\":\"invalid_request_error\",\"message\":\"refus\"}}", Encoding.UTF8, "application/json"),
                    };
                if (chemin == $"/v1/subscriptions/{Sub}") { MisesAJour.Add(corps); return Json(Abonnement()); }
                if (chemin == "/v1/subscription_schedules") return Json(LeCalendrier());
                if (chemin == $"/v1/subscription_schedules/{Calendrier}") { Calendriers.Add(corps); return Json(LeCalendrier()); }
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
                    {"id":"{{{Sub}}}","object":"subscription","schedule":null,"discounts":[{{{remises}}}],
                     "items":{"object":"list","data":[{"id":"si_1","object":"subscription_item","quantity":1,
                       "price":{"id":"price_{{{Formule}}}_{{{Intervalle}}}","object":"price","unit_amount":{{{PrixMensuel}}},
                                "recurring":{"interval":"{{{Intervalle}}}","interval_count":1} } } ] } }
                    """;
            }

            // Calendrier créé depuis l'abonnement : la phase en cours reprend ses remises (références `di_…`).
            private string LeCalendrier()
            {
                var remises = string.Join(",", CouponsPoses.Select((_, i) =>
                    $"{{\"coupon\":null,\"discount\":\"di_{i + 1}\",\"promotion_code\":null}}"));
                return $$$"""
                    {"id":"{{{Calendrier}}}","object":"subscription_schedule","phases":[
                      {"start_date":1764979200,"end_date":1767657600,"discounts":[{{{remises}}}],
                       "items":[{"price":"price_{{{Formule}}}_{{{Intervalle}}}","quantity":1}] } ] }
                    """;
            }

            private static HttpResponseMessage Json(string json) =>
                new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }

        private static (CaisseStripeService Caisse, FauxStripe Stripe, Mock<ICodesPromoRepository> Codes)
            Caisse(string offreActuelle, string periodiciteActuelle, int prixMensuelSolo = 3990)
        {
            var stripe = new FauxStripe
            {
                Intervalle = periodiciteActuelle == PeriodiciteAbonnement.Annuel ? "year" : "month",
                Formule = offreActuelle.ToLowerInvariant(),
            };
            StripeClient Client() => new("sk_test_faux", httpClient: new SystemNetHttpClient(new HttpClient(stripe)));

            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.AbonnementStripeCourantAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(Sub);
            abonnements.Setup(a => a.GetOffresAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
            [
                new OffreTarif
                {
                    Code = "SOLO", PrixMensuelCentimes = prixMensuelSolo, PrixAnnuelCentimes = 43890,
                    StripePrixMensuelId = "price_solo_month", StripePrixAnnuelId = "price_solo_year",
                },
                new OffreTarif
                {
                    Code = "DUO", PrixMensuelCentimes = 6990, PrixAnnuelCentimes = 76890,
                    StripePrixMensuelId = "price_duo_month", StripePrixAnnuelId = "price_duo_year",
                },
            ]);
            abonnements.Setup(a => a.GetEtatQuotaAsync(9, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new EtatQuota { OffreCode = offreActuelle, Periodicite = periodiciteActuelle });
            abonnements.Setup(a => a.PlanifierChangementAsync(9, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new EtatQuota { OffreCode = offreActuelle });
            abonnements.Setup(a => a.ChangerDeFormuleAsync(9, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new EtatQuota { OffreCode = "X" });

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
        public async Task Duo_mensuel_vers_Solo_annuel_la_phase_annuelle_recoit_5_99_euros_jamais_un_pourcentage()
        {
            var (caisse, stripe, codes) = Caisse("DUO", PeriodiciteAbonnement.Mensuel);
            stripe.CouponsPoses.Add("mimia-parrain-15");

            Assert.NotNull(await caisse.ChangerDeFormuleAsync(9, "SOLO", PeriodiciteAbonnement.Annuel));

            var coupon = Assert.Single(stripe.CouponsCrees);
            Assert.Contains("id=mimia-parrain-an-15-3990", coupon);
            Assert.Contains("amount_off=599", coupon);
            Assert.Contains("currency=eur", coupon);
            Assert.Contains("duration=once", coupon);
            Assert.DoesNotContain("percent_off", coupon);

            // Calendrier, pas de mise à jour immédiate de l'abonnement.
            Assert.Empty(stripe.MisesAJour);
            var cal = Assert.Single(stripe.Calendriers);
            Assert.Contains("phases[1][items][0][price]=price_solo_year", cal);
            Assert.Contains("phases[1][discounts][0][coupon]=mimia-parrain-an-15-3990", cal);
            Assert.DoesNotContain("phases[1][discounts][0][discount]=di_1", cal);   // le % ne passe pas à l'annuel
            Assert.DoesNotContain("phases[1][discounts][1]", cal);
            // La phase en cours (Duo mensuel) garde son coupon en % pour ses propres factures.
            Assert.Contains("phases[0][items][0][price]=price_duo_month", cal);
            Assert.Contains("phases[0][discounts][0][discount]=di_1", cal);

            codes.Verify(c => c.ConsommerAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            codes.Verify(c => c.RendreAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Duo_mensuel_vers_Solo_annuel_les_autres_codes_promo_sont_gardes_sur_les_deux_phases()
        {
            var (caisse, stripe, _) = Caisse("DUO", PeriodiciteAbonnement.Mensuel);
            stripe.CouponsPoses.Add("mimia-promo-3-10-once");
            stripe.CouponsPoses.Add("mimia-parrain-15");

            await caisse.ChangerDeFormuleAsync(9, "SOLO", PeriodiciteAbonnement.Annuel);

            var cal = Assert.Single(stripe.Calendriers);
            Assert.Contains("phases[0][discounts][0][discount]=di_1", cal);
            Assert.Contains("phases[0][discounts][1][discount]=di_2", cal);
            Assert.Contains("phases[1][discounts][0][discount]=di_1", cal);                        // code promo gardé
            Assert.Contains("phases[1][discounts][1][coupon]=mimia-parrain-an-15-3990", cal);       // parrain en euros
            Assert.DoesNotContain("phases[1][discounts][1][discount]=di_2", cal);
            Assert.DoesNotContain("phases[1][discounts][2]", cal);
        }

        [Fact]
        public async Task Duo_mensuel_vers_Solo_mensuel_inchange_aucune_remise_touchee()
        {
            var (caisse, stripe, _) = Caisse("DUO", PeriodiciteAbonnement.Mensuel);
            stripe.CouponsPoses.Add("mimia-parrain-15");

            await caisse.ChangerDeFormuleAsync(9, "SOLO", PeriodiciteAbonnement.Mensuel);

            Assert.Empty(stripe.CouponsCrees);
            Assert.Empty(stripe.MisesAJour);
            var cal = Assert.Single(stripe.Calendriers);
            Assert.Contains("phases[1][items][0][price]=price_solo_month", cal);
            Assert.DoesNotContain("discounts", cal);   // comme avant la v3 : le calendrier n'écrit aucune remise
        }

        [Fact]
        public async Task Descente_sans_coupon_de_parrain_aucune_remise_touchee()
        {
            var (caisse, stripe, _) = Caisse("DUO", PeriodiciteAbonnement.Mensuel);
            stripe.CouponsPoses.Add("mimia-promo-3-10-once");

            await caisse.ChangerDeFormuleAsync(9, "SOLO", PeriodiciteAbonnement.Annuel);

            Assert.Empty(stripe.CouponsCrees);
            var cal = Assert.Single(stripe.Calendriers);
            Assert.DoesNotContain("discounts", cal);
        }

        [Fact]
        public async Task Duo_annuel_vers_Solo_mensuel_le_coupon_en_euros_redevient_un_pourcentage_sur_la_nouvelle_phase()
        {
            var (caisse, stripe, codes) = Caisse("DUO", PeriodiciteAbonnement.Annuel);
            stripe.CouponsPoses.Add("mimia-parrain-an-120-6990");

            await caisse.ChangerDeFormuleAsync(9, "SOLO", PeriodiciteAbonnement.Mensuel);

            var coupon = Assert.Single(stripe.CouponsCrees);
            Assert.Contains("percent_off=100", coupon);
            var cal = Assert.Single(stripe.Calendriers);
            Assert.Contains("phases[1][discounts][0][coupon]=mimia-parrain-100", cal);
            // Descente annulable : les 20 points au-delà de 100 ne sont PAS remis en attente ici (sinon comptés deux fois).
            codes.Verify(c => c.RendreAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Chemin_immediat_retour_au_mois_les_points_au_dela_de_100_sont_remis_en_attente()
        {
            // Solo annuel → Duo mensuel = montée : mise à jour immédiate.
            var (caisse, stripe, codes) = Caisse("SOLO", PeriodiciteAbonnement.Annuel);
            stripe.CouponsPoses.Add("mimia-parrain-an-120-3990");

            await caisse.ChangerDeFormuleAsync(9, "DUO", PeriodiciteAbonnement.Mensuel);

            var maj = Assert.Single(stripe.MisesAJour);
            Assert.Contains("discounts[0][coupon]=mimia-parrain-100", maj);
            codes.Verify(c => c.RendreAsync(9, 20, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Chemin_immediat_coupon_retire_faute_de_prix_les_points_sont_remis_en_attente()
        {
            // Solo mensuel → Solo annuel (même formule = pas une descente), prix mensuel de Solo introuvable (0).
            var (caisse, stripe, codes) = Caisse("SOLO", PeriodiciteAbonnement.Mensuel, prixMensuelSolo: 0);
            stripe.CouponsPoses.Add("mimia-parrain-15");

            await caisse.ChangerDeFormuleAsync(9, "SOLO", PeriodiciteAbonnement.Annuel);

            var maj = Assert.Single(stripe.MisesAJour);
            Assert.DoesNotContain("mimia-parrain", maj);
            codes.Verify(c => c.RendreAsync(9, 15, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Chemin_immediat_mise_a_jour_refusee_par_Stripe_aucun_point_rendu()
        {
            var (caisse, stripe, codes) = Caisse("SOLO", PeriodiciteAbonnement.Annuel);
            stripe.CouponsPoses.Add("mimia-parrain-an-120-3990");
            stripe.RefuserMiseAJour = true;

            await Assert.ThrowsAnyAsync<StripeException>(() => caisse.ChangerDeFormuleAsync(9, "DUO", PeriodiciteAbonnement.Mensuel));
            codes.Verify(c => c.RendreAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Depot_RendreAsync_remet_les_points_les_plus_recents_d_abord_sans_depasser_l_origine()
        {
            var fabrique = ContexteEnMemoire.Fabrique();
            var t0 = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            using (var ctx = fabrique())
            {
                ctx.Parrainages.AddRange(
                    new Parrainage { Id = 1, ParrainId = 9, FilleulId = 1, PourcentageParrain = 15, ReductionRestante = 0, DateRecompense = t0 },
                    new Parrainage { Id = 2, ParrainId = 9, FilleulId = 2, PourcentageParrain = 15, ReductionRestante = 5, DateRecompense = t0.AddDays(1) },
                    new Parrainage { Id = 3, ParrainId = 7, FilleulId = 3, PourcentageParrain = 15, ReductionRestante = 0, DateRecompense = t0.AddDays(2) });
                await ctx.SaveChangesAsync();
            }

            int sansPlace;
            using (var ctx = fabrique()) sansPlace = await new CodesPromoRepository(ctx).RendreAsync(9, 20);

            using (var ctx = fabrique())
            {
                Assert.Equal(0, sansPlace);
                Assert.Equal(15, ctx.Parrainages.Single(p => p.Id == 2).ReductionRestante);   // le plus récent rempli d'abord (+10)
                Assert.Equal(10, ctx.Parrainages.Single(p => p.Id == 1).ReductionRestante);   // puis le plus ancien (+10)
                Assert.Equal(0, ctx.Parrainages.Single(p => p.Id == 3).ReductionRestante);    // autre parrain : intact
            }

            using (var ctx = fabrique()) sansPlace = await new CodesPromoRepository(ctx).RendreAsync(9, 50);
            Assert.Equal(45, sansPlace);   // seulement 5 de place restante : le reste est signalé, jamais inventé
        }
    }
}
