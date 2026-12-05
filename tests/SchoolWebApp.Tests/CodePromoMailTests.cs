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
    /// LE CODE PROMO DANS LES MAILS ADMIN (Min's, 05/12/2026, tâches Mins 0447 puis 0600) : un template qui emploie
    /// {{code_promo}}, {{remise}}, {{duree_remise}} ou {{validite_code}} se remplit avec le code saisi, LU DANS LA TABLE
    /// CodePromo DE L'APPLI (Admin › Codes promo), jamais chez Stripe. Code absent, inconnu, éteint ou expiré = envoi
    /// refusé ; code réservé à un parent = jamais en diffusion ; parent qui l'a déjà utilisé ou hors portée = écarté.
    /// Cas figés écrits AVANT le code (0600). Aucune base, aucun Stripe, aucun envoi réel.
    /// </summary>
    public class CodePromoMailTests
    {
        private static readonly DateTime Maintenant = new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);

        /// <summary>« Valable jusqu'au 31/12/2026 » saisi dans l'admin = 31/12 23:59:59 à Paris (UTC+1) = 22:59:59 UTC.</summary>
        private static readonly DateTime FinDecembre = new(2026, 12, 31, 22, 59, 59, DateTimeKind.Utc);

        private static CodePromoInfo Code(
            string code = "NOEL20", bool actif = true, DateTime? expire = null, int pourcent = 20,
            string duree = DureeCodePromo.UneFois, int? mois = null, string portee = PorteeCodePromo.Tous,
            List<string>? formules = null, int? parentId = null) => new()
            {
                Id = 7, Code = code, Actif = actif, ExpireLe = expire, Pourcentage = pourcent, Duree = duree, DureeMois = mois,
                Portee = portee, Formules = formules ?? [], ParentId = parentId,
            };

        private static Dictionary<string, ValeurVariable> Ok(CodePromoInfo lu, string saisi = "noel20")
        {
            var (variables, refus) = CodePromoMail.Variables(saisi, lu, Maintenant);
            Assert.Null(refus);
            return Assert.IsType<Dictionary<string, ValeurVariable>>(variables);
        }

        private static string Refus(CodePromoInfo? lu, string saisi = "noel20")
        {
            var (variables, refus) = CodePromoMail.Variables(saisi, lu, Maintenant);
            Assert.Null(variables);
            return Assert.IsType<string>(refus);
        }

        // ------------------------------------------------------------------ cas figés (fonction pure)

        [Fact]
        public void Pourcentage_une_seule_facture_avec_date_de_fin()
        {
            var v = Ok(Code(expire: FinDecembre));
            Assert.Equal("NOEL20", v["code_promo"].Texte); // le code de la table, pas la saisie
            Assert.Equal("20 %", v["remise"].Texte); // espace insécable
            Assert.Equal("sur le premier mois", v["duree_remise"].Texte);
            Assert.Equal(", valable jusqu’au 31 décembre 2026 inclus", v["validite_code"].Texte);
        }

        /// <summary>Les 3 durées de l'appli (« Une seule facture », « Plusieurs mois », « Tant que l'abonnement dure »).</summary>
        [Theory]
        [InlineData(DureeCodePromo.UneFois, null, "sur le premier mois")]
        [InlineData(DureeCodePromo.PlusieursMois, 3, "pendant 3 mois")]
        [InlineData(DureeCodePromo.PlusieursMois, 1, "pendant 1 mois")]
        [InlineData(DureeCodePromo.Toujours, null, "tant que l’abonnement dure")]
        public void Les_durees_reprennent_les_libelles_de_l_appli(string duree, int? mois, string attendu) =>
            Assert.Equal(attendu, Ok(Code(duree: duree, mois: mois))["duree_remise"].Texte);

        [Fact]
        public void Sans_date_la_validite_est_vide()
        {
            Assert.Equal(string.Empty, Ok(Code())["validite_code"].Texte);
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
            var attendu = v["remise"].Texte + suite;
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
                Refus(Code(expire: new DateTime(2026, 12, 1, 22, 59, 59, DateTimeKind.Utc))));
        }

        [Fact]
        public void Code_inconnu_eteint_ou_sans_reduction_refuses()
        {
            Assert.Equal("Le code promo « noel20 » n’existe pas (Admin › Codes promo).", Refus(null));
            Assert.Contains("« NOEL20 » est éteint", Refus(Code(actif: false)));
            Assert.Contains("n’a pas de réduction", Refus(Code(pourcent: 0)));
            Assert.Contains("pas de durée lisible", Refus(Code(duree: DureeCodePromo.PlusieursMois, mois: null)));
        }

        [Fact]
        public void Dernier_jour_a_l_heure_de_Paris()
        {
            Assert.Equal("31 décembre 2026", CodePromoMail.DernierJour(FinDecembre));
            // Fin à minuit pile, heure de Paris (1er janvier 00:00 = 31/12 23:00 UTC) : le dernier jour entier est le 31.
            Assert.Equal("31 décembre 2026", CodePromoMail.DernierJour(new DateTime(2026, 12, 31, 23, 0, 0, DateTimeKind.Utc)));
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

        // ------------------------------------------------------------------ le service (table simulée)

        private sealed class Table
        {
            public Mock<ICodesPromoRepository> Codes { get; } = new();
            public Mock<IAbonnementRepository> Abonnements { get; } = new();
            public List<string> Demandes { get; } = [];

            public Table(CodePromoInfo? code, params int[] dejaUtilisePar)
            {
                Codes.Setup(c => c.TrouverAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .Callback((string s, CancellationToken _) => Demandes.Add(s))
                    .ReturnsAsync(code);
                Codes.Setup(c => c.DejaUtiliseAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((int _, int parent, CancellationToken _) => dejaUtilisePar.Contains(parent));
            }

            /// <summary>Ce parent est abonné (abonnement Stripe en cours) à cette formule.</summary>
            public Table Abonne(int parentId, string formule)
            {
                Abonnements.Setup(a => a.AbonnementStripeCourantAsync(parentId, It.IsAny<CancellationToken>())).ReturnsAsync("sub_" + parentId);
                Abonnements.Setup(a => a.GetEtatQuotaAsync(parentId, It.IsAny<CancellationToken>())).ReturnsAsync(new EtatQuota { OffreCode = formule });
                return this;
            }
        }

        private static CodePromoMailService Service(Table table) =>
            new(table.Codes.Object, table.Abonnements.Object, NullLogger<CodePromoMailService>.Instance)
            {
                Maintenant = () => Maintenant,
            };

        [Fact]
        public async Task Sans_code_saisi_la_table_n_est_pas_lue()
        {
            var table = new Table(Code());
            var (variables, refus, _) = await Service(table).VariablesAsync("  ");
            Assert.Null(variables);
            Assert.Equal(CodePromoMail.RefusSansCode, refus);
            Assert.Empty(table.Demandes);
        }

        [Fact]
        public async Task Le_code_saisi_en_minuscules_est_trouve()
        {
            var table = new Table(Code());
            var (variables, _, lu) = await Service(table).VariablesAsync("  noel20 ");
            Assert.Equal(["noel20"], table.Demandes); // la table ignore casse et espaces (CodesPromoRepository.Normaliser)
            Assert.Equal("NOEL20", variables!["code_promo"].Texte);
            Assert.Equal(7, lu!.Id);
        }

        [Fact]
        public async Task Exclusion_deja_utilise_autre_parent_ou_autre_formule()
        {
            var tous = Service(new Table(Code(), 15));
            Assert.Contains("déjà utilisé", await tous.ExclusionAsync(Code(), 15));
            Assert.Null(await tous.ExclusionAsync(Code(), 16));

            var reserve = Code(portee: PorteeCodePromo.Parent, parentId: 15);
            var service = Service(new Table(reserve));
            Assert.Null(await service.ExclusionAsync(reserve, 15));
            Assert.Contains("réservé à un autre parent", await service.ExclusionAsync(reserve, 16));

            // Formules : un abonné à une AUTRE formule est écarté ; un non-abonné peut encore choisir une formule visée.
            var formules = Code(portee: PorteeCodePromo.Formules, formules: ["MENSUEL"]);
            var table = new Table(formules).Abonne(20, "ANNUEL").Abonne(21, "mensuel");
            Assert.Contains("formule", await Service(table).ExclusionAsync(formules, 20));
            Assert.Null(await Service(table).ExclusionAsync(formules, 21));
            Assert.Null(await Service(table).ExclusionAsync(formules, 22));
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

        private static Banc Construire(string texte, string sujet = "Votre code {{code_promo}}", ICodePromoMail? service = null)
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
                    new DestinataireAutomatique(903, "c@exemple.invalid", "Noé"),
                ]);
            var services = new ServiceCollection();
            services.AddScoped(_ => depot.Object);
            services.AddSingleton(email.Object);
            if (service is not null) services.AddSingleton(service);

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

        private static Task<IActionResult> EnvoyerAuParent(Banc b, string? code, ICodePromoMail? service, int? parentId = 15)
        {
            var parents = new Mock<IParentRepository>();
            parents.Setup(p => p.GetParentByMailAsync(It.IsAny<string>()))
                .ReturnsAsync(parentId is { } id ? new Parent { Id = id, Prenom = "Zoé", Mail = "parent@exemple.invalid" } : null);
            return b.Controleur.EnvoyerAUnParent(
                IdModele, new ModelesMailController.EnvoiParentRequest { Destinataire = "parent@exemple.invalid", CodePromo = code },
                b.Email.Object, Mock.Of<IBannissementRepository>(), Boites().Object, Mock.Of<IEnvoiAutomatiqueRepository>(),
                Mock.Of<IJetonDesabonnement>(), parents.Object, Mock.Of<IMailPaiementRefuseService>(), CancellationToken.None,
                depuis: "support", codesPromo: service);
        }

        private static string Message(IActionResult r) =>
            (string)((ObjectResult)r).Value!.GetType().GetProperty("message")!.GetValue(((ObjectResult)r).Value)!;

        private static async Task Attendre(Banc b)
        {
            var limite = DateTime.UtcNow.AddSeconds(30);
            while (b.Diffusion.Etat.EnCours && DateTime.UtcNow < limite) await Task.Delay(20);
        }

        [Fact]
        public async Task Envoi_a_un_parent_avec_un_code_valide_part_rempli()
        {
            var b = Construire(TexteAvecCode);
            var r = await EnvoyerAuParent(b, "noel20", Service(new Table(Code(expire: FinDecembre))));

            Assert.IsType<OkObjectResult>(r);
            var envoi = Assert.Single(b.EnvoisParent);
            Assert.Equal("Votre code NOEL20", envoi["__sujet"]);
            var corps = WebUtility.HtmlDecode(envoi["corpsMessage"]);
            Assert.Contains("<strong>20 %</strong> sur le premier mois avec le code <strong>NOEL20</strong>, valable jusqu’au 31 décembre 2026 inclus.", corps);
            Assert.DoesNotContain("{{", corps);
        }

        [Theory]
        [InlineData(null, "saisissez le code promo")]
        [InlineData("INCONNU", "n’existe pas")]
        public async Task Envoi_a_un_parent_refuse_sans_code_ou_code_inconnu_et_rien_ne_part(string? code, string attendu)
        {
            var b = Construire(TexteAvecCode);
            var r = await EnvoyerAuParent(b, code, Service(new Table(null)));

            var refus = Assert.IsType<BadRequestObjectResult>(r);
            Assert.Equal("code_promo_refuse", refus.Value!.GetType().GetProperty("code")!.GetValue(refus.Value));
            Assert.Contains(attendu, Message(r));
            Assert.Empty(b.EnvoisParent);
        }

        [Fact]
        public async Task Envoi_a_un_parent_refuse_s_il_a_deja_utilise_le_code_ou_si_le_code_est_a_un_autre()
        {
            var b = Construire(TexteAvecCode);
            Assert.Contains("déjà utilisé", Message(await EnvoyerAuParent(b, "NOEL20", Service(new Table(Code(), 15)))));

            var reserve = Code(portee: PorteeCodePromo.Parent, parentId: 99);
            Assert.Contains("réservé à un autre parent", Message(await EnvoyerAuParent(b, "NOEL20", Service(new Table(reserve)))));
            // Adresse hors parents : un code réservé ne peut pas partir (on ne sait pas qui la lit).
            Assert.Contains("réservé à un parent précis", Message(await EnvoyerAuParent(b, "NOEL20", Service(new Table(reserve)), parentId: null)));
            Assert.Empty(b.EnvoisParent);

            // Le bon parent, lui, le reçoit.
            Assert.IsType<OkObjectResult>(await EnvoyerAuParent(b, "NOEL20", Service(new Table(reserve)), parentId: 99));
        }

        [Fact]
        public async Task Envoi_a_un_parent_refuse_si_le_service_manque()
        {
            var b = Construire(TexteAvecCode);
            Assert.IsType<BadRequestObjectResult>(await EnvoyerAuParent(b, "NOEL20", null));
            Assert.Empty(b.EnvoisParent);
        }

        [Fact]
        public async Task Un_template_sans_code_promo_ne_lit_pas_la_table()
        {
            var b = Construire("Bonjour {{prenom}}, à bientôt.", "Nouvelles");
            var table = new Table(null);
            Assert.IsType<OkObjectResult>(await EnvoyerAuParent(b, null, Service(table)));
            Assert.Single(b.EnvoisParent);
            Assert.Empty(table.Demandes);
        }

        [Fact]
        public async Task La_diffusion_porte_le_meme_code_et_ecarte_ceux_qui_l_ont_deja_utilise()
        {
            var service = Service(new Table(Code(duree: DureeCodePromo.Toujours), 902));
            var b = Construire(TexteAvecCode, service: service);
            var r = await b.Controleur.Diffuser(IdModele, CancellationToken.None, codePromo: "NOEL20", codesPromo: service);
            Assert.IsType<AcceptedResult>(r);
            await Attendre(b);

            Assert.Equal(["a@exemple.invalid", "c@exemple.invalid"], b.Diffuses.Select(d => d.Destinataire).Order());
            foreach (var envoi in b.Diffuses)
            {
                Assert.Equal("Votre code NOEL20", envoi.Sujet);
                Assert.Contains("<strong>20 %</strong> tant que l’abonnement dure avec le code <strong>NOEL20</strong>.",
                    WebUtility.HtmlDecode(envoi.Valeurs["corpsMessage"]));
            }

            var etat = b.Diffusion.Etat;
            Assert.Equal(3, etat.Total);
            Assert.Equal(3, etat.Traites);
            Assert.Equal(2, etat.Envoyes);
            Assert.Equal(1, etat.Ecartes);
            Assert.Equal(0, etat.Echecs);
        }

        [Fact]
        public async Task La_diffusion_ecarte_les_abonnes_d_une_autre_formule()
        {
            var code = Code(portee: PorteeCodePromo.Formules, formules: ["MENSUEL"]);
            var service = Service(new Table(code).Abonne(901, "ANNUEL").Abonne(902, "MENSUEL"));
            var b = Construire(TexteAvecCode, service: service);
            Assert.IsType<AcceptedResult>(await b.Controleur.Diffuser(IdModele, CancellationToken.None, codePromo: "NOEL20", codesPromo: service));
            await Attendre(b);

            Assert.Equal(["b@exemple.invalid", "c@exemple.invalid"], b.Diffuses.Select(d => d.Destinataire).Order());
            Assert.Equal(1, b.Diffusion.Etat.Ecartes);
        }

        [Fact]
        public async Task La_diffusion_refuse_un_code_reserve_a_un_parent()
        {
            var service = Service(new Table(Code(portee: PorteeCodePromo.Parent, parentId: 901)));
            var b = Construire(TexteAvecCode, service: service);
            var r = await b.Controleur.Diffuser(IdModele, CancellationToken.None, codePromo: "NOEL20", codesPromo: service);

            Assert.IsType<BadRequestObjectResult>(r);
            Assert.Contains("réservé à un parent précis", Message(r));
            Assert.False(b.Diffusion.Etat.EnCours);
            Assert.Empty(b.Diffuses);
        }

        [Fact]
        public async Task La_diffusion_refuse_un_code_expire_ou_eteint_et_ne_part_pas()
        {
            foreach (var code in new[] { Code(expire: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), Code(actif: false) })
            {
                var service = Service(new Table(code));
                var b = Construire(TexteAvecCode, service: service);
                var r = await b.Controleur.Diffuser(IdModele, CancellationToken.None, codePromo: "NOEL20", codesPromo: service);

                Assert.IsType<BadRequestObjectResult>(r);
                Assert.False(b.Diffusion.Etat.EnCours);
                Assert.Empty(b.Diffuses);
            }
        }

        [Fact]
        public async Task L_apercu_montre_les_vraies_valeurs_ou_un_bandeau()
        {
            var b = Construire(TexteAvecCode);

            async Task<string> Apercu(string? code, Table table)
            {
                var r = await b.Controleur.Apercu(
                    IdModele, new ServiceEmail(Options.Create(new OptionsEmail()), NullLogger<ServiceEmail>.Instance),
                    Mock.Of<IEnvoiBilansService>(), Boites().Object, Mock.Of<IParentRepository>(), Mock.Of<IMailPaiementRefuseService>(),
                    CancellationToken.None, codePromo: code, codesPromo: Service(table));
                return WebUtility.HtmlDecode(Assert.IsType<ContentResult>(r).Content!);
            }

            var vrai = await Apercu("noel20", new Table(Code(pourcent: 15, duree: DureeCodePromo.PlusieursMois, mois: 2)));
            Assert.Contains("15 %", vrai);
            Assert.Contains("pendant 2 mois", vrai);
            Assert.DoesNotContain("Aperçu admin", vrai);

            var sansCode = await Apercu(null, new Table(null));
            Assert.Contains("BIENVENUE20", sansCode);
            Assert.Contains("Aperçu admin : Code promo : valeurs d’exemple affichées. Ce template affiche un code promo", sansCode);

            var eteint = await Apercu("noel20", new Table(Code(actif: false)));
            Assert.Contains("est éteint", eteint);
        }

        // ===================================================================================================================
        // LE BLOC « CODE PROMO » MIS EN VALEUR (Min's 4605, tâche Mins 1700) : un code choisi ajoute de lui-même une carte
        // (titre, accroche du type de mail, code en ticket, détail, bouton /tarifs?code=, ligne support) avant la formule de
        // fin. Aucun code = mail identique ; {{code_promo}} déjà dans le texte = pas de doublon ; éligibilité inchangée.
        // ===================================================================================================================

        private const string TexteSansVariable = "Bonjour {{prenom}},\n\nVotre enfant a fait sa séance d’essai.\n\nÀ bientôt,\nL’équipe Mimia";

        private const string HtmlRetourEssai =
            "<!DOCTYPE html><html><body><table><tr><td class=\"carte\">"
            + "<p style=\"margin:0\">Bonjour {{prenom}},</p>"
            + "<p style=\"margin:0\">Votre enfant a fait sa séance d’essai.</p>"
            + "<p style=\"margin:0\"><span>À bientôt,</span><br><span>L’équipe Mimia</span></p>"
            + "</td></tr></table></body></html>\n" + HtmlComplet.Marqueur;

        private static int Compter(string texte, string motif) =>
            (texte.Length - texte.Replace(motif, string.Empty).Length) / motif.Length;

        [Fact]
        public async Task Bloc_un_code_choisi_ajoute_le_bloc_avant_la_formule_de_fin_et_lit_la_table()
        {
            var b = Construire(TexteSansVariable, "Votre essai");
            var r = await EnvoyerAuParent(b, "noel20", Service(new Table(Code(expire: FinDecembre))));

            Assert.IsType<OkObjectResult>(r);
            var corps = WebUtility.HtmlDecode(Assert.Single(b.EnvoisParent)["corpsMessage"]).Replace(' ', ' ');
            Assert.Equal(1, Compter(corps, "<!--mimia:bloc-code-promo-->"));
            Assert.Contains(">NOEL20</span>", corps);
            Assert.Contains("20 % de réduction sur le premier mois · valable jusqu’au 31 décembre 2026 inclus</p>", corps);
            Assert.Contains("https://mimia.fr/tarifs?code=NOEL20&utm_source=email", corps);
            Assert.Contains("support@mimia.fr", corps);
            Assert.DoesNotContain("répondez", corps, StringComparison.OrdinalIgnoreCase);
            // Envoi à un parent d'un modèle hors liste = « message libre ».
            Assert.Contains("UN PETIT CADEAU POUR VOUS", corps);
            // Après le corps, avant « À bientôt ».
            Assert.True(corps.IndexOf("séance d’essai", StringComparison.Ordinal) < corps.IndexOf("<!--mimia:bloc", StringComparison.Ordinal));
            Assert.True(corps.IndexOf("<!--mimia:bloc", StringComparison.Ordinal) < corps.IndexOf("À bientôt", StringComparison.Ordinal));
        }

        [Fact]
        public async Task Bloc_aucun_code_le_mail_est_identique_et_la_table_n_est_pas_lue()
        {
            var b = Construire(TexteSansVariable, "Votre essai");
            var table = new Table(null);
            Assert.IsType<OkObjectResult>(await EnvoyerAuParent(b, null, Service(table)));
            Assert.IsType<OkObjectResult>(await EnvoyerAuParent(b, "  ", Service(table)));

            Assert.Equal(2, b.EnvoisParent.Count);
            Assert.All(b.EnvoisParent, e => Assert.DoesNotContain("mimia:bloc-code-promo", e["corpsMessage"]));
            Assert.Equal(b.EnvoisParent[0]["corpsMessage"], b.EnvoisParent[1]["corpsMessage"]);
            Assert.Empty(table.Demandes);
        }

        [Fact]
        public async Task Bloc_pas_de_doublon_si_le_texte_emploie_deja_code_promo()
        {
            var b = Construire(TexteAvecCode);
            Assert.IsType<OkObjectResult>(await EnvoyerAuParent(b, "NOEL20", Service(new Table(Code(expire: FinDecembre)))));
            Assert.DoesNotContain("mimia:bloc-code-promo", Assert.Single(b.EnvoisParent)["corpsMessage"]);
        }

        [Fact]
        public async Task Bloc_eligibilite_inchangee_deja_utilise_ou_code_inconnu_rien_ne_part()
        {
            var b = Construire(TexteSansVariable, "Votre essai");
            Assert.Contains("déjà utilisé", Message(await EnvoyerAuParent(b, "NOEL20", Service(new Table(Code(), 15)))));
            Assert.Contains("n’existe pas", Message(await EnvoyerAuParent(b, "INCONNU", Service(new Table(null)))));
            Assert.Empty(b.EnvoisParent);
        }

        [Fact]
        public async Task Bloc_la_diffusion_porte_le_bloc_et_ecarte_toujours_ceux_qui_l_ont_deja_utilise()
        {
            var service = Service(new Table(Code(duree: DureeCodePromo.Toujours), 902));
            var b = Construire(HtmlRetourEssai, "Votre essai", service: service);
            Assert.IsType<AcceptedResult>(await b.Controleur.Diffuser(IdModele, CancellationToken.None, codePromo: "NOEL20", codesPromo: service));
            await Attendre(b);

            Assert.Equal(["a@exemple.invalid", "c@exemple.invalid"], b.Diffuses.Select(d => d.Destinataire).Order());
            Assert.Equal(1, b.Diffusion.Etat.Ecartes);
            foreach (var envoi in b.Diffuses)
            {
                var html = WebUtility.HtmlDecode(envoi.Valeurs[HtmlComplet.Cle]).Replace(' ', ' ');
                Assert.Equal(1, Compter(html, "<!--mimia:bloc-code-promo-->"));
                // Diffusion d'un modèle hors liste = générique.
                Assert.Contains("VOTRE CODE MIMIA", html);
                Assert.Contains("20 % de réduction tant que l’abonnement dure</p>", html);
                Assert.True(html.IndexOf("<!--mimia:bloc", StringComparison.Ordinal) < html.IndexOf("À bientôt", StringComparison.Ordinal));
            }
        }

        [Fact]
        public async Task Bloc_l_apercu_montre_le_bloc_comme_l_envoi()
        {
            var b = Construire(HtmlRetourEssai, "Votre essai");
            var r = await b.Controleur.Apercu(
                IdModele, new ServiceEmail(Options.Create(new OptionsEmail()), NullLogger<ServiceEmail>.Instance),
                Mock.Of<IEnvoiBilansService>(), Boites().Object, Mock.Of<IParentRepository>(), Mock.Of<IMailPaiementRefuseService>(),
                CancellationToken.None, signature: true, codePromo: "NOEL20",
                codesPromo: Service(new Table(Code(pourcent: 10, duree: DureeCodePromo.PlusieursMois, mois: 3))));
            var html = WebUtility.HtmlDecode(Assert.IsType<ContentResult>(r).Content!).Replace(' ', ' ');

            Assert.Equal(1, Compter(html, "<!--mimia:bloc-code-promo-->"));
            Assert.Contains("10 % de réduction pendant 3 mois", html);
            Assert.Contains("UN PETIT CADEAU POUR VOUS", html);
        }

        [Theory]
        [InlineData(CodeModeleMail.FinEssai, 0, false, "POUR CONTINUER SEREINEMENT", "Garder son professeur →")]
        [InlineData(null, 14, false, "ENVIE DE CONTINUER ?", "Continuer avec son professeur →")]
        [InlineData(null, 8, true, "ENVIE DE CONTINUER ?", "Continuer avec son professeur →")]
        [InlineData(null, 7, false, "VOTRE CODE EXCLUSIF", "J’en profite →")]
        [InlineData(null, 10, false, "PRÊT POUR LA PREMIÈRE SÉANCE ?", "Découvrir les formules →")]
        [InlineData(null, 16, false, "UN CODE POUR VOUS AUSSI", "Utiliser mon code →")]
        [InlineData(null, 999, true, "UN PETIT CADEAU POUR VOUS", "J’en profite →")]
        [InlineData(null, 999, false, "VOTRE CODE MIMIA", "J’en profite →")]
        public void Bloc_le_message_suit_le_type_de_mail(string? code, int id, bool individuel, string titre, string bouton)
        {
            var type = BlocCodePromo.Type(new ModeleMailDetail { Id = id, Code = code, Sujet = "s", Texte = "t" }, individuel);
            var promo = CodePromoMail.Variables("NOEL20", Code(pourcent: 10), Maintenant).Variables!;
            var html = WebUtility.HtmlDecode(BlocCodePromo.Composer(type, promo, "https://mimia.fr"));

            Assert.Contains(">" + titre + "<", html);
            Assert.Contains(">" + bouton + "<", html);
            Assert.DoesNotContain("{{", html);
        }

        [Fact]
        public void Bloc_la_remise_entre_dans_l_accroche_quand_le_texte_la_cite()
        {
            var promo = CodePromoMail.Variables("NOEL20", Code(pourcent: 10), Maintenant).Variables!;
            var html = WebUtility.HtmlDecode(BlocCodePromo.Composer(CodeModeleMail.FinEssai, promo, "https://mimia.fr"));
            Assert.Contains("voici un petit coup de pouce : " + promo["remise"].Texte + " sur le premier mois.", html);
        }

        [Fact]
        public void Bloc_paiement_refuse_sans_bloc_par_defaut_activable()
        {
            var refus = BlocCodePromo.Type(new ModeleMailDetail { Id = 12, Sujet = "s", Texte = "t" }, true);
            Assert.Equal(CodeModeleMail.PrelevementRefuse, refus);
            Assert.False(BlocCodePromo.Actif("NOEL20", refus, "texte"));
            Assert.True(BlocCodePromo.Actif("NOEL20", BlocCodePromo.Libre, "{{remise}} seule"));
            Assert.False(BlocCodePromo.Actif("NOEL20", BlocCodePromo.Libre, "{{ code_promo }}"));
            Assert.False(BlocCodePromo.Actif(null, BlocCodePromo.Libre, "texte"));

            // L'interrupteur, remis à sa valeur d'origine quoi qu'il arrive (aucun effet sur les autres tests).
            var origine = BlocCodePromo.DansPaiementRefuse;
            try
            {
                BlocCodePromo.DansPaiementRefuse = true;
                Assert.True(BlocCodePromo.Actif("NOEL20", refus, "texte"));
            }
            finally
            {
                BlocCodePromo.DansPaiementRefuse = origine;
            }
        }

        [Theory]
        [InlineData("ESSAI10", "font-size:34px", ".18em")]
        [InlineData("NOEL2026X", "font-size:26px", ".1em")]
        [InlineData("BIENVENUE202", "font-size:22px", ".08em")]
        public void Bloc_v2_ticket_a_la_taille_du_code_et_bouton_sans_classe_btn(string code, string taille, string espacement)
        {
            var promo = CodePromoMail.Variables(code, Code(code: code, pourcent: 10), Maintenant).Variables!;
            var html = BlocCodePromo.Composer("suivi_essai", promo, "https://mimia.fr");

            Assert.Contains(taille + ";", html);
            Assert.Contains("letter-spacing:" + espacement + ";word-break:break-all", html);
            Assert.DoesNotContain("class=\"btn", html);
            Assert.Contains("white-space:normal;padding:14px 22px;", html);
        }

        [Fact]
        public void Bloc_sans_formule_de_fin_il_va_en_fin_de_corps_ou_avant_body()
        {
            Assert.Equal("<p>Texte</p>BLOC", BlocCodePromo.InsererAvantLaFin("<p>Texte</p>", "BLOC", false));
            var html = BlocCodePromo.InsererAvantLaFin("<html><body><p>Texte</p></body></html>", "BLOC", true);
            Assert.Contains("BLOC</td></tr></table></td></tr></table></body>", html);
            // « Merci de … » en milieu de mail n'est pas une formule de fin ; « Merci pour votre aide, » l'est.
            Assert.Equal("<p>Merci de votre avis.</p>BLOC", BlocCodePromo.InsererAvantLaFin("<p>Merci de votre avis.</p>", "BLOC", false));
            Assert.Equal("<p>A</p>BLOC<p>Merci pour votre aide,<br>L’équipe Mimia</p>",
                BlocCodePromo.InsererAvantLaFin("<p>A</p><p>Merci pour votre aide,<br>L’équipe Mimia</p>", "BLOC", false));
        }

        /// <summary>
        /// LES CAPTURES DU BLOC (tâche Mins 1700) : `MIMIA_TEST_MODELES=<dossier>` (fichiers `<id>.txt` = textes des
        /// templates) et `MIMIA_TEST_RENDU=<dossier>` : l'aperçu réel (gabarit compris) de 3 types de mail y est écrit.
        /// Sans ces variables, le test ne fait rien.
        /// </summary>
        [Fact]
        public async Task Bloc_rendus_pour_les_captures()
        {
            var source = Environment.GetEnvironmentVariable("MIMIA_TEST_MODELES");
            var sortie = Environment.GetEnvironmentVariable("MIMIA_TEST_RENDU");
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(sortie)) return;

            // `MIMIA_TEST_CODE` : le code affiché (ESSAI10 par défaut ; v2 : un code de 12 caractères pour le débordement).
            var codePromo = Environment.GetEnvironmentVariable("MIMIA_TEST_CODE") is { Length: > 0 } c ? c : "ESSAI10";

            foreach (var (id, code, individuel) in new (int, string?, bool)[] { (14, null, true), (9, null, false), (4, CodeModeleMail.FinEssai, true) })
            {
                var b = Construire("x");
                var modeles = new Mock<IModeleMailRepository>();
                modeles.Setup(m => m.GetDetailAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
                {
                    Id = id, Code = code, Nature = code is null ? NatureModeleMail.Diffusion : NatureModeleMail.Automatique,
                    Nom = "t", Sujet = "Objet", Titre = "", Texte = File.ReadAllText(Path.Combine(source, $"{id}.txt")),
                });
                modeles.Setup(m => m.GetPiecesAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
                var controleur = new ModelesMailController(
                    modeles.Object, new ComposeurModeleMail(b.Diffusion), b.Diffusion,
                    Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }), NullLogger<ModelesMailController>.Instance);

                var r = await controleur.Apercu(
                    id, new ServiceEmail(Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }), NullLogger<ServiceEmail>.Instance),
                    Mock.Of<IEnvoiBilansService>(), Boites().Object, Mock.Of<IParentRepository>(), Mock.Of<IMailPaiementRefuseService>(),
                    CancellationToken.None, signature: individuel, codePromo: codePromo,
                    codesPromo: Service(new Table(Code(code: codePromo, pourcent: 10, expire: FinDecembre, portee: PorteeCodePromo.Essai))));
                var html = Assert.IsType<ContentResult>(r).Content!;
                Assert.Equal(1, Compter(html, "<!--mimia:bloc-code-promo-->"));
                File.WriteAllText(Path.Combine(sortie, $"apercu-{id}-{codePromo}.html"), html);
            }
        }
    }
}
