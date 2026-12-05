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
    /// LES VARIABLES DU PARRAINAGE DANS LES MAILS ADMIN (Min's 4472, tâche Mins 0540) : {{code_parrain}} = le code du
    /// destinataire (créé s'il n'en a pas, par `ICodesPromoRepository.CodeDeParrainageAsync`) ; {{reduction_parrain}} /
    /// {{reduction_filleul}} = les réglages lus à l'envoi, « 15 % » / « 10 % ». Cas figés : parent sans code → créé puis
    /// injecté ; réglages 10/15 → « -15 % » et « -10 % » ; un réglage à 0 → envoi refusé ; modèle sans ces variables →
    /// rien ne change. Aucune base, aucun envoi réel.
    /// </summary>
    public class ParrainageMailTests
    {
        private const int IdModele = 41;

        private const string TexteParrainage =
            "Bonjour {{prenom}},\n\nVotre code : **{{code_parrain}}**. Vous gagnez -{{reduction_parrain}}, votre filleul -{{reduction_filleul}}.";

        private const string Nbsp = " ";

        // ------------------------------------------------------------------ règles pures

        [Fact]
        public void Pourcentage_au_format_des_remises()
        {
            Assert.Equal("15" + Nbsp + "%", ParrainageMail.Pourcentage(15));
        }

        [Theory]
        [InlineData("{{code_parrain}}", true, true)]
        [InlineData("{{ code_parrain }}", true, true)]
        [InlineData("-{{reduction_parrain}}", true, false)]
        [InlineData("-{{reduction_filleul}}", true, false)]
        [InlineData("{{code_promo}} {{prenom}}", false, false)]
        [InlineData("code_parrain sans accolades", false, false)]
        public void Detection_des_variables(string texte, bool emploie, bool emploieLeCode)
        {
            Assert.Equal(emploie, ParrainageMail.Emploie(null, texte));
            Assert.Equal(emploieLeCode, ParrainageMail.EmploieLeCode(texte, null));
        }

        [Theory]
        [InlineData(0, 15)]
        [InlineData(10, 0)]
        [InlineData(0, 0)]
        public void Un_reglage_a_zero_est_refuse(int filleul, int parrain)
        {
            var (variables, refus) = ParrainageMail.Reductions(new ReglagesParrainage(filleul, parrain));
            Assert.Null(variables);
            Assert.Contains("Le parrainage est éteint", refus);
            Assert.Contains("-0 %", refus);
        }

        // ------------------------------------------------------------------ bout en bout (contrôleur, sans envoi réel)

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

        /// <summary>Les codes de parrainage en mémoire : un existant (parent 901), les autres créés à la demande.</summary>
        private sealed class CodesFactices
        {
            public Dictionary<int, string> Codes { get; } = new() { [901] = "LEA-AAAA" };

            public List<int> Crees { get; } = [];

            public HashSet<int> EnPanne { get; } = [];

            public Mock<ICodesPromoRepository> Depot { get; }

            public CodesFactices()
            {
                Depot = new Mock<ICodesPromoRepository>();
                Depot.Setup(d => d.CodeDeParrainageAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .Returns((int id, string prenom, CancellationToken _) =>
                    {
                        lock (Codes)
                        {
                            if (EnPanne.Contains(id)) throw new InvalidOperationException("base indisponible");
                            if (Codes.TryGetValue(id, out var existant)) return Task.FromResult(existant);
                            var code = $"{prenom.ToUpperInvariant()}-NEUF";
                            Codes[id] = code;
                            Crees.Add(id);
                            return Task.FromResult(code);
                        }
                    });
            }
        }

        private sealed class Banc
        {
            public required ModelesMailController Controleur { get; init; }
            public required DiffusionService Diffusion { get; init; }
            public required List<Envoi> Diffuses { get; init; }
            public List<IDictionary<string, string>> EnvoisParent { get; } = [];
            public required Mock<IServiceEmail> Email { get; init; }
            public required CodesFactices Codes { get; init; }
        }

        private static Mock<ICodesPromoService> Reglages(int filleul, int parrain)
        {
            var service = new Mock<ICodesPromoService>();
            service.Setup(s => s.ReglagesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ReglagesParrainage(filleul, parrain));
            return service;
        }

        private static Banc Construire(string texte, string sujet = "Votre code {{code_parrain}}")
        {
            var modeles = new Mock<IModeleMailRepository>();
            modeles.Setup(m => m.GetDetailAsync(IdModele, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
            {
                Id = IdModele, Nature = NatureModeleMail.Diffusion, Nom = "Parrainage", Sujet = sujet, Titre = "", Texte = texte,
            });
            modeles.Setup(m => m.GetPiecesAsync(IdModele, It.IsAny<CancellationToken>())).ReturnsAsync([]);

            var codes = new CodesFactices();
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
            services.AddScoped(_ => codes.Depot.Object);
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
                Codes = codes,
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

            return banc;
        }

        private static Mock<IBoitesAdminService> Boites()
        {
            var boites = new Mock<IBoitesAdminService>();
            boites.Setup(b => b.ExpediteurAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((new ExpediteurMessage(Mock.Of<IMessagerieService>(), new Expediteur("support@exemple.invalid", "L'équipe Mimia"), "L'équipe Mimia"), null));
            return boites;
        }

        private static Task<IActionResult> EnvoyerAuParent(Banc b, ICodesPromoService? reglages, Parent? parent = null)
        {
            var parents = new Mock<IParentRepository>();
            parents.Setup(p => p.GetParentByMailAsync(It.IsAny<string>())).ReturnsAsync(parent);
            return b.Controleur.EnvoyerAUnParent(
                IdModele, new ModelesMailController.EnvoiParentRequest { Destinataire = "parent@exemple.invalid" },
                b.Email.Object, Mock.Of<IBannissementRepository>(), Boites().Object, Mock.Of<IEnvoiAutomatiqueRepository>(),
                Mock.Of<IJetonDesabonnement>(), parents.Object, Mock.Of<IMailPaiementRefuseService>(), CancellationToken.None,
                depuis: "support", parrainage: reglages, codesParrainage: b.Codes.Depot.Object);
        }

        private static readonly Parent Zoe = new() { Id = 15, Prenom = "Zoé", Mail = "parent@exemple.invalid" };

        private static string Champ(IActionResult r, string nom) =>
            (string)((ObjectResult)r).Value!.GetType().GetProperty(nom)!.GetValue(((ObjectResult)r).Value)!;

        private static async Task AttendreLaFin(Banc b)
        {
            var limite = DateTime.UtcNow.AddSeconds(30);
            while (b.Diffusion.Etat.EnCours && DateTime.UtcNow < limite) await Task.Delay(20);
        }

        [Fact]
        public async Task Bouton_Mail_parent_sans_code_le_code_est_cree_puis_injecte_et_les_reductions_aussi()
        {
            var b = Construire(TexteParrainage);
            var r = await EnvoyerAuParent(b, Reglages(filleul: 10, parrain: 15).Object, Zoe);

            Assert.IsType<OkObjectResult>(r);
            Assert.Equal([15], b.Codes.Crees);
            var envoi = Assert.Single(b.EnvoisParent);
            Assert.Equal("Votre code ZOÉ-NEUF", envoi["__sujet"]);
            var corps = WebUtility.HtmlDecode(envoi["corpsMessage"]);
            Assert.Contains($"Votre code : <strong>ZOÉ-NEUF</strong>. Vous gagnez -15{Nbsp}%, votre filleul -10{Nbsp}%.", corps);
            Assert.DoesNotContain("{{", corps);
        }

        [Fact]
        public async Task Bouton_Mail_parent_qui_a_deja_un_code_garde_le_sien_sans_doublon()
        {
            var b = Construire(TexteParrainage);
            b.Codes.Codes[15] = "ZOE-7K2M";
            Assert.IsType<OkObjectResult>(await EnvoyerAuParent(b, Reglages(10, 15).Object, Zoe));
            Assert.Empty(b.Codes.Crees);
            Assert.Contains("ZOE-7K2M", WebUtility.HtmlDecode(Assert.Single(b.EnvoisParent)["corpsMessage"]));
        }

        [Theory]
        [InlineData(0, 15)]
        [InlineData(10, 0)]
        public async Task Bouton_Mail_reglage_a_zero_envoi_refuse_rien_ne_part_aucun_code_cree(int filleul, int parrain)
        {
            var b = Construire(TexteParrainage);
            var r = await EnvoyerAuParent(b, Reglages(filleul, parrain).Object, Zoe);

            Assert.IsType<BadRequestObjectResult>(r);
            Assert.Equal(ParrainageMail.CodeRefus, Champ(r, "code"));
            Assert.Contains("Le parrainage est éteint", Champ(r, "message"));
            Assert.Empty(b.EnvoisParent);
            Assert.Empty(b.Codes.Crees);
        }

        [Fact]
        public async Task Reductions_seules_sans_code_partent_meme_a_une_adresse_hors_parents()
        {
            var b = Construire("Gagnez -{{reduction_parrain}} !", "Parrainez");
            Assert.IsType<OkObjectResult>(await EnvoyerAuParent(b, Reglages(10, 15).Object, parent: null));
            Assert.Contains($"-15{Nbsp}%", WebUtility.HtmlDecode(Assert.Single(b.EnvoisParent)["corpsMessage"]));
            b.Codes.Depot.Verify(d => d.CodeDeParrainageAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Code_parrain_vers_une_adresse_hors_parents_est_refuse()
        {
            var b = Construire(TexteParrainage);
            var r = await EnvoyerAuParent(b, Reglages(10, 15).Object, parent: null);
            Assert.IsType<BadRequestObjectResult>(r);
            Assert.Equal(ParrainageMail.RefusParentInconnu, Champ(r, "message"));
            Assert.Empty(b.EnvoisParent);
        }

        [Fact]
        public async Task Modele_sans_variables_du_parrainage_rien_ne_change()
        {
            var b = Construire("Bonjour {{prenom}}, à bientôt.", "Nouvelles");
            var reglages = Reglages(0, 0);
            Assert.IsType<OkObjectResult>(await EnvoyerAuParent(b, reglages.Object, Zoe));
            Assert.Single(b.EnvoisParent);
            reglages.Verify(s => s.ReglagesAsync(It.IsAny<CancellationToken>()), Times.Never);
            Assert.Empty(b.Codes.Crees);
        }

        [Fact]
        public async Task Service_absent_refuse_plutot_que_variables_brutes()
        {
            var b = Construire(TexteParrainage);
            Assert.IsType<BadRequestObjectResult>(await EnvoyerAuParent(b, null, Zoe));
            Assert.Empty(b.EnvoisParent);
        }

        [Fact]
        public async Task Diffusion_chaque_parent_recoit_SON_code_et_les_reductions_du_moment()
        {
            var b = Construire(TexteParrainage);
            Assert.IsType<AcceptedResult>(await b.Controleur.Diffuser(
                IdModele, CancellationToken.None, parrainage: Reglages(10, 15).Object));
            await AttendreLaFin(b);

            Assert.Equal(2, b.Diffuses.Count);
            Assert.Equal([902], b.Codes.Crees);
            var parAdresse = b.Diffuses.ToDictionary(e => e.Destinataire);
            Assert.Equal("Votre code LEA-AAAA", parAdresse["a@exemple.invalid"].Sujet);
            Assert.Equal("Votre code SACHA-NEUF", parAdresse["b@exemple.invalid"].Sujet);
            foreach (var envoi in b.Diffuses)
            {
                var corps = WebUtility.HtmlDecode(envoi.Valeurs["corpsMessage"]);
                Assert.Contains($"Vous gagnez -15{Nbsp}%, votre filleul -10{Nbsp}%.", corps);
                Assert.DoesNotContain("{{", corps);
            }
        }

        [Fact]
        public async Task Diffusion_reglage_a_zero_refusee_et_ne_part_pas()
        {
            var b = Construire(TexteParrainage);
            var r = await b.Controleur.Diffuser(IdModele, CancellationToken.None, parrainage: Reglages(10, 0).Object);

            Assert.IsType<BadRequestObjectResult>(r);
            Assert.Equal(ParrainageMail.CodeRefus, Champ(r, "code"));
            Assert.False(b.Diffusion.Etat.EnCours);
            Assert.Empty(b.Diffuses);
            Assert.Empty(b.Codes.Crees);
        }

        [Fact]
        public async Task Diffusion_un_code_impossible_a_creer_ce_parent_ne_recoit_rien_les_autres_si()
        {
            var b = Construire(TexteParrainage);
            b.Codes.EnPanne.Add(902);
            Assert.IsType<AcceptedResult>(await b.Controleur.Diffuser(IdModele, CancellationToken.None, parrainage: Reglages(10, 15).Object));
            await AttendreLaFin(b);

            var seul = Assert.Single(b.Diffuses);
            Assert.Equal("a@exemple.invalid", seul.Destinataire);
            Assert.Equal(1, b.Diffusion.Etat.Echecs);
            Assert.Equal(2, b.Diffusion.Etat.Traites);
        }

        [Fact]
        public async Task Diffusion_sans_variables_du_parrainage_ne_lit_rien()
        {
            var b = Construire("Bonjour {{prenom}}.", "Nouvelles");
            var reglages = Reglages(0, 0);
            Assert.IsType<AcceptedResult>(await b.Controleur.Diffuser(IdModele, CancellationToken.None, parrainage: reglages.Object));
            await AttendreLaFin(b);

            Assert.Equal(2, b.Diffuses.Count);
            reglages.Verify(s => s.ReglagesAsync(It.IsAny<CancellationToken>()), Times.Never);
            b.Codes.Depot.Verify(d => d.CodeDeParrainageAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task L_apercu_montre_un_code_d_exemple_les_vrais_pourcentages_ou_un_bandeau()
        {
            var b = Construire(TexteParrainage);

            async Task<string> Apercu(ICodesPromoService reglages)
            {
                var r = await b.Controleur.Apercu(
                    IdModele, new ServiceEmail(Options.Create(new OptionsEmail()), NullLogger<ServiceEmail>.Instance),
                    Mock.Of<IEnvoiBilansService>(), Boites().Object, Mock.Of<IParentRepository>(), Mock.Of<IMailPaiementRefuseService>(),
                    CancellationToken.None, parrainage: reglages);
                return WebUtility.HtmlDecode(Assert.IsType<ContentResult>(r).Content!);
            }

            var reel = await Apercu(Reglages(12, 20).Object);
            Assert.Contains(ParrainageMail.CodeExemple, reel);
            Assert.Contains($"-20{Nbsp}%, votre filleul -12{Nbsp}%", reel);
            Assert.DoesNotContain("Aperçu admin", reel);

            var eteint = await Apercu(Reglages(10, 0).Object);
            Assert.Contains("Parrainage : valeurs d’exemple affichées, l’envoi serait refusé.", eteint);
            Assert.Empty(b.Codes.Crees);
        }
    }
}
