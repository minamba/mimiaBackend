using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// L'HEURE OFFERTE AU PREMIER AVIS (Min's, 07/12/2026, 5256) : cas figés de la tâche, sans base SQL ni envoi réel.
    /// Le VRAI contrôleur d'avis et le VRAI dépôt d'avis sur un contexte en mémoire ; « Ajuster les heures » simulé (on
    /// vérifie qu'il est appelé avec 60 min et le motif fixe). `MIMIA_TEST_RENDU=<dossier>` écrit le courriel composé.
    /// </summary>
    public class CadeauAvisTests
    {
        private const int ParentId = 701;
        private static readonly DateTime FinPeriode = new(2027, 1, 5, 23, 0, 0, DateTimeKind.Utc); // 06/01 00:00 Paris

        private sealed record Envoi(string Destinataire, string Sujet, IDictionary<string, string> Valeurs);

        private sealed class SessionFactice(List<Envoi> envois, bool echoue) : ISessionEnvoi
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
                if (echoue) throw new InvalidOperationException("SMTP en panne (test)");
                lock (envois) envois.Add(new Envoi(destinataire, sujet, new Dictionary<string, string>(valeurs)));
                Envoyes++;
                return Task.FromResult(true);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        private sealed class Banc
        {
            public required Func<ContexteEnMemoire> Contexte { get; init; }
            public required Mock<IAbonnementRepository> Abonnements { get; init; }
            public required List<Envoi> Envois { get; init; }
            public required HashSet<string> Cles { get; init; }
            public bool AbonnementEnCours { get; set; } = true;
            public bool MailEchoue { get; set; }
            public bool ModeleActif { get; set; } = true;

            public int Credits => Abonnements.Invocations.Count(i => i.Method.Name == nameof(IAbonnementRepository.AjusterHeuresAsync));
            public int CreditsReussis { get; set; }
            /// <summary>Joué PENDANT « Ajuster les heures » (2e onglet admin, double clic…), une seule fois.</summary>
            public Func<Task>? PendantLeCredit { get; set; }
            public bool CreditPlante { get; set; }

            public CadeauAvisService Service(SchoolWebAppDatabaseContext ctx)
            {
                var modeles = new Mock<IModeleMailRepository>();
                modeles.Setup(m => m.GetParCodeAsync(CodeModeleMail.AvisCadeau, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(() => new ModeleMailDetail
                    {
                        Id = 40, Code = CodeModeleMail.AvisCadeau, Nature = NatureModeleMail.Automatique, Nom = "Avis : 1 h cadeau",
                        Sujet = SchoolWebApp.Dal.Seed.ModeleAvisCadeau.Sujet, Titre = SchoolWebApp.Dal.Seed.ModeleAvisCadeau.Titre,
                        Texte = SchoolWebApp.Dal.Seed.ModeleAvisCadeau.Html.Replace("\r\n", "\n"), Actif = ModeleActif,
                    });
                modeles.Setup(m => m.GetPiecesAsync(40, It.IsAny<CancellationToken>())).ReturnsAsync([]);

                var journal = new Mock<IEnvoiAutomatiqueRepository>();
                journal.Setup(j => j.ReserverAsync(CodeModeleMail.AvisCadeau, It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((string _, int _, string? cle, DateTime _, CancellationToken _) =>
                    {
                        lock (Cles) return Cles.Add(cle!) ? 1 : (int?)null;
                    });

                var email = new Mock<IServiceEmail>();
                email.Setup(e => e.OuvrirSession()).Returns(() => new SessionFactice(Envois, MailEchoue));

                return new CadeauAvisService(ctx, Abonnements.Object, modeles.Object, journal.Object,
                    new ComposeurModeleMail(Diffusion()), email.Object, NullLogger<CadeauAvisService>.Instance);
            }
        }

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

        private static Banc Construire()
        {
            var fabrique = ContexteEnMemoire.Fabrique();
            using (var ctx = fabrique())
            {
                ctx.Parents.Add(new SchoolWebApp.Dal.Entities.Parent
                {
                    Id = ParentId, IdentityUserId = "u-701", Prenom = "Camille", Mail = "parent@exemple.invalid",
                    DateCreation = DateTime.UtcNow,
                });
                ctx.SaveChanges();
            }

            Banc? banc = null;
            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.AjusterHeuresAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(async () =>
                {
                    if (banc!.PendantLeCredit is { } pendant)
                    {
                        banc.PendantLeCredit = null;
                        await pendant();
                    }
                    if (banc.CreditPlante) throw new InvalidOperationException("Ajuster les heures en panne (test)");
                    if (!banc.AbonnementEnCours) return null;
                    banc.CreditsReussis++;
                    return (EtatQuota?)new EtatQuota { PeriodeFin = FinPeriode, OffreLibelle = "Solo" };
                });

            banc = new Banc { Contexte = fabrique, Abonnements = abonnements, Envois = [], Cles = [] };
            return banc;
        }

        /// <summary>Le VRAI contrôleur, tel que la route PUT /avis l'appelle (parent connecté, pas d'enfant).</summary>
        private static async Task<int> Deposer(Banc b, int note, string? commentaire = "Très bien")
        {
            using var ctx = b.Contexte();
            var resolveur = new Mock<IChatContexteResolver>();
            resolveur.Setup(r => r.ResoudreParentAsync())
                .ReturnsAsync(new SchoolWebApp.Domain.Models.Parent { Id = ParentId, Mail = "parent@exemple.invalid" });
            var controleur = new AvisController(new AvisRepository(ctx), resolveur.Object, NullLogger<AvisController>.Instance);

            var reponse = await controleur.Deposer(
                new AvisController.AvisRequest(note, null, commentaire),
                Mock.Of<ITelegramService>(), Mock.Of<ICurrentUserAccessor>(), b.Service(ctx), CancellationToken.None);

            return reponse switch
            {
                Microsoft.AspNetCore.Mvc.ObjectResult o => o.StatusCode ?? 200,
                Microsoft.AspNetCore.Mvc.StatusCodeResult s => s.StatusCode,
                _ => -1,
            };
        }

        private static async Task Retirer(Banc b)
        {
            using var ctx = b.Contexte();
            await new AvisRepository(ctx).RetirerAsync(ParentId);
        }

        private static CadeauAvis? Ligne(Banc b)
        {
            using var ctx = b.Contexte();
            return ctx.CadeauxAvis.AsNoTracking().SingleOrDefault(c => c.ParentId == ParentId);
        }

        // ------------------------------------------------------------------ cas figés

        [Fact]
        public async Task Premiere_creation_credite_60_min_par_ajuster_les_heures_et_envoie_le_mail()
        {
            var b = Construire();
            Assert.Equal(200, await Deposer(b, 5));

            b.Abonnements.Verify(a => a.AjusterHeuresAsync(ParentId, 60, "Cadeau avis client", It.IsAny<CancellationToken>()), Times.Once);
            Assert.Equal(CadeauAvis.Credite, Ligne(b)!.Statut);
            Assert.NotNull(Ligne(b)!.CrediteLe);

            var envoi = Assert.Single(b.Envois);
            Assert.Equal("parent@exemple.invalid", envoi.Destinataire);
            Assert.Equal("Merci pour votre avis : 1 heure de cours vous est offerte 🎁", envoi.Sujet);
            var corps = envoi.Valeurs[HtmlComplet.Cle];
            Assert.Contains("Bonjour Camille,", corps);
            Assert.Contains("(</span></span><strong style=\"color:#FFFFFF\" class=\"cFFFFFF\">06/01</strong>", corps);
            Assert.Contains("href=\"https://mimia.fr/connexion?suite=%2Feleves\"", corps);
            Assert.Contains("support@mimia.fr", corps);
            Assert.DoesNotContain("{{", corps);
            Assert.DoesNotContain("répondez", corps, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("repondez", corps, StringComparison.OrdinalIgnoreCase);

            var dossier = Environment.GetEnvironmentVariable("MIMIA_TEST_RENDU");
            if (!string.IsNullOrWhiteSpace(dossier))
            {
                Directory.CreateDirectory(dossier);
                File.WriteAllText(Path.Combine(dossier, "mail-avis-cadeau.html"), corps);
                File.WriteAllText(Path.Combine(dossier, "mail-avis-cadeau-sujet.txt"), envoi.Sujet);
            }
        }

        [Fact]
        public async Task Modification_de_l_avis_ne_donne_rien_de_plus()
        {
            var b = Construire();
            await Deposer(b, 5);
            Assert.Equal(200, await Deposer(b, 2, "Finalement moyen"));
            Assert.Equal(200, await Deposer(b, 4, "Encore modifié"));

            Assert.Equal(1, b.Credits);
            Assert.Single(b.Envois);
        }

        [Fact]
        public async Task Suppression_puis_nouvel_avis_ne_donne_rien_de_plus()
        {
            var b = Construire();
            await Deposer(b, 5);
            await Retirer(b);
            Assert.Null(new AvisRepository(b.Contexte()).GetMonAvisAsync(ParentId).Result);

            Assert.Equal(200, await Deposer(b, 5, "Je le réécris"));
            await Retirer(b);
            Assert.Equal(200, await Deposer(b, 3, "Et encore"));

            Assert.Equal(1, b.Credits);
            Assert.Single(b.Envois);
            Assert.Equal(CadeauAvis.Credite, Ligne(b)!.Statut);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(5)]
        public async Task Toute_note_ouvre_droit_au_cadeau(int note)
        {
            var b = Construire();
            Assert.Equal(200, await Deposer(b, note, null));
            Assert.Equal(1, b.CreditsReussis);
            Assert.Single(b.Envois);
        }

        [Fact]
        public async Task Sans_abonnement_en_cours_pas_de_crash_cadeau_en_attente_puis_credite_depuis_l_admin()
        {
            var b = Construire();
            b.AbonnementEnCours = false;

            Assert.Equal(200, await Deposer(b, 4));
            Assert.Equal(CadeauAvis.EnAttente, Ligne(b)!.Statut);
            Assert.Equal(0, b.CreditsReussis);
            Assert.Empty(b.Envois);

            // Visible dans Admin › Avis.
            using (var ctx = b.Contexte())
            {
                var admin = Assert.Single(await new AvisRepository(ctx).GetPourRelectureAsync());
                Assert.Equal(CadeauAvis.EnAttente, admin.Cadeau);
                Assert.False(admin.Recompense);
            }

            // Une modification ne crédite toujours pas.
            await Deposer(b, 5, "modifié");
            Assert.Equal(0, b.CreditsReussis);

            // Toujours pas d'abonnement : « Créditer l'heure » ne fait rien.
            int avisId;
            using (var ctx = b.Contexte()) avisId = ctx.AvisClients.Single().Id;
            using (var ctx = b.Contexte()) Assert.False(await b.Service(ctx).CrediterEnAttenteAsync(avisId));

            // Le parent s'abonne : l'admin crédite, une seule fois.
            b.AbonnementEnCours = true;
            using (var ctx = b.Contexte()) Assert.True(await b.Service(ctx).CrediterEnAttenteAsync(avisId));
            using (var ctx = b.Contexte()) Assert.False(await b.Service(ctx).CrediterEnAttenteAsync(avisId));

            Assert.Equal(1, b.CreditsReussis);
            Assert.Equal(CadeauAvis.Credite, Ligne(b)!.Statut);
            Assert.Single(b.Envois);
        }

        [Fact]
        public async Task Avis_anterieur_a_la_mise_en_ligne_ne_declenche_rien()
        {
            var b = Construire();
            using (var ctx = b.Contexte())
            {
                // Ce que pose la migration pour un parent qui avait déjà un avis.
                ctx.CadeauxAvis.Add(new CadeauAvis { ParentId = ParentId, Statut = CadeauAvis.Anterieur, Minutes = 0, CreeLe = DateTime.UtcNow });
                ctx.SaveChanges();
            }

            Assert.Equal(200, await Deposer(b, 5));
            await Retirer(b);
            Assert.Equal(200, await Deposer(b, 5));

            Assert.Equal(0, b.Credits);
            Assert.Empty(b.Envois);
            using var lecture = b.Contexte();
            Assert.False(Assert.Single((await new AvisRepository(lecture).GetPourRelectureAsync())).Recompense);
        }

        [Fact]
        public void La_migration_marque_les_avis_existants_et_pose_l_index_unique()
        {
            var source = File.ReadAllText(Path.Combine(Racine(), "SchoolWebApp.Dal", "Migrations", "20270105000000_CadeauAvis.cs"));
            Assert.Contains("SELECT DISTINCT [parent_id], N'Anterieur', 0, SYSUTCDATETIME() FROM [AvisClient]", source);
            Assert.Contains("unique: true", source);

            using var ctx = ContexteEnMemoire.Fabrique()();
            var index = Assert.Single(ctx.Model.FindEntityType(typeof(CadeauAvis))!.GetIndexes());
            Assert.True(index.IsUnique);
            Assert.Equal(nameof(CadeauAvis.ParentId), Assert.Single(index.Properties).Name);
        }

        [Theory]
        [InlineData(2601)]
        [InlineData(2627)]
        public async Task Erreur_d_index_unique_au_depot_simultane_rien_n_est_credite(int numero)
        {
            var b = Construire();
            using var ctx = new ContexteIndexViole(ErreurSql(numero));
            Assert.Equal(ResultatCadeauAvis.DejaDonne, await b.Service(ctx).OffrirAsync(ParentId));
            Assert.Equal(0, b.Credits);
            Assert.Empty(b.Envois);
        }

        // ------------------------------------------------------------------ correctifs Omar (07/12)

        [Fact]
        public async Task Double_appel_admin_simultane_un_seul_credit()
        {
            var b = Construire();
            b.AbonnementEnCours = false;
            await Deposer(b, 5);
            Assert.Equal(CadeauAvis.EnAttente, Ligne(b)!.Statut);

            b.AbonnementEnCours = true;
            int avisId;
            using (var ctx = b.Contexte()) avisId = ctx.AvisClients.Single().Id;

            // Le 2e onglet clique PENDANT que le 1er est en train de créditer (il a lu la ligne « en attente » avant).
            bool? second = null;
            b.PendantLeCredit = async () =>
            {
                using var ctx2 = b.Contexte();
                second = await b.Service(ctx2).CrediterEnAttenteAsync(avisId);
            };

            using (var ctx = b.Contexte()) Assert.True(await b.Service(ctx).CrediterEnAttenteAsync(avisId));
            Assert.False(second);

            // Double clic après coup : rien non plus.
            using (var ctx = b.Contexte()) Assert.False(await b.Service(ctx).CrediterEnAttenteAsync(avisId));

            Assert.Equal(1, b.CreditsReussis);
            Assert.Single(b.Envois);
            Assert.Equal(CadeauAvis.Credite, Ligne(b)!.Statut);
        }

        [Fact]
        public async Task Credit_en_echec_le_cadeau_reste_en_attente_et_se_credite_ensuite_une_fois()
        {
            var b = Construire();
            b.AbonnementEnCours = false;
            await Deposer(b, 5);
            int avisId;
            using (var ctx = b.Contexte()) avisId = ctx.AvisClients.Single().Id;

            b.AbonnementEnCours = true;
            b.CreditPlante = true;
            using (var ctx = b.Contexte())
                await Assert.ThrowsAsync<InvalidOperationException>(() => b.Service(ctx).CrediterEnAttenteAsync(avisId));
            Assert.Equal(CadeauAvis.EnAttente, Ligne(b)!.Statut);
            Assert.Null(Ligne(b)!.CrediteLe);

            b.CreditPlante = false;
            using (var ctx = b.Contexte()) Assert.True(await b.Service(ctx).CrediterEnAttenteAsync(avisId));
            using (var ctx = b.Contexte()) Assert.False(await b.Service(ctx).CrediterEnAttenteAsync(avisId));
            Assert.Equal(1, b.CreditsReussis);
        }

        [Fact]
        public async Task Autre_erreur_d_ecriture_au_depot_cadeau_en_attente_visible_puis_creditable()
        {
            var b = Construire();
            using (var ctx = b.Contexte())
            {
                ctx.AvisClients.Add(new AvisClient { ParentId = ParentId, Note = 5, DateCreation = DateTime.UtcNow });
                ctx.SaveChanges();
            }

            // Erreur SQL qui n'est PAS un doublon (ex. délai dépassé) : pas « déjà donné ».
            using (var ctx = new ContexteIndexViole(new DbUpdateException("Execution Timeout Expired.")))
                Assert.Equal(ResultatCadeauAvis.EnAttente, await b.Service(ctx).OffrirAsync(ParentId));
            Assert.Equal(0, b.Credits);
            Assert.Null(Ligne(b));

            // Visible « en attente » dans Admin › Avis.
            int avisId;
            using (var ctx = b.Contexte())
            {
                var admin = Assert.Single(await new AvisRepository(ctx).GetPourRelectureAsync());
                Assert.Equal(CadeauAvis.EnAttente, admin.Cadeau);
                avisId = admin.Id;
            }

            // « Créditer l'heure » le reprend, une seule fois.
            using (var ctx = b.Contexte()) Assert.True(await b.Service(ctx).CrediterEnAttenteAsync(avisId));
            using (var ctx = b.Contexte()) Assert.False(await b.Service(ctx).CrediterEnAttenteAsync(avisId));
            Assert.Equal(1, b.CreditsReussis);
            Assert.Equal(CadeauAvis.Credite, Ligne(b)!.Statut);
        }

        /// <summary>Une vraie `SqlException` (n° 2601 / 2627) dans une DbUpdateException, comme EF la remonte.</summary>
        private static DbUpdateException ErreurSql(int numero)
        {
            const System.Reflection.BindingFlags Interne = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var asm = typeof(Microsoft.Data.SqlClient.SqlException).Assembly;
            var typeErreur = asm.GetType("Microsoft.Data.SqlClient.SqlError")!;
            var ctorErreur = typeErreur.GetConstructors(Interne).OrderByDescending(c => c.GetParameters().Length).First();
            var args = ctorErreur.GetParameters().Select(p => p.Name == "infoNumber" ? (object)numero
                : p.ParameterType == typeof(string) ? "test"
                : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType)
                : null).ToArray();
            var erreur = ctorErreur.Invoke(args);

            var collection = Activator.CreateInstance(typeof(Microsoft.Data.SqlClient.SqlErrorCollection), true)!;
            typeof(Microsoft.Data.SqlClient.SqlErrorCollection).GetMethod("Add", Interne)!.Invoke(collection, [erreur]);
            var creer = typeof(Microsoft.Data.SqlClient.SqlException).GetMethod("CreateException",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, [typeof(Microsoft.Data.SqlClient.SqlErrorCollection), typeof(string)])!;
            var sql = (Microsoft.Data.SqlClient.SqlException)creer.Invoke(null, [collection, "16.0"])!;
            Assert.Equal(numero, sql.Number);
            return new DbUpdateException("Cannot insert duplicate key row in object 'dbo.CadeauAvis' with unique index 'IX_CadeauAvis_parent_id'.", sql);
        }

        [Fact]
        public async Task Echec_du_mail_l_heure_reste_creditee()
        {
            var b = Construire();
            b.MailEchoue = true;
            Assert.Equal(200, await Deposer(b, 5));
            Assert.Equal(1, b.CreditsReussis);
            Assert.Equal(CadeauAvis.Credite, Ligne(b)!.Statut);
        }

        [Fact]
        public async Task Modele_eteint_l_heure_est_creditee_sans_mail()
        {
            var b = Construire();
            b.ModeleActif = false;
            await Deposer(b, 5);
            Assert.Equal(1, b.CreditsReussis);
            Assert.Empty(b.Envois);
        }

        [Fact]
        public async Task Mention_publique_seulement_pour_les_avis_recompenses()
        {
            var fabrique = ContexteEnMemoire.Fabrique();
            using (var ctx = fabrique())
            {
                foreach (var (id, statut) in new[] { (801, CadeauAvis.Credite), (802, CadeauAvis.EnAttente), (803, CadeauAvis.Anterieur), (804, (string?)null) })
                {
                    ctx.Parents.Add(new SchoolWebApp.Dal.Entities.Parent { Id = id, IdentityUserId = $"u{id}", Prenom = $"P{id}", DateCreation = DateTime.UtcNow });
                    ctx.AvisClients.Add(new AvisClient { ParentId = id, Note = 4, DateCreation = DateTime.UtcNow.AddMinutes(-id), Publie = true });
                    if (statut is not null)
                        ctx.CadeauxAvis.Add(new CadeauAvis { ParentId = id, Statut = statut, Minutes = 60, CreeLe = DateTime.UtcNow });
                }
                ctx.SaveChanges();
            }

            using var lecture = fabrique();
            var publics = await new AvisRepository(lecture).GetPublicsAsync(10);
            Assert.Equal(4, publics.Avis.Count);
            Assert.Equal(["P801 (Parent)"], publics.Avis.Where(a => a.Recompense).Select(a => a.Auteur));
        }

        [Fact]
        public void Le_code_est_un_courriel_de_service_sur_evenement()
        {
            Assert.True(CodeModeleMail.SurEvenement(CodeModeleMail.AvisCadeau));
            Assert.True(CodeModeleMail.EstRelieAUnEnvoi(CodeModeleMail.AvisCadeau));
            Assert.False(CodeModeleMail.EnvoiGenerique(CodeModeleMail.AvisCadeau));
            Assert.Null(CodeModeleMail.Categorie(CodeModeleMail.AvisCadeau));
            Assert.NotNull(CodeModeleMail.DestinatairesFixes(CodeModeleMail.AvisCadeau));
            Assert.EndsWith("<!--mimia:html-complet-->", SchoolWebApp.Dal.Seed.ModeleAvisCadeau.Html.TrimEnd());
        }

        private static string Racine()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d is not null && !File.Exists(Path.Combine(d.FullName, "SchoolWebApp.sln")) && !Directory.Exists(Path.Combine(d.FullName, "SchoolWebApp.Dal")))
                d = d.Parent;
            return d!.FullName;
        }

        /// <summary>Un contexte dont l'écriture du cadeau bute sur l'index unique, comme SQL Server au 2e dépôt simultané.</summary>
        private sealed class ContexteIndexViole : SchoolWebAppDatabaseContext
        {
            private readonly DbUpdateException _erreur;

            public ContexteIndexViole(DbUpdateException erreur)
                : base(new DbContextOptionsBuilder<SchoolWebAppDatabaseContext>().UseInMemoryDatabase("viole-" + Guid.NewGuid()).Options)
            {
                _erreur = erreur;
            }

            public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw _erreur;

            protected override void OnModelCreating(ModelBuilder modelBuilder)
            {
                base.OnModelCreating(modelBuilder);
#pragma warning disable CS0618
                modelBuilder.Entity<ForfaitAbonnement>().ToInMemoryQuery(
                    () => Set<Abonnement>().Where(a => false).Select(a => new ForfaitAbonnement { AbonnementId = a.Id }));
#pragma warning restore CS0618
            }
        }
    }
}
