using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LE CODE PROMO DANS LES MAILS ADMIN (Min's, 05/12/2026, tâche Mins 0447) : un template qui emploie {{code_promo}},
    /// {{remise}}, {{duree_remise}} ou {{validite_code}} se remplit avec le code saisi, LU chez Stripe (lecture seule) ;
    /// code absent, inconnu, désactivé, expiré ou épuisé = envoi refusé. Cas figés : percent_off, amount_off, once,
    /// repeating, forever, expiré, inactif, inconnu, sans date. Aucun Stripe réel, aucune base, aucun envoi réel.
    /// </summary>
    public class CodePromoMailTests
    {
        private static readonly DateTime Maintenant = new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);

        /// <summary>31/12/2026 23:59:59 à Paris (UTC+1) = 22:59:59 UTC.</summary>
        private static readonly DateTime FinDecembre = new(2026, 12, 31, 22, 59, 59, DateTimeKind.Utc);

        private static CodePromoStripe Code(
            string code = "NOEL20", bool actif = true, DateTime? expire = null, decimal? pourcent = 20m, long? montant = null,
            string duree = "once", long? mois = null, bool valide = true, DateTime? couponJusqua = null,
            long? maximum = null, long utilisations = 0) =>
            new(code, actif, expire, pourcent, montant, montant is null ? null : "eur", duree, mois, valide, couponJusqua, maximum, utilisations);

        private static Dictionary<string, ValeurVariable> Ok(CodePromoStripe lu, string saisi = "noel20")
        {
            var (variables, refus) = CodePromoMail.Variables(saisi, lu, Maintenant);
            Assert.Null(refus);
            return Assert.IsType<Dictionary<string, ValeurVariable>>(variables);
        }

        private static string Refus(CodePromoStripe? lu, string saisi = "noel20")
        {
            var (variables, refus) = CodePromoMail.Variables(saisi, lu, Maintenant);
            Assert.Null(variables);
            return Assert.IsType<string>(refus);
        }

        // ------------------------------------------------------------------ cas figés (fonction pure)

        [Fact]
        public void Pourcentage_une_fois_avec_date_de_fin()
        {
            var v = Ok(Code(expire: FinDecembre));
            Assert.Equal("NOEL20", v["code_promo"].Texte); // le nom exact chez Stripe, pas la saisie
            Assert.Equal("20 %", v["remise"].Texte);
            Assert.Equal("sur le premier mois", v["duree_remise"].Texte);
            Assert.Equal(", valable jusqu’au 31 décembre 2026 inclus", v["validite_code"].Texte);
        }

        [Fact]
        public void Montant_fixe_pendant_N_mois()
        {
            var v = Ok(Code(pourcent: null, montant: 1000, duree: "repeating", mois: 3));
            Assert.Equal("10 €", v["remise"].Texte);
            Assert.Equal("pendant 3 mois", v["duree_remise"].Texte);

            Assert.Equal("7,50 €", Ok(Code(pourcent: null, montant: 750))["remise"].Texte);
            Assert.Equal("12,5 %", Ok(Code(pourcent: 12.5m))["remise"].Texte);
        }

        [Fact]
        public void Pour_toujours_et_sans_date_la_validite_est_vide()
        {
            var v = Ok(Code(duree: "forever"));
            Assert.Equal("sur toute la durée de l’abonnement", v["duree_remise"].Texte);
            Assert.Equal(string.Empty, v["validite_code"].Texte);
        }

        /// <summary>
        /// Cas figés des maquettes A/B de Slimane, qui écrivent « {{duree_remise}} {{validite_code}} » : la virgule de
        /// {{validite_code}} se colle au mot d'avant ; sans date, ni espace ni virgule ne traînent. Texte ET maquette HTML.
        /// </summary>
        [Theory]
        [InlineData(true, " sur le premier mois, valable jusqu’au 31 décembre 2026 inclus.")]
        [InlineData(false, " sur le premier mois.")]
        public void Duree_puis_validite_comme_dans_les_maquettes(bool avecDate, string suite)
        {
            var v = Ok(avecDate ? Code(expire: FinDecembre) : Code());
            var attendu = v["remise"].Texte + suite; // « 20 % » porte une espace insécable
            var diffusion = Construire(TexteAvecCode).Diffusion;
            const string Phrase = "{{remise}} {{duree_remise}} {{validite_code}}.";

            Assert.Equal(attendu, diffusion.RemplacerVariables(Phrase, v));
            Assert.Contains("<p>" + attendu + "</p>",
                WebUtility.HtmlDecode(diffusion.ComposerHtmlComplet("<html><body><p>" + Phrase + "</p></body></html>", v)));
        }

        [Fact]
        public void Code_expire_refuse_avec_sa_date()
        {
            Assert.Equal("Le code promo « NOEL20 » a expiré le 01/12/2026.",
                Refus(Code(expire: new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc))));

            // La limite du COUPON (redeem_by) compte aussi, et la plus proche des deux s'affiche.
            Assert.Contains("a expiré le 04/12/2026", Refus(Code(expire: FinDecembre, couponJusqua: new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Utc))));
            Assert.Equal(", valable jusqu’au 20 décembre 2026 inclus",
                Ok(Code(expire: FinDecembre, couponJusqua: new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc)))["validite_code"].Texte);
        }

        [Fact]
        public void Code_inactif_inconnu_coupon_mort_ou_epuise_refuses()
        {
            Assert.Contains("est désactivé chez Stripe", Refus(Code(actif: false)));
            Assert.Equal("Le code promo « noel20 » n’existe pas chez Stripe.", Refus(null));
            Assert.Contains("n’est plus valable chez Stripe", Refus(Code(valide: false)));
            Assert.Contains("a déjà servi 50 fois sur 50", Refus(Code(maximum: 50, utilisations: 50)));
            Assert.Contains("pas de remise lisible", Refus(Code(pourcent: null)));
            Assert.Contains("pas de durée lisible", Refus(Code(duree: "repeating", mois: null)));
        }

        [Fact]
        public void Dernier_jour_a_l_heure_de_Paris()
        {
            // Fin à minuit pile, heure de Paris (1er janvier 00:00 = 31/12 23:00 UTC) : le dernier jour entier est le 31.
            Assert.Equal("31 décembre 2026", CodePromoMail.DernierJour(new DateTime(2026, 12, 31, 23, 0, 0, DateTimeKind.Utc)));
            // 1er janvier 10:00 à Paris : « 1er ».
            Assert.Equal("1er janvier 2027", CodePromoMail.DernierJour(new DateTime(2027, 1, 1, 9, 0, 0, DateTimeKind.Utc)));
            // Heure d'été (UTC+2) : 30/06 23:30 UTC = 1er juillet 01:30 à Paris.
            Assert.Equal("1er juillet 2027", CodePromoMail.DernierJour(new DateTime(2027, 6, 30, 23, 30, 0, DateTimeKind.Utc)));
        }

        [Fact]
        public void Les_variables_sont_reconnues_avec_ou_sans_espaces()
        {
            Assert.True(CodePromoMail.Emploie(null, "", "Avec le code {{code_promo}}"));
            Assert.True(CodePromoMail.Emploie("Objet {{ remise }}"));
            Assert.True(CodePromoMail.Emploie("{{validite_code}}"));
            Assert.False(CodePromoMail.Emploie("Bonjour {{prenom}}", "{{remise_x}}", null));
        }

        // ------------------------------------------------------------------ le service (Stripe simulé)

        private sealed class StripeFactice(CodePromoStripe? code, Exception? panne = null, bool traine = false) : ICodesPromoStripe
        {
            public List<string> Demandes { get; } = [];

            public async Task<CodePromoStripe?> LireAsync(string saisi, CancellationToken ct = default)
            {
                Demandes.Add(saisi);
                if (panne is not null) throw panne;
                if (traine) await Task.Delay(Timeout.Infinite, ct);
                return code;
            }
        }

        private static CodePromoMailService Service(StripeFactice stripe) =>
            new(stripe, NullLogger<CodePromoMailService>.Instance)
            {
                Maintenant = () => Maintenant,
                DelaiStripe = TimeSpan.FromMilliseconds(200),
            };

        [Fact]
        public async Task Sans_code_saisi_Stripe_n_est_pas_appele()
        {
            var stripe = new StripeFactice(Code());
            var (variables, refus) = await Service(stripe).VariablesAsync("  ");
            Assert.Null(variables);
            Assert.Equal(CodePromoMail.RefusSansCode, refus);
            Assert.Empty(stripe.Demandes);
        }

        [Fact]
        public async Task Le_code_saisi_est_nettoye_avant_Stripe()
        {
            var stripe = new StripeFactice(Code());
            var (variables, _) = await Service(stripe).VariablesAsync("  noel20 ");
            Assert.Equal(["noel20"], stripe.Demandes);
            Assert.Equal("NOEL20", variables!["code_promo"].Texte);
        }

        [Fact]
        public async Task Stripe_en_panne_ou_muet_refuse_sans_envoyer()
        {
            var (v1, r1) = await Service(new StripeFactice(null, new Stripe.StripeException("panne"))).VariablesAsync("NOEL20");
            Assert.Null(v1);
            Assert.Contains("Stripe n’a pas répondu", r1);

            var (v2, r2) = await Service(new StripeFactice(Code(), traine: true)).VariablesAsync("NOEL20");
            Assert.Null(v2);
            Assert.Contains("Stripe n’a pas répondu", r2);
        }

        [Fact]
        public void La_conversion_Stripe_lit_le_coupon_de_la_promotion()
        {
            var lu = CodesPromoStripe.Convertir(new Stripe.PromotionCode
            {
                Code = "NOEL20", Active = true, ExpiresAt = FinDecembre, MaxRedemptions = 100, TimesRedeemed = 3,
                Promotion = new Stripe.PromotionCodePromotion
                {
                    Coupon = new Stripe.Coupon { PercentOff = 20m, Duration = "repeating", DurationInMonths = 2, Valid = true },
                },
            });
            Assert.Equal(Code(expire: FinDecembre, duree: "repeating", mois: 2, maximum: 100, utilisations: 3), lu);

            // Coupon non développé (sans `expand`) : jamais accepté.
            Assert.False(CodesPromoStripe.Convertir(new Stripe.PromotionCode { Code = "X", Active = true }).CouponValide);
        }

        // ------------------------------------------------------------------ bout en bout (contrôleur, sans envoi réel)

        private const int IdModele = 40;

        private const string TexteAvecCode =
            "Bonjour {{prenom}},\n\n**{{remise}}** {{duree_remise}} avec le code **{{code_promo}}** {{validite_code}}.";

        private sealed record Envoi(string Destinataire, string Sujet, IDictionary<string, string> Valeurs);

        private sealed class SessionFactice(List<Envoi> envois) : ISessionEnvoi
        {
            public int Envoyes { get; private set; }

            public int Echecs => 0;

            public Task<bool> EnvoyerAsync(string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                CancellationToken ct = default) =>
                EnvoyerAsync(destinataire, sujet, gabarit, valeurs, null, null, null, ct);

            public Task<bool> EnvoyerAsync(string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                IReadOnlyList<PieceMail>? images, IReadOnlyList<PieceMail>? documents, IReadOnlyDictionary<string, string>? enTetes,
                CancellationToken ct = default)
            {
                lock (envois) envois.Add(new Envoi(destinataire, sujet, new Dictionary<string, string>(valeurs)));
                Envoyes++;
                return Task.FromResult(true);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        private sealed class Banc
        {
            public required ModelesMailController Controleur { get; init; }
            public required DiffusionService Diffusion { get; init; }
            public required List<Envoi> Diffuses { get; init; }
            public List<IDictionary<string, string>> EnvoisParent { get; } = [];
            public required Mock<IServiceEmail> Email { get; init; }
        }

        private static Banc Construire(string texte, string sujet = "Votre code {{code_promo}}")
        {
            var modeles = new Mock<IModeleMailRepository>();
            modeles.Setup(m => m.GetDetailAsync(IdModele, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
            {
                Id = IdModele, Nature = NatureModeleMail.Diffusion, Nom = "Code promo", Sujet = sujet, Titre = "", Texte = texte,
            });
            modeles.Setup(m => m.GetPiecesAsync(IdModele, It.IsAny<CancellationToken>())).ReturnsAsync([]);

            var diffuses = new List<Envoi>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.OuvrirSession()).Returns(() => new SessionFactice(diffuses));
            var depot = new Mock<IEnvoiAutomatiqueRepository>();
            depot.Setup(d => d.GetDestinatairesAsync(ModeDiffusion.Information, It.IsAny<CancellationToken>()))
                .ReturnsAsync([
                    new DestinataireAutomatique(901, "a@exemple.invalid", "Léa"),
                    new DestinataireAutomatique(902, "b@exemple.invalid", "Sacha"),
                ]);
            var services = new ServiceCollection();
            services.AddScoped(_ => depot.Object);
            services.AddSingleton(email.Object);

            var diffusion = new DiffusionService(
                services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                new JetonDesabonnement(
                    new ConfigurationBuilder().AddInMemoryCollection(
                        new Dictionary<string, string?> { ["Courrier:CleDesabonnement"] = "cle-de-test-uniquement-0123456789" }).Build(),
                    Mock.Of<Microsoft.Extensions.Hosting.IHostEnvironment>(h => h.EnvironmentName == "Production"),
                    Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                    NullLogger<JetonDesabonnement>.Instance),
                NullLogger<DiffusionService>.Instance);

            var banc = new Banc
            {
                Controleur = new ModelesMailController(
                    modeles.Object, new ComposeurModeleMail(diffusion), diffusion,
                    Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }), NullLogger<ModelesMailController>.Instance),
                Diffusion = diffusion,
                Diffuses = diffuses,
                Email = email,
            };

            email.Setup(e => e.DiffuserAsync(
                    It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>(),
                    It.IsAny<IReadOnlyList<PieceMail>?>(), It.IsAny<IReadOnlyList<PieceMail>?>(), It.IsAny<IProgress<int>?>(),
                    It.IsAny<CancellationToken>(), It.IsAny<Expediteur?>(), It.IsAny<IReadOnlyList<string>?>(),
                    It.IsAny<IReadOnlyList<string>?>(), It.IsAny<IReadOnlyDictionary<string, string>?>()))
                .Callback((IReadOnlyList<string> _, string sujetEnvoye, string _, IDictionary<string, string> v, IReadOnlyList<PieceMail>? _,
                    IReadOnlyList<PieceMail>? _, IProgress<int>? _, CancellationToken _, Expediteur? _, IReadOnlyList<string>? _,
                    IReadOnlyList<string>? _, IReadOnlyDictionary<string, string>? _) =>
                    banc.EnvoisParent.Add(new Dictionary<string, string>(v) { ["__sujet"] = sujetEnvoye }))
                .ReturnsAsync(new ResultatDiffusion(1, 0));
            email.Setup(e => e.ComposerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>()))
                .ReturnsAsync("<html></html>");

            return banc;
        }

        private static Mock<IBoitesAdminService> Boites()
        {
            var boites = new Mock<IBoitesAdminService>();
            boites.Setup(b => b.ExpediteurAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((new ExpediteurMessage(Mock.Of<IMessagerieService>(), new Expediteur("support@exemple.invalid", "L'équipe Mimia"), "L'équipe Mimia"), null));
            return boites;
        }

        private static Task<IActionResult> EnvoyerAuParent(Banc b, string? code, ICodePromoMail? service)
        {
            var parents = new Mock<IParentRepository>();
            parents.Setup(p => p.GetParentByMailAsync(It.IsAny<string>()))
                .ReturnsAsync(new Parent { Id = 15, Prenom = "Zoé", Mail = "parent@exemple.invalid" });
            return b.Controleur.EnvoyerAUnParent(
                IdModele, new ModelesMailController.EnvoiParentRequest { Destinataire = "parent@exemple.invalid", CodePromo = code },
                b.Email.Object, Mock.Of<IBannissementRepository>(), Boites().Object, Mock.Of<IEnvoiAutomatiqueRepository>(),
                Mock.Of<IJetonDesabonnement>(), parents.Object, Mock.Of<IMailPaiementRefuseService>(), CancellationToken.None,
                depuis: "support", codesPromo: service);
        }

        private static string Message(IActionResult r) =>
            (string)((ObjectResult)r).Value!.GetType().GetProperty("message")!.GetValue(((ObjectResult)r).Value)!;

        [Fact]
        public async Task Envoi_a_un_parent_avec_un_code_valide_part_rempli()
        {
            var b = Construire(TexteAvecCode);
            var r = await EnvoyerAuParent(b, "noel20", Service(new StripeFactice(Code(expire: FinDecembre))));

            Assert.IsType<OkObjectResult>(r);
            var envoi = Assert.Single(b.EnvoisParent);
            Assert.Equal("Votre code NOEL20", envoi["__sujet"]);
            var corps = WebUtility.HtmlDecode(envoi["corpsMessage"]);
            Assert.Contains("<strong>20 %</strong> sur le premier mois avec le code <strong>NOEL20</strong>, valable jusqu’au 31 décembre 2026 inclus.", corps);
            Assert.DoesNotContain("{{", corps);
        }

        [Theory]
        [InlineData(null, "saisissez le code promo")]
        [InlineData("INCONNU", "n’existe pas chez Stripe")]
        public async Task Envoi_a_un_parent_refuse_sans_code_ou_code_inconnu_et_rien_ne_part(string? code, string attendu)
        {
            var b = Construire(TexteAvecCode);
            var r = await EnvoyerAuParent(b, code, Service(new StripeFactice(null)));

            var refus = Assert.IsType<BadRequestObjectResult>(r);
            Assert.Equal("code_promo_refuse", refus.Value!.GetType().GetProperty("code")!.GetValue(refus.Value));
            Assert.Contains(attendu, Message(r));
            Assert.Empty(b.EnvoisParent);
        }

        [Fact]
        public async Task Envoi_a_un_parent_refuse_si_le_service_manque()
        {
            var b = Construire(TexteAvecCode);
            Assert.IsType<BadRequestObjectResult>(await EnvoyerAuParent(b, "NOEL20", null));
            Assert.Empty(b.EnvoisParent);
        }

        [Fact]
        public async Task Un_template_sans_code_promo_ne_demande_rien_a_Stripe()
        {
            var b = Construire("Bonjour {{prenom}}, à bientôt.", "Nouvelles");
            var stripe = new StripeFactice(null);
            Assert.IsType<OkObjectResult>(await EnvoyerAuParent(b, null, Service(stripe)));
            Assert.Single(b.EnvoisParent);
            Assert.Empty(stripe.Demandes);
        }

        [Fact]
        public async Task La_diffusion_porte_le_meme_code_a_chaque_parent()
        {
            var b = Construire(TexteAvecCode);
            var r = await b.Controleur.Diffuser(
                IdModele, CancellationToken.None, codePromo: "NOEL20",
                codesPromo: Service(new StripeFactice(Code(pourcent: null, montant: 1000, duree: "forever"))));
            Assert.IsType<AcceptedResult>(r);

            var limite = DateTime.UtcNow.AddSeconds(30);
            while (b.Diffusion.Etat.EnCours && DateTime.UtcNow < limite) await Task.Delay(20);

            Assert.Equal(2, b.Diffuses.Count);
            foreach (var envoi in b.Diffuses)
            {
                Assert.Equal("Votre code NOEL20", envoi.Sujet);
                var corps = WebUtility.HtmlDecode(envoi.Valeurs["corpsMessage"]);
                Assert.Contains("<strong>10 €</strong> sur toute la durée de l’abonnement avec le code <strong>NOEL20</strong>.", corps);
            }

            Assert.Contains("Léa", WebUtility.HtmlDecode(b.Diffuses[0].Valeurs["corpsMessage"]) + WebUtility.HtmlDecode(b.Diffuses[1].Valeurs["corpsMessage"]));
        }

        [Fact]
        public async Task La_diffusion_refuse_un_code_expire_et_ne_part_pas()
        {
            var b = Construire(TexteAvecCode);
            var r = await b.Controleur.Diffuser(
                IdModele, CancellationToken.None, codePromo: "NOEL20",
                codesPromo: Service(new StripeFactice(Code(expire: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)))));

            Assert.IsType<BadRequestObjectResult>(r);
            Assert.Contains("a expiré le", Message(r));
            Assert.False(b.Diffusion.Etat.EnCours);
            Assert.Empty(b.Diffuses);
        }

        [Fact]
        public async Task L_apercu_montre_les_vraies_valeurs_ou_un_bandeau()
        {
            var b = Construire(TexteAvecCode);

            async Task<string> Apercu(string? code, StripeFactice stripe)
            {
                var r = await b.Controleur.Apercu(
                    IdModele, new ServiceEmail(Options.Create(new OptionsEmail()), NullLogger<ServiceEmail>.Instance),
                    Mock.Of<IEnvoiBilansService>(), Boites().Object, Mock.Of<IParentRepository>(), Mock.Of<IMailPaiementRefuseService>(),
                    CancellationToken.None, codePromo: code, codesPromo: Service(stripe));
                return WebUtility.HtmlDecode(Assert.IsType<ContentResult>(r).Content!);
            }

            var vrai = await Apercu("noel20", new StripeFactice(Code(pourcent: 15m, duree: "repeating", mois: 2)));
            Assert.Contains("15 %", vrai);
            Assert.Contains("pendant 2 mois", vrai);
            Assert.DoesNotContain("Aperçu admin", vrai);

            var sansCode = await Apercu(null, new StripeFactice(null));
            Assert.Contains("BIENVENUE20", sansCode);
            Assert.Contains("Aperçu admin : Code promo : valeurs d’exemple affichées. Ce template affiche un code promo", sansCode);

            var inactif = await Apercu("noel20", new StripeFactice(Code(actif: false)));
            Assert.Contains("est désactivé chez Stripe", inactif);
        }
    }
}
