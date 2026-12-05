using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LA FIN D'ESSAI QUAND LE TEMPS EST ÉPUISÉ (Min's, 05/12/2026, 4622) : cas figés du brief, sans base ni envoi réel.
    /// Seuil 181/180/0 s, une seule fois (journal), concurrence, abonné / déjà reçu, ESSAI10 déjà utilisé, consentement
    /// oui/non (+ interrupteur), code éteint/expiré, pas de double bloc, modèle éteint, alerte de quota d'un essai.
    /// `MIMIA_TEST_RENDU=<dossier>` : écrit l'aperçu réel (gabarit compris) avec et sans bloc, pour les captures.
    /// </summary>
    [Collection("BlocSansConsentement")]
    public class EssaiTempsEpuiseTests
    {
        private const int ParentId = 501;
        private static readonly DateTime FinDecembre = new(2026, 12, 31, 22, 59, 59, DateTimeKind.Utc);

        // ------------------------------------------------------------------ seuil

        [Theory]
        [InlineData(181, false)]
        [InlineData(180, true)]
        [InlineData(179, true)]
        [InlineData(0, true)]
        [InlineData(1800, false)]
        public void Seuil_trois_minutes_zero_compris(int reste, bool attendu) =>
            Assert.Equal(attendu, CodeModeleMail.EssaiPresqueEpuise(reste));

        [Fact]
        public void Le_code_est_un_courriel_sur_evenement_de_service()
        {
            Assert.True(CodeModeleMail.SurEvenement(CodeModeleMail.EssaiTempsEpuise));
            Assert.True(CodeModeleMail.EstRelieAUnEnvoi(CodeModeleMail.EssaiTempsEpuise));
            Assert.False(CodeModeleMail.EnvoiGenerique(CodeModeleMail.EssaiTempsEpuise));
            Assert.False(CodeModeleMail.SeRestreintParGroupes(CodeModeleMail.EssaiTempsEpuise));
            Assert.Null(CodeModeleMail.Categorie(CodeModeleMail.EssaiTempsEpuise));
            Assert.NotNull(CodeModeleMail.DestinatairesFixes(CodeModeleMail.EssaiTempsEpuise));
        }

        // ------------------------------------------------------------------ banc

        private const string Texte =
            "Bonjour {{prenom}},\n\n"
            + "Le temps d’essai offert est maintenant écoulé. Merci d’avoir fait découvrir Mimia à votre enfant !\n\n"
            + "S’il souhaite continuer, il garde le même professeur, qui se souvient de tout ce qu’ils ont vu "
            + "ensemble. Il reprendra exactement là où il s’est arrêté, à son rythme.\n\n"
            + "[[Voir les formules]]({{lienTarifs}})\n\n"
            + "Une question ? Envoyez-nous un message à {{lienSupport}}.\n\n"
            + "À bientôt,\nL’équipe Mimia";

        private sealed record Envoi(string Destinataire, string Sujet, IDictionary<string, string> Valeurs);

        private sealed class SessionFactice(List<Envoi> envois, Func<bool>? reussit = null) : ISessionEnvoi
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
                if (reussit is not null && !reussit()) return Task.FromResult(false);
                lock (envois) envois.Add(new Envoi(destinataire, sujet, new Dictionary<string, string>(valeurs)));
                Envoyes++;
                return Task.FromResult(true);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        private sealed class Banc
        {
            public required MailEssaiTempsEpuiseService Service { get; init; }
            public required List<Envoi> Envois { get; init; }
            public required Mock<IEnvoiAutomatiqueRepository> Journal { get; init; }
            public required HashSet<string> Cles { get; init; }
        }

        private static CodePromoInfo Essai10(bool actif = true, DateTime? expire = null) => new()
        {
            Id = 3, Code = "ESSAI10", Actif = actif, ExpireLe = expire ?? FinDecembre, Pourcentage = 10,
            Duree = DureeCodePromo.UneFois, Portee = PorteeCodePromo.Essai,
        };

        private static DiffusionService Diffusion()
        {
            var services = new ServiceCollection();
            services.AddScoped(_ => Mock.Of<IEnvoiAutomatiqueRepository>());
            services.AddSingleton(Mock.Of<IServiceEmail>());
            return new DiffusionService(
                services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                new JetonDesabonnement(
                    new ConfigurationBuilder().AddInMemoryCollection(
                        new Dictionary<string, string?> { ["Courrier:CleDesabonnement"] = "cle-de-test-uniquement-0123456789" }).Build(),
                    Mock.Of<Microsoft.Extensions.Hosting.IHostEnvironment>(h => h.EnvironmentName == "Production"),
                    Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                    NullLogger<JetonDesabonnement>.Instance),
                NullLogger<DiffusionService>.Instance);
        }

        private static Banc Construire(
            bool consenti = true,
            CodePromoInfo? code = null,
            bool sansCode = false,
            bool dejaUtilise = false,
            bool enEssai = true,
            bool actif = true,
            bool concerne = true,
            string texte = Texte,
            Func<bool>? reussit = null)
        {
            var modeles = new Mock<IModeleMailRepository>();
            modeles.Setup(m => m.GetParCodeAsync(CodeModeleMail.EssaiTempsEpuise, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ModeleMailDetail
                {
                    Id = 30, Code = CodeModeleMail.EssaiTempsEpuise, Nature = NatureModeleMail.Automatique, Nom = "Fin d’essai : temps épuisé",
                    Sujet = "Votre essai Mimia est terminé", Titre = "Votre essai Mimia est terminé", Texte = texte, Actif = actif,
                });
            modeles.Setup(m => m.GetPiecesAsync(30, It.IsAny<CancellationToken>())).ReturnsAsync([]);

            // LE JOURNAL : un vrai index unique en mémoire (clé déjà prise → null), comme la base.
            var cles = new HashSet<string>();
            var journal = new Mock<IEnvoiAutomatiqueRepository>();
            journal.Setup(j => j.GetEssaiTempsEpuiseAsync(ParentId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => concerne && !cles.Contains($"parent:{ParentId}")
                    ? new DestinataireAutomatique(ParentId, "parent@exemple.invalid", "Camille", 77)
                    : null);
            journal.Setup(j => j.EstDesabonneAsync(ParentId, CategorieDesabonnement.Diffusion, It.IsAny<CancellationToken>()))
                .ReturnsAsync(!consenti);
            journal.Setup(j => j.ReserverAsync(CodeModeleMail.EssaiTempsEpuise, ParentId, It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string _, int _, string? cle, DateTime _, CancellationToken _) =>
                {
                    lock (cles) return cles.Add(cle!) ? 1 : (int?)null;
                });

            var lu = sansCode ? null : code ?? Essai10();
            var table = new Mock<ICodesPromoRepository>();
            table.Setup(t => t.TrouverAsync("ESSAI10", It.IsAny<CancellationToken>())).ReturnsAsync(lu);
            table.Setup(t => t.DejaUtiliseAsync(It.IsAny<int>(), ParentId, It.IsAny<CancellationToken>())).ReturnsAsync(dejaUtilise);
            table.Setup(t => t.EstEnEssaiAsync(ParentId, It.IsAny<CancellationToken>())).ReturnsAsync(enEssai);
            var codes = new CodePromoMailService(table.Object, Mock.Of<IAbonnementRepository>(), NullLogger<CodePromoMailService>.Instance)
            {
                Maintenant = () => new DateTime(2026, 12, 5, 19, 0, 0, DateTimeKind.Utc),
            };

            var envois = new List<Envoi>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.OuvrirSession()).Returns(() => new SessionFactice(envois, reussit));

            // EN ÉCHEC, la clé est rendue (v2) : elle sort de l'index unique, comme le fait le dépôt.
            journal.Setup(j => j.LibererApresEchecAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(() =>
                {
                    lock (cles) cles.Remove($"parent:{ParentId}");
                    return Task.CompletedTask;
                });

            var service = new MailEssaiTempsEpuiseService(
                modeles.Object, journal.Object, codes, table.Object, new ComposeurModeleMail(Diffusion()), email.Object,
                Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }), NullLogger<MailEssaiTempsEpuiseService>.Instance);

            return new Banc { Service = service, Envois = envois, Journal = journal, Cles = cles };
        }

        private static int Compter(string texte, string motif)
        {
            var n = 0;
            for (var i = texte.IndexOf(motif, StringComparison.Ordinal); i >= 0; i = texte.IndexOf(motif, i + motif.Length, StringComparison.Ordinal)) n++;
            return n;
        }

        private static string Corps(Envoi e) => e.Valeurs["corpsMessage"];

        // ------------------------------------------------------------------ cas figés

        [Fact]
        public async Task Consentement_oui_le_bloc_ESSAI10_est_dans_le_mail()
        {
            var b = Construire(consenti: true);
            Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));

            var envoi = Assert.Single(b.Envois);
            Assert.Equal("parent@exemple.invalid", envoi.Destinataire);
            Assert.Equal(1, Compter(Corps(envoi), "<!--mimia:bloc-code-promo-->"));
            Assert.Contains("ESSAI10", Corps(envoi));
            Assert.Contains("POUR CONTINUER AVEC SON PROFESSEUR", Corps(envoi));
            Assert.Contains("10&#160;% sur le premier mois", Corps(envoi));
            // La ligne sous le ticket (Min's 4631) : « 10 % de réduction sur le premier mois ».
            Assert.Contains("10&#160;% de r&#233;duction sur le premier mois", Corps(envoi));
            Assert.DoesNotContain("seule facture", Corps(envoi));
            Assert.Contains("/tarifs?code=ESSAI10", Corps(envoi));
            Assert.Contains("Bonjour Camille", Corps(envoi));
            // Le bloc avant « À bientôt », après le bouton principal.
            Assert.True(Corps(envoi).IndexOf("<!--mimia:bloc-code-promo-->", StringComparison.Ordinal)
                        < Corps(envoi).IndexOf("&#192; bient&#244;t", StringComparison.Ordinal));
            Assert.True(Corps(envoi).IndexOf("Voir les formules", StringComparison.Ordinal)
                        < Corps(envoi).IndexOf("<!--mimia:bloc-code-promo-->", StringComparison.Ordinal));
            Assert.DoesNotContain("{{", Corps(envoi));
            Assert.DoesNotContain("répondez", Corps(envoi), StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"parent:{ParentId}", b.Cles);
            b.Journal.Verify(j => j.MarquerAsync(1, StatutEnvoiAutomatique.Envoye, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Consentement_non_mail_de_service_sans_code_ni_remise()
        {
            var b = Construire(consenti: false);
            Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));

            var envoi = Assert.Single(b.Envois);
            Assert.Equal(0, Compter(Corps(envoi), "<!--mimia:bloc-code-promo-->"));
            Assert.DoesNotContain("ESSAI10", Corps(envoi) + envoi.Sujet);
            Assert.DoesNotContain("%", envoi.Sujet + envoi.Valeurs["titreMessage"]);
            Assert.DoesNotContain("10&#160;%", Corps(envoi));
            Assert.Contains("Voir les formules", Corps(envoi));
            Assert.Contains("support@mimia.fr", Corps(envoi));
        }

        [Fact]
        public async Task Interrupteur_bloc_pour_tous_meme_sans_consentement()
        {
            MailEssaiTempsEpuiseService.BlocSansConsentement = true;
            try
            {
                var b = Construire(consenti: false);
                Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));
                Assert.Equal(1, Compter(Corps(Assert.Single(b.Envois)), "<!--mimia:bloc-code-promo-->"));
            }
            finally
            {
                MailEssaiTempsEpuiseService.BlocSansConsentement = false;
            }
        }

        [Fact]
        public async Task Une_seule_fois_par_parent()
        {
            var b = Construire();
            Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));
            Assert.Equal(ResultatEssaiTempsEpuise.NonConcerne, await b.Service.EnvoyerAsync(ParentId));
            Assert.Equal(ResultatEssaiTempsEpuise.NonConcerne, await b.Service.EnvoyerAsync(ParentId));
            Assert.Single(b.Envois);
        }

        [Fact]
        public async Task Concurrence_deux_decomptes_en_meme_temps_un_seul_mail()
        {
            // Les deux lisent « pas encore reçu » avant que l'un ait réservé : seul l'index unique du journal départage.
            var b = Construire();
            b.Journal.Setup(j => j.GetEssaiTempsEpuiseAsync(ParentId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DestinataireAutomatique(ParentId, "parent@exemple.invalid", "Camille", 77));

            var resultats = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => b.Service.EnvoyerAsync(ParentId))));

            Assert.Single(b.Envois);
            Assert.Equal(1, resultats.Count(r => r == ResultatEssaiTempsEpuise.Envoye));
        }

        [Fact]
        public async Task Abonne_ou_deja_recu_ou_periode_d_essai_deja_partie_rien_ne_part()
        {
            // Le dépôt rend null : formule payante, « temps épuisé » ou « Période d’essai » déjà au journal, adresse bannie.
            var b = Construire(concerne: false);
            Assert.Equal(ResultatEssaiTempsEpuise.NonConcerne, await b.Service.EnvoyerAsync(ParentId));
            Assert.Empty(b.Envois);
            Assert.Empty(b.Cles);
        }

        [Fact]
        public async Task ESSAI10_deja_utilise_par_le_parent_rien_ne_part()
        {
            var b = Construire(dejaUtilise: true);
            Assert.Equal(ResultatEssaiTempsEpuise.CodeDejaUtilise, await b.Service.EnvoyerAsync(ParentId));
            Assert.Empty(b.Envois);
            Assert.Empty(b.Cles);
        }

        [Theory]
        [InlineData("eteint")]
        [InlineData("expire")]
        [InlineData("absent")]
        public async Task Code_eteint_expire_ou_absent_mail_sans_bloc(string cas)
        {
            var b = cas switch
            {
                "eteint" => Construire(code: Essai10(actif: false)),
                "expire" => Construire(code: Essai10(expire: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc))),
                _ => Construire(sansCode: true),
            };

            Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));
            var envoi = Assert.Single(b.Envois);
            Assert.Equal(0, Compter(Corps(envoi), "<!--mimia:bloc-code-promo-->"));
            Assert.DoesNotContain("ESSAI10", Corps(envoi));
        }

        [Fact]
        public async Task Parent_plus_en_essai_pour_le_code_mail_sans_bloc()
        {
            // ESSAI10 est réservé aux parents en essai : s'il ne peut pas l'utiliser, pas de bloc (le mail de service part).
            var b = Construire(enEssai: false);
            Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));
            Assert.Equal(0, Compter(Corps(Assert.Single(b.Envois)), "<!--mimia:bloc-code-promo-->"));
        }

        [Fact]
        public async Task Texte_qui_emploie_deja_code_promo_pas_de_double_bloc()
        {
            var b = Construire(texte: "Bonjour {{prenom}},\n\nVotre code : **{{code_promo}}** ({{remise}} {{duree_remise}}).\n\nÀ bientôt,\nL’équipe Mimia");
            Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));
            var corps = Corps(Assert.Single(b.Envois));
            Assert.Equal(0, Compter(corps, "<!--mimia:bloc-code-promo-->"));
            Assert.Equal(1, Compter(corps, "ESSAI10"));
            Assert.Contains("10&#160;%", corps);
        }

        [Fact]
        public async Task Texte_avec_variables_du_code_sans_consentement_elles_restent_vides()
        {
            var b = Construire(consenti: false, texte: "Bonjour {{prenom}},\n\nCode : {{code_promo}}.\n\nÀ bientôt,\nL’équipe Mimia");
            Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));
            var corps = Corps(Assert.Single(b.Envois));
            Assert.DoesNotContain("ESSAI10", corps);
            Assert.DoesNotContain("{{", corps);
        }

        [Fact]
        public async Task Modele_eteint_rien_ne_part_et_rien_n_est_note()
        {
            var b = Construire(actif: false);
            Assert.Equal(ResultatEssaiTempsEpuise.Eteint, await b.Service.EnvoyerAsync(ParentId));
            Assert.Empty(b.Envois);
            Assert.Empty(b.Cles);
        }

        // ------------------------------------------------------------------ v2 (Ismail)

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task V2_une_seule_question_et_support_en_lien_mailto(bool consenti)
        {
            var b = Construire(consenti: consenti);
            Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));
            var corps = Corps(Assert.Single(b.Envois));

            Assert.Equal(consenti ? 1 : 0, Compter(corps, "<!--mimia:bloc-code-promo-->"));
            Assert.Equal(1, Compter(corps, "Une question ?"));
            Assert.Equal(1, Compter(corps, "href=\"mailto:support@mimia.fr\""));
            Assert.Equal(1, Compter(corps, ">support@mimia.fr</a>"));
            Assert.DoesNotContain("{{", corps);
        }

        [Fact]
        public void V2_le_bloc_des_autres_courriels_garde_sa_question()
        {
            var promo = new Dictionary<string, ValeurVariable> { ["code_promo"] = new("ESSAI10") };
            Assert.Contains("Une question ?", BlocCodePromo.Composer(CodeModeleMail.FinEssai, promo, "https://mimia.fr"));
            Assert.DoesNotContain("Une question ?", BlocCodePromo.Composer(CodeModeleMail.EssaiTempsEpuise, promo, "https://mimia.fr"));
            Assert.Contains("Code à saisir au moment du paiement.</p>", BlocCodePromo.Composer(CodeModeleMail.EssaiTempsEpuise, promo, "https://mimia.fr"));
        }

        [Fact]
        public async Task V2_envoi_en_echec_la_cle_est_rendue_et_le_decompte_suivant_retente()
        {
            var tentatives = 0;
            var b = Construire(reussit: () => ++tentatives > 1);

            Assert.Equal(ResultatEssaiTempsEpuise.Echec, await b.Service.EnvoyerAsync(ParentId));
            b.Journal.Verify(j => j.LibererApresEchecAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            b.Journal.Verify(j => j.MarquerAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.Empty(b.Cles);
            Assert.Empty(b.Envois);

            Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));
            Assert.Single(b.Envois);
            b.Journal.Verify(j => j.MarquerAsync(1, StatutEnvoiAutomatique.Envoye, It.IsAny<CancellationToken>()), Times.Once);

            // Parti une fois : plus rien ensuite.
            Assert.Equal(ResultatEssaiTempsEpuise.NonConcerne, await b.Service.EnvoyerAsync(ParentId));
            Assert.Single(b.Envois);
        }

        // ------------------------------------------------------------------ alerte de quota d'un essai

        private static AlerteQuotaService Alerte(bool essai, Mock<IMailEssaiTempsEpuiseService> mail, Mock<IServiceEmail> email)
        {
            var eleves = new Mock<IEleveService>();
            eleves.Setup(e => e.GetEleveByIdAsync(12)).ReturnsAsync(new Eleve { Id = 12, ParentId = ParentId });
            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.GetEtatQuotaAsync(ParentId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new EtatQuota { EstEssai = essai, OffreLibelle = essai ? "Essai" : "Solo", PeriodeFin = FinDecembre });
            var parents = new Mock<IParentService>();
            parents.Setup(p => p.GetParentByIdAsync(ParentId)).ReturnsAsync(new Parent { Id = ParentId, Mail = "parent@exemple.invalid" });

            return new AlerteQuotaService(abonnements.Object, eleves.Object, parents.Object, email.Object,
                Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }), NullLogger<AlerteQuotaService>.Instance, mail.Object);
        }

        [Fact]
        public async Task Alerte_d_un_essai_envoie_temps_epuise_et_jamais_le_mail_de_quota()
        {
            var mail = new Mock<IMailEssaiTempsEpuiseService>();
            mail.Setup(m => m.EnvoyerAsync(ParentId, It.IsAny<CancellationToken>())).ReturnsAsync(ResultatEssaiTempsEpuise.Envoye);
            var email = new Mock<IServiceEmail>();

            Assert.True(await Alerte(true, mail, email).PrevenirAsync(12));
            mail.Verify(m => m.EnvoyerAsync(ParentId, It.IsAny<CancellationToken>()), Times.Once);
            email.Verify(e => e.EnvoyerAsync(It.IsAny<string>(), It.IsAny<string>(), "quota",
                It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Alerte_d_une_formule_payante_inchangee()
        {
            var mail = new Mock<IMailEssaiTempsEpuiseService>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.EnvoyerAsync(It.IsAny<string>(), It.IsAny<string>(), "quota",
                It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            Assert.True(await Alerte(false, mail, email).PrevenirAsync(12));
            mail.Verify(m => m.EnvoyerAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            email.Verify(e => e.EnvoyerAsync("parent@exemple.invalid", It.IsAny<string>(), "quota",
                It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // ------------------------------------------------------------------ rendus pour les captures

        [Fact]
        public async Task Rendus_pour_les_captures()
        {
            var sortie = Environment.GetEnvironmentVariable("MIMIA_TEST_RENDU");
            if (string.IsNullOrWhiteSpace(sortie)) return;

            var rendu = new ServiceEmail(Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }), NullLogger<ServiceEmail>.Instance);
            foreach (var (nom, consenti) in new[] { ("avec-bloc", true), ("sans-bloc", false) })
            {
                var b = Construire(consenti: consenti);
                Assert.Equal(ResultatEssaiTempsEpuise.Envoye, await b.Service.EnvoyerAsync(ParentId));
                var envoi = Assert.Single(b.Envois);
                var html = await rendu.RendreAsync(envoi.Sujet, "diffusion", envoi.Valeurs);
                File.WriteAllText(Path.Combine(sortie, $"essai-temps-epuise-{nom}.html"), html);
            }
        }
    }

    [CollectionDefinition("BlocSansConsentement", DisableParallelization = true)]
    public class CollectionBlocSansConsentement;
}
