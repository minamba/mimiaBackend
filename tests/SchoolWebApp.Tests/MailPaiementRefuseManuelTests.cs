using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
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
using Stripe;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LE TEMPLATE MANUEL « PAIEMENT REFUSÉ » (Min's, 04/12/2026, tâche Mins 0543) : envoyé « à ce parent » depuis la fenêtre
    /// « Nouveau message du support », il se remplit comme le courriel automatique (mêmes 8 variables, même code) pour le
    /// parent de l'adresse, et « Régler maintenant » mène à SA dernière facture Stripe ouverte. Sans facture : le bouton
    /// mène à Mon compte › Forfait, et l'admin en est averti (bandeau d'aperçu, message après envoi). Adresse qui n'est
    /// pas celle d'un parent : envoi refusé. Aucune base, aucun envoi réel. `MIMIA_TEST_HTML=<fichier>` remplace la
    /// maquette par le vrai HTML ; `MIMIA_TEST_RENDU=<dossier>` y écrit les rendus.
    /// </summary>
    public class MailPaiementRefuseManuelTests
    {
        private const string Maquette =
            "<!DOCTYPE html><html lang=\"fr\"><head><meta charset=\"utf-8\"></head><body>"
            + "<h1>Bonjour {{prenom}}, votre paiement n'est pas passé</h1>"
            + "<p>Formule {{formule}}, {{montant}}, le {{dateRefus}}.</p><p>{{situation}}</p><p>{{prochaineTentative}}</p>"
            + "<a class=\"bouton\" href=\"{{lienReglement}}\">Régler maintenant</a>"
            + "<a class=\"bouton\" href=\"{{lienForfait}}\">Mettre ma carte à jour</a></body></html>";

        private const string Facture = "https://invoice.stripe.com/i/acct_test/test_facture?s=ap&x=1";
        private const string Forfait = "https://mimia.fr/connexion?suite=%2Fprofil%3Fonglet%3Dforfait";

        private static string Html() =>
            (Environment.GetEnvironmentVariable("MIMIA_TEST_HTML") is { Length: > 0 } chemin
                ? System.IO.File.ReadAllText(chemin).Replace(HtmlComplet.Marqueur, string.Empty).TrimEnd()
                : Maquette) + "\n" + HtmlComplet.Marqueur;

        private static void Ecrire(string nom, string html)
        {
            var dossier = Environment.GetEnvironmentVariable("MIMIA_TEST_RENDU");
            if (!string.IsNullOrWhiteSpace(dossier)) System.IO.File.WriteAllText(Path.Combine(dossier, nom), html);
        }

        private static Parent Parent15(string? client = "cus_test") =>
            new() { Id = 15, Prenom = "Zoé <b>&</b>", Mail = "parent@exemple.invalid", StripeClientId = client };

        private sealed class FacturesFactices(Invoice? facture, Exception? panne = null, bool traine = false) : IFacturesStripe
        {
            public int Appels { get; private set; }

            public async Task<Invoice?> DerniereFactureOuverteAsync(string clientStripe, CancellationToken ct = default)
            {
                Appels++;
                if (panne is not null) throw panne;
                if (traine) await Task.Delay(Timeout.Infinite, ct);
                return facture;
            }
        }

        private static DiffusionService Diffusion() => new(
            Mock.Of<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>(),
            new JetonDesabonnement(
                new ConfigurationBuilder().AddInMemoryCollection(
                    new Dictionary<string, string?> { ["Courrier:CleDesabonnement"] = "cle-de-test-uniquement-0123456789" }).Build(),
                Mock.Of<Microsoft.Extensions.Hosting.IHostEnvironment>(h => h.EnvironmentName == "Production"),
                Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                NullLogger<JetonDesabonnement>.Instance),
            NullLogger<DiffusionService>.Instance);

        private static MailPaiementRefuseService Service(Invoice? facture, DateTime? impayeDepuis = null, IFacturesStripe? factures = null)
        {
            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.GetEtatQuotaAsync(15, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new EtatQuota
                {
                    OffreLibelle = "Duo", PeriodeFin = DateTime.UtcNow.AddHours(-2),
                    Impaye = impayeDepuis is not null, ImpayeDepuis = impayeDepuis,
                });

            return new MailPaiementRefuseService(
                abonnements.Object, Mock.Of<IModeleMailRepository>(), new ComposeurModeleMail(Diffusion()),
                Mock.Of<IServiceEmail>(), Mock.Of<IEnvoiAutomatiqueRepository>(), Options.Create(new OptionsStripe()),
                NullLogger<MailPaiementRefuseService>.Instance, Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                factures ?? new FacturesFactices(facture)) { DelaiStripe = TimeSpan.FromMilliseconds(200) };
        }

        private static Invoice FactureOuverte() => new()
        {
            Id = "in_test", AmountDue = 2990, HostedInvoiceUrl = Facture, NextPaymentAttempt = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc),
        };

        // ------------------------------------------------------------------ service

        [Fact]
        public async Task Avec_une_facture_ouverte_les_8_variables_sont_celles_du_parent()
        {
            var lues = await Service(FactureOuverte(), new DateTime(2026, 12, 3, 20, 19, 0, DateTimeKind.Utc))
                .VariablesPourParentAsync(Parent15());

            Assert.True(lues.FactureOuverte);
            Assert.Null(lues.Avertissement);
            Assert.Equal(8, lues.Variables.Count);
            Assert.Equal("Zoé <b>&</b>", lues.Variables["prenom"].Texte);
            Assert.Equal("Duo", lues.Variables["formule"].Texte);
            Assert.Equal("29,90 €", lues.Variables["montant"].Texte);
            Assert.Equal("03/12/2026", lues.Variables["dateRefus"].Texte);
            Assert.Contains("07/12/2026", lues.Variables["prochaineTentative"].Texte);
            Assert.Contains("suspendues", lues.Variables["situation"].Texte);
            Assert.Equal(Facture, lues.Variables["lienReglement"].Lien);
            Assert.Equal(Forfait, lues.Variables["lienForfait"].Lien);
        }

        [Fact]
        public async Task Sans_facture_ouverte_le_bouton_mene_au_forfait_et_l_admin_est_averti()
        {
            var lues = await Service(null).VariablesPourParentAsync(Parent15());

            Assert.False(lues.FactureOuverte);
            Assert.Contains("Aucune facture impayée", lues.Avertissement);
            Assert.Equal(Forfait, lues.Variables["lienReglement"].Lien);
            Assert.False(string.IsNullOrWhiteSpace(lues.Variables["lienReglement"].Lien));
            Assert.Equal("votre mensualité", lues.Variables["montant"].Texte);
        }

        [Fact]
        public async Task Sans_compte_Stripe_Stripe_n_est_pas_appele_et_l_admin_est_averti()
        {
            var factures = new FacturesFactices(FactureOuverte());
            var abonnements = new Mock<IAbonnementRepository>();
            var service = new MailPaiementRefuseService(
                abonnements.Object, Mock.Of<IModeleMailRepository>(), new ComposeurModeleMail(Diffusion()),
                Mock.Of<IServiceEmail>(), Mock.Of<IEnvoiAutomatiqueRepository>(), Options.Create(new OptionsStripe()),
                NullLogger<MailPaiementRefuseService>.Instance, Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                factures);

            var lues = await service.VariablesPourParentAsync(Parent15(client: null));

            Assert.Equal(0, factures.Appels);
            Assert.Contains("pas de compte de paiement Stripe", lues.Avertissement);
            Assert.Equal(Forfait, lues.Variables["lienReglement"].Lien);
        }

        [Theory]
        [InlineData("<a href=\"{{lienReglement}}\">x</a>", true)]
        [InlineData("Montant : {{ montant }}", true)]
        [InlineData("Bonjour {{prenom}}", false)]
        [InlineData("Bonjour", false)]
        public void Un_template_qui_emploie_une_variable_du_paiement_refuse_est_reconnu(string texte, bool attendu) =>
            Assert.Equal(attendu, MailPaiementRefuseService.Emploie("Objet", null, texte));

        // ---------------------------------------------------------------- contrôleur

        private const int IdModele = 12;

        private static (ModelesMailController Controleur, List<IDictionary<string, string>> Envois, Mock<IServiceEmail> Email)
            Controleur(string? texte = null)
        {
            var modeles = new Mock<IModeleMailRepository>();
            modeles.Setup(m => m.GetDetailAsync(IdModele, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
            {
                Id = IdModele, Nature = NatureModeleMail.Diffusion, Nom = "Paiement refusé - carte à mettre à jour",
                Sujet = "Votre paiement n'est pas passé", Titre = "", Texte = texte ?? Html(),
            });
            modeles.Setup(m => m.GetPiecesAsync(IdModele, It.IsAny<CancellationToken>())).ReturnsAsync([]);

            var diffusion = Diffusion();
            var controleur = new ModelesMailController(
                modeles.Object, new ComposeurModeleMail(diffusion), diffusion,
                Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }), NullLogger<ModelesMailController>.Instance);

            var envois = new List<IDictionary<string, string>>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.DiffuserAsync(
                    It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>(),
                    It.IsAny<IReadOnlyList<PieceMail>?>(), It.IsAny<IReadOnlyList<PieceMail>?>(), It.IsAny<IProgress<int>?>(),
                    It.IsAny<CancellationToken>(), It.IsAny<Expediteur?>(), It.IsAny<IReadOnlyList<string>?>(),
                    It.IsAny<IReadOnlyList<string>?>(), It.IsAny<IReadOnlyDictionary<string, string>?>()))
                .Callback((IReadOnlyList<string> _, string _, string _, IDictionary<string, string> v, IReadOnlyList<PieceMail>? _,
                    IReadOnlyList<PieceMail>? _, IProgress<int>? _, CancellationToken _, Expediteur? _, IReadOnlyList<string>? _,
                    IReadOnlyList<string>? _, IReadOnlyDictionary<string, string>? _) => envois.Add(new Dictionary<string, string>(v)))
                .ReturnsAsync(new ResultatDiffusion(1, 0));
            email.Setup(e => e.ComposerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>()))
                .ReturnsAsync("<html></html>");

            return (controleur, envois, email);
        }

        private static Mock<IParentRepository> Parents(Parent? parent)
        {
            var parents = new Mock<IParentRepository>();
            parents.Setup(p => p.GetParentByMailAsync(It.IsAny<string>())).ReturnsAsync(parent);
            return parents;
        }

        private static Mock<IBoitesAdminService> Boites()
        {
            var boites = new Mock<IBoitesAdminService>();
            boites.Setup(b => b.ExpediteurAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((new ExpediteurMessage(Mock.Of<IMessagerieService>(), new Expediteur("support@exemple.invalid", "L'équipe Mimia"), "L'équipe Mimia"), null));
            return boites;
        }

        private static Task<IActionResult> Envoyer(
            (ModelesMailController Controleur, List<IDictionary<string, string>> Envois, Mock<IServiceEmail> Email) c,
            Mock<IParentRepository> parents, MailPaiementRefuseService service, bool promotion = false) =>
            c.Controleur.EnvoyerAUnParent(
                IdModele, new ModelesMailController.EnvoiParentRequest { Destinataire = "parent@exemple.invalid", Promotion = promotion },
                c.Email.Object, Mock.Of<IBannissementRepository>(), Boites().Object, Mock.Of<IEnvoiAutomatiqueRepository>(),
                Mock.Of<IJetonDesabonnement>(), parents.Object, service, CancellationToken.None, depuis: "support");

        private static Task<IActionResult> Apercu(
            ModelesMailController controleur, Mock<IParentRepository> parents, MailPaiementRefuseService service, string? destinataire) =>
            controleur.Apercu(
                IdModele,
                new ServiceEmail(Options.Create(new OptionsEmail()), NullLogger<ServiceEmail>.Instance),
                Mock.Of<IEnvoiBilansService>(), Boites().Object, parents.Object, service, CancellationToken.None,
                signature: true, depuis: "support", destinataire: destinataire);

        private static object? Champ(object valeur, string nom) => valeur.GetType().GetProperty(nom)?.GetValue(valeur);

        [Fact]
        public async Task Envoye_a_un_parent_le_bouton_mene_a_sa_facture_Stripe_et_tout_est_rempli()
        {
            var c = Controleur();

            var r = await Envoyer(c, Parents(Parent15()), Service(FactureOuverte(), DateTime.UtcNow.AddDays(-1)));

            var ok = Assert.IsType<OkObjectResult>(r);
            Assert.Null(Champ(ok.Value!, "avertissement"));
            var html = Assert.Single(c.Envois)[HtmlComplet.Cle];
            Ecrire("manuel-envoi-avec-facture.html", html);
            Assert.Contains("href=\"https://invoice.stripe.com/i/acct_test/test_facture?s=ap&amp;x=1\"", html);
            Assert.Contains("29,90 €", html);
            Assert.Contains("Duo", html);
            Assert.Contains("Zo&#233; &lt;b&gt;&amp;&lt;/b&gt;", html);
            Assert.DoesNotContain("<b>&</b>", html);
            Assert.DoesNotContain("{{", html);
        }

        [Fact]
        public async Task Envoye_a_un_parent_sans_facture_ouverte_part_avec_le_forfait_et_le_dit()
        {
            var c = Controleur();

            var r = await Envoyer(c, Parents(Parent15()), Service(null));

            var ok = Assert.IsType<OkObjectResult>(r);
            Assert.Contains("Aucune facture impayée", (string)Champ(ok.Value!, "avertissement")!);
            var html = Assert.Single(c.Envois)[HtmlComplet.Cle];
            Assert.Contains($"href=\"{Forfait}\"", html);
            Assert.DoesNotContain("href=\"\"", html);
            Assert.DoesNotContain("{{", html);
        }

        [Fact]
        public async Task Une_adresse_qui_n_est_pas_celle_d_un_parent_est_refusee_sans_envoi()
        {
            var c = Controleur();

            var r = await Envoyer(c, Parents(null), Service(FactureOuverte()));

            var refus = Assert.IsType<BadRequestObjectResult>(r);
            Assert.Equal("parent_inconnu", Champ(refus.Value!, "code"));
            Assert.Empty(c.Envois);
        }

        [Fact]
        public async Task L_apercu_avec_un_parent_choisi_montre_ses_vraies_valeurs()
        {
            var c = Controleur();

            var r = await Apercu(c.Controleur, Parents(Parent15()), Service(FactureOuverte(), DateTime.UtcNow), "parent@exemple.invalid");

            var html = Assert.IsType<ContentResult>(r).Content!;
            Ecrire("manuel-apercu-avec-facture.html", html);
            Assert.Contains("test_facture?s=ap&amp;x=1", html);
            Assert.Contains("Zo&#233;", html);
            Assert.DoesNotContain("Camille", html);
            Assert.DoesNotContain("Aperçu admin", html);
            Assert.DoesNotContain("{{", html);
        }

        [Fact]
        public async Task L_apercu_sans_facture_ouverte_porte_un_bandeau_pour_l_admin()
        {
            var c = Controleur();

            var r = await Apercu(c.Controleur, Parents(Parent15()), Service(null), "parent@exemple.invalid");

            var html = Assert.IsType<ContentResult>(r).Content!;
            Ecrire("manuel-apercu-sans-facture.html", html);
            Assert.Contains("Aperçu admin", html);
            Assert.Contains("Aucune facture impay", html);
            Assert.Contains($"href=\"{Forfait}\"", html);
        }

        [Fact]
        public async Task L_apercu_sans_parent_choisi_garde_les_valeurs_d_exemple()
        {
            var c = Controleur();
            var parents = Parents(Parent15());

            var r = await Apercu(c.Controleur, parents, Service(FactureOuverte()), null);

            var html = Assert.IsType<ContentResult>(r).Content!;
            Assert.Contains("Camille", html);
            Assert.DoesNotContain("Aperçu admin", html);
            parents.Verify(p => p.GetParentByMailAsync(It.IsAny<string>()), Times.Never);
        }

        // ------------------------------------------------- contrôle d'Ismail (04/12/2026)

        public static TheoryData<Exception> Pannes => new()
        {
            new StripeException("panne Stripe"),
            new HttpRequestException("réseau coupé"),
            new TaskCanceledException("délai du client HTTP dépassé"),
        };

        [Theory]
        [MemberData(nameof(Pannes))]
        public async Task Stripe_en_panne_retombe_sur_sans_facture(Exception panne)
        {
            var lues = await Service(null, factures: new FacturesFactices(FactureOuverte(), panne)).VariablesPourParentAsync(Parent15());

            Assert.False(lues.FactureOuverte);
            Assert.Contains("n’ont pas pu être lues", lues.Avertissement);
            Assert.Contains("Mon compte › Forfait", lues.Avertissement);
            Assert.Equal(Forfait, lues.Variables["lienReglement"].Lien);
        }

        [Fact]
        public async Task Stripe_trop_lent_coupe_au_delai_et_retombe_sur_sans_facture()
        {
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            var lues = await Service(null, factures: new FacturesFactices(FactureOuverte(), traine: true)).VariablesPourParentAsync(Parent15());

            Assert.True(chrono.Elapsed < TimeSpan.FromSeconds(3), $"attendu ~200 ms, mesuré {chrono.Elapsed}");
            Assert.False(lues.FactureOuverte);
            Assert.Equal(Forfait, lues.Variables["lienReglement"].Lien);
        }

        [Fact]
        public async Task Le_delai_Stripe_par_defaut_est_court()
        {
            var service = new MailPaiementRefuseService(
                Mock.Of<IAbonnementRepository>(), Mock.Of<IModeleMailRepository>(), Mock.Of<IComposeurModeleMail>(),
                Mock.Of<IServiceEmail>(), Mock.Of<IEnvoiAutomatiqueRepository>(), Options.Create(new OptionsStripe()),
                NullLogger<MailPaiementRefuseService>.Instance);
            Assert.Equal(TimeSpan.FromSeconds(5), service.DelaiStripe);
            await Task.CompletedTask;
        }

        [Fact]
        public async Task Une_annulation_par_l_admin_n_est_pas_avalee()
        {
            using var annule = new CancellationTokenSource();
            annule.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                Service(null, factures: new FacturesFactices(FactureOuverte(), traine: true)).VariablesPourParentAsync(Parent15(), annule.Token));
        }

        [Fact]
        public async Task Envoye_a_un_parent_quand_Stripe_est_en_panne_part_avec_le_forfait_et_le_dit()
        {
            var c = Controleur();

            var r = await Envoyer(c, Parents(Parent15()),
                Service(null, factures: new FacturesFactices(FactureOuverte(), new HttpRequestException("réseau coupé"))));

            var ok = Assert.IsType<OkObjectResult>(r);
            Assert.Contains("n’ont pas pu être lues", (string)Champ(ok.Value!, "avertissement")!);
            var html = Assert.Single(c.Envois)[HtmlComplet.Cle];
            Assert.Contains($"href=\"{Forfait}\"", html);
            Assert.DoesNotContain("{{", html);
        }

        [Fact]
        public async Task Avec_Promotion_coche_un_template_paiement_refuse_est_refuse_sans_envoi()
        {
            var c = Controleur();
            var factures = new FacturesFactices(FactureOuverte());
            var parents = Parents(Parent15());

            var r = await Envoyer(c, parents, Service(null, factures: factures), promotion: true);

            var refus = Assert.IsType<BadRequestObjectResult>(r);
            Assert.Equal("refus_avec_promotion", Champ(refus.Value!, "code"));
            Assert.Empty(c.Envois);
            Assert.Equal(0, factures.Appels);
        }

        [Fact]
        public async Task Un_template_sans_ces_variables_lit_le_parent_pour_son_prenom_mais_jamais_Stripe()
        {
            var c = Controleur("<!DOCTYPE html><html><body><p>Bonjour {{prenom}}, une information.</p></body></html>\n" + HtmlComplet.Marqueur);
            var factures = new FacturesFactices(FactureOuverte());
            var parents = Parents(Parent15());

            var r = await Envoyer(c, parents, Service(null, factures: factures));

            Assert.IsType<OkObjectResult>(r);
            var html = Assert.Single(c.Envois)[HtmlComplet.Cle];

            // « BONJOUR + PRÉNOM » À L'ENVOI MANUEL (Min's, 04/12/2026) : le parent est lu UNE fois, pour son prénom
            // seulement ; Stripe n'est jamais appelé.
            Assert.Contains("Bonjour Zo&#233;", html);
            parents.Verify(p => p.GetParentByMailAsync(It.IsAny<string>()), Times.Once);
            Assert.Equal(0, factures.Appels);
        }

        // ------------------------------------------- « Bonjour + prénom » à l'envoi manuel (Min's, 04/12/2026)

        private const string RetourEssai = "Bonjour {{prenom}},\n\nMerci d'avoir essayé Mimia.";

        private static Parent ParentPrenom(string? prenom) => new() { Id = 16, Prenom = prenom, Mail = "parent@exemple.invalid" };

        private static string Tout(IDictionary<string, string> valeurs) => string.Join("\n", valeurs.Values);

        [Theory]
        [InlineData("  camille ", "Bonjour Camille,")]
        [InlineData("jean-pierre", "Bonjour Jean-Pierre,")]
        public async Task Envoye_a_un_parent_inscrit_le_mail_dit_bonjour_et_son_prenom(string prenom, string attendu)
        {
            var c = Controleur(RetourEssai);

            var r = await Envoyer(c, Parents(ParentPrenom(prenom)), Service(null));

            Assert.IsType<OkObjectResult>(r);
            var tout = Tout(Assert.Single(c.Envois));
            Assert.Contains(attendu, tout);
            Assert.DoesNotContain("{{", tout);
        }

        [Theory]
        [InlineData(true, null)]
        [InlineData(true, "   ")]
        [InlineData(false, null)]
        public async Task Sans_prenom_connu_le_mail_dit_bonjour_virgule(bool parentInscrit, string? prenom)
        {
            var c = Controleur(RetourEssai);

            var r = await Envoyer(c, Parents(parentInscrit ? ParentPrenom(prenom) : null), Service(null));

            Assert.IsType<OkObjectResult>(r);
            var tout = Tout(Assert.Single(c.Envois));
            Assert.Contains("Bonjour,", tout);
            Assert.DoesNotContain("Bonjour ,", tout);
            Assert.DoesNotContain("{{", tout);
        }

        [Theory]
        [InlineData("parent@exemple.invalid", true, "Bonjour Camille-Rose,")]
        [InlineData("inconnu@exemple.invalid", false, "Bonjour,")]
        [InlineData(null, false, "Bonjour Camille,")]
        public async Task L_apercu_montre_le_prenom_du_parent_saisi(string? destinataire, bool inscrit, string attendu)
        {
            var c = Controleur(RetourEssai);

            var r = await Apercu(c.Controleur, Parents(inscrit ? ParentPrenom("camille-rose") : null), Service(null), destinataire);

            var html = Assert.IsType<ContentResult>(r).Content!;
            Assert.Contains(attendu, html);
            Assert.DoesNotContain("Bonjour ,", html);
            Assert.DoesNotContain("{{", html);
        }
    }
}
