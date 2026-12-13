using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LA RELANCE « ESSAI PAS ENCORE COMMENCÉ » (Min's, 07/12/2026, 5236) : cas figés du coordinateur, sans base réelle ni
    /// envoi réel, aucun appel au modèle. J+1, J+3, stop à 2 (envoi manuel compris), exclusions, a lancé un cours entre-temps,
    /// fuseau 18 h Paris (hiver / été), interrupteur, adoption des templates de Mins.
    /// </summary>
    public class RelanceEssaiNonCommenceTests
    {
        // ------------------------------------------------------------------ calendrier (pur)

        private static DateOnly J(int jour) => new(2026, 12, jour);

        [Theory]
        [InlineData(7, 0, null, 0)]   // jour même de l'inscription : rien
        [InlineData(8, 0, null, 1)]   // J+1 : premier courriel
        [InlineData(9, 0, null, 1)]   // J+2 : rattrapage (serveur arrêté la veille)
        [InlineData(10, 0, null, 0)]  // J+3 sans premier courriel : rien (pas de premier courriel tardif)
        [InlineData(9, 1, 8, 0)]      // relance trop tôt (1 jour après le premier)
        [InlineData(10, 1, 8, 2)]     // J+3 : la relance
        [InlineData(12, 1, 8, 2)]     // J+5 : rattrapage de la relance
        [InlineData(13, 1, 8, 0)]     // J+6 : trop tard
        [InlineData(10, 2, 8, 0)]     // déjà 2 courriels : STOP
        [InlineData(20, 2, 10, 0)]
        public void Etapes_J1_J3_et_stop(int aujourdhui, int recus, int? dernier, int attendu) =>
            Assert.Equal(attendu, RelanceEssaiNonCommence.Etape(
                J(aujourdhui), J(7), recus, dernier is { } d ? J(d) : null));

        [Fact]
        public void Envoi_manuel_du_07_12_compte_comme_premier()
        {
            // Inscrit le 05/12, mail manuel le 07/12 : pas de second « premier » le 08/12, relance le 09/12 au plus tôt.
            Assert.Equal(0, RelanceEssaiNonCommence.Etape(J(8), J(5), 1, J(7)));
            Assert.Equal(2, RelanceEssaiNonCommence.Etape(J(9), J(5), 1, J(7)));
            // Inscrit en octobre : jamais de relance tardive.
            Assert.Equal(0, RelanceEssaiNonCommence.Etape(J(9), new DateOnly(2026, 10, 20), 1, J(7)));
        }

        [Theory]
        [InlineData(17, 59, false)]
        [InlineData(18, 0, true)]
        [InlineData(20, 59, true)]
        [InlineData(21, 0, false)]
        public void Fenetre_18h_21h_heure_de_Paris(int h, int m, bool attendu) =>
            Assert.Equal(attendu, RelanceEssaiNonCommence.DansLaFenetre(new DateTime(2026, 12, 8, h, m, 0)));

        [Fact]
        public void Fuseau_18h_Paris_hiver_17h_UTC_ete_16h_UTC()
        {
            Assert.True(RelanceEssaiNonCommence.DansLaFenetre(HeureFrance.Locale(new DateTime(2026, 12, 8, 17, 0, 0, DateTimeKind.Utc))));
            Assert.False(RelanceEssaiNonCommence.DansLaFenetre(HeureFrance.Locale(new DateTime(2026, 12, 8, 16, 59, 0, DateTimeKind.Utc))));
            Assert.True(RelanceEssaiNonCommence.DansLaFenetre(HeureFrance.Locale(new DateTime(2027, 6, 8, 16, 0, 0, DateTimeKind.Utc))));
            Assert.False(RelanceEssaiNonCommence.DansLaFenetre(HeureFrance.Locale(new DateTime(2027, 6, 8, 15, 59, 0, DateTimeKind.Utc))));
        }

        [Fact]
        public void Codes_de_service_avec_interrupteur_seul()
        {
            foreach (var code in new[] { CodeModeleMail.EssaiNonCommence, CodeModeleMail.EssaiNonCommenceSansEnfant })
            {
                Assert.True(CodeModeleMail.SurEvenement(code));
                Assert.True(CodeModeleMail.EstRelieAUnEnvoi(code));
                Assert.False(CodeModeleMail.EnvoiGenerique(code));
                Assert.False(CodeModeleMail.EnvoiParCible(code));
                Assert.Null(CodeModeleMail.Categorie(code));
                Assert.NotNull(CodeModeleMail.DestinatairesFixes(code));
            }
        }

        // ------------------------------------------------------------------ requête (vrai dépôt, base en mémoire)

        private readonly Func<ContexteEnMemoire> _nouveau = ContexteEnMemoire.Fabrique();
        private int _id = 100;
        private static readonly DateTime Maintenant = new(2026, 12, 8, 17, 5, 0, DateTimeKind.Utc); // 18 h 05 à Paris
        private static readonly DateTime Inscrit = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

        private async Task<int> ParentAsync(
            bool admin = false, bool payant = false, bool conversation = false, int secondes = 0, bool desabonne = false,
            bool banni = false, string? prenomEnfant = null, bool enPause = false, bool expire = false, bool sansEssai = false,
            string? mail = null, DateTime? inscrit = null, string statutEssai = StatutAbonnement.Actif)
        {
            var p = ++_id;
            var adresse = mail ?? $"parent{p}@famille.fr";
            await using var c = _nouveau();
            if (!await c.Offres.AnyAsync())
            {
                c.Offres.Add(new Offre { Id = 1, Code = "ESSAI", Libelle = "Essai", EstEssai = true, MinutesPotMensuel = 30, MinutesPlafondEnfant = 30, Active = true });
                c.Offres.Add(new Offre { Id = 2, Code = "SOLO", Libelle = "Solo", EstEssai = false, MinutesPotMensuel = 600, MinutesPlafondEnfant = 600, Active = true });
            }

            c.Parents.Add(new Dal.Entities.Parent
            {
                Id = p, IdentityUserId = $"id-{p}", Mail = adresse, Prenom = "Camille", DateCreation = inscrit ?? Inscrit,
                EstAdministrateur = admin,
            });

            var a = ++_id;
            if (!sansEssai)
            {
                c.Abonnements.Add(new Abonnement
                {
                    Id = a, ParentId = p, OffreId = 1, DateDebut = Inscrit, PeriodeDebut = Inscrit, PeriodeFin = Inscrit.AddDays(30),
                    DateCreation = Inscrit, Statut = statutEssai,
                    DateFin = expire ? Maintenant.AddHours(-1) : null,
                    PauseJusquau = enPause ? Maintenant.AddDays(3) : null,
                });
            }

            if (payant)
            {
                c.Abonnements.Add(new Abonnement
                {
                    Id = ++_id, ParentId = p, OffreId = 2, DateDebut = Maintenant, PeriodeDebut = Maintenant,
                    PeriodeFin = Maintenant.AddDays(30), DateCreation = Maintenant, Statut = StatutAbonnement.Actif,
                });
            }

            if (prenomEnfant is not null || conversation || secondes > 0)
            {
                var e = ++_id;
                c.Eleves.Add(new Dal.Entities.Eleve { Id = e, ParentId = p, Prenom = prenomEnfant ?? "Léa", DateCreation = Inscrit });
                if (conversation) c.Conversations.Add(new Dal.Entities.Conversation { Id = ++_id, EleveId = e, MatiereId = 1, DateCreation = Maintenant });
                if (secondes > 0)
                {
                    c.ConsommationsEleves.Add(new ConsommationEleve
                    {
                        AbonnementId = a, EleveId = e, PeriodeDebut = Inscrit, SecondesConsommees = secondes, DerniereActivite = Maintenant,
                    });
                }
            }

            if (desabonne) c.DesabonnementsMail.Add(new DesabonnementMail { ParentId = p, Categorie = CategorieDesabonnement.Avis, DateCreation = Maintenant });
            if (banni) c.MailsBannis.Add(new MailBanni { Mail = adresse, DateCreation = Maintenant });
            await c.SaveChangesAsync();
            return p;
        }

        private async Task JournalMailAsync(int parentId, string sujet, DateTime date)
        {
            await using var c = _nouveau();
            var mail = (await c.Parents.SingleAsync(p => p.Id == parentId)).Mail!;
            c.JournalMails.Add(new JournalMail { DateEnvoi = date, Destinataire = mail, ParentId = null, Sujet = sujet, Gabarit = "diffusion" });
            await c.SaveChangesAsync();
        }

        private async Task<IReadOnlyList<CandidatEssaiNonCommence>> CibleAsync(params string[] exclues)
        {
            await using var c = _nouveau();
            return await new EnvoiAutomatiqueRepository(c).GetEssaiNonCommenceAsync(
                Maintenant.AddDays(-6), Maintenant.Date, RelanceEssaiNonCommence.Objets, exclues, Maintenant);
        }

        [Fact]
        public async Task Cible_figee_et_exclusions()
        {
            var sansEnfant = await ParentAsync();
            var avecEnfant = await ParentAsync(prenomEnfant: "Léa");
            var exclus = new[]
            {
                await ParentAsync(admin: true),
                await ParentAsync(payant: true),
                await ParentAsync(conversation: true),          // a lancé un cours entre-temps
                await ParentAsync(secondes: 30),
                await ParentAsync(desabonne: true),
                await ParentAsync(banni: true),
                await ParentAsync(prenomEnfant: "Test Adam"),   // compte de test
                await ParentAsync(enPause: true),
                await ParentAsync(expire: true),
                await ParentAsync(sansEssai: true),
                await ParentAsync(statutEssai: StatutAbonnement.Resilie),
                await ParentAsync(mail: "adam@testeur.fr"),
                await ParentAsync(inscrit: Maintenant.AddDays(-10)), // hors fenêtre
                await ParentAsync(inscrit: Maintenant.AddHours(-1)), // inscrit aujourd'hui : demain
            };

            var cible = await CibleAsync("ADAM@testeur.fr ");
            var ids = cible.Select(x => x.ParentId).ToHashSet();

            Assert.Contains(sansEnfant, ids);
            Assert.Contains(avecEnfant, ids);
            Assert.All(exclus, e => Assert.DoesNotContain(e, ids));
            Assert.Equal(0, cible.Single(x => x.ParentId == sansEnfant).NombreEnfants);
            Assert.Equal(1, cible.Single(x => x.ParentId == avecEnfant).NombreEnfants);
        }

        [Fact]
        public async Task Deja_recus_comptes_dans_le_journal_des_mails_par_objet()
        {
            var p = await ParentAsync();
            await JournalMailAsync(p, RelanceEssaiNonCommence.ObjetPremierSansEnfant, Maintenant.AddDays(-1));
            await JournalMailAsync(p, "Bienvenue sur Mimia", Maintenant.AddDays(-1));

            var ligne = (await CibleAsync()).Single(x => x.ParentId == p);
            Assert.Equal(1, ligne.DejaRecus);
            Assert.Equal(Maintenant.AddDays(-1), ligne.DernierEnvoiUtc);
        }

        [Fact]
        public async Task Objet_B_change_le_0912_l_ancien_objet_compte_toujours_comme_deja_recu()
        {
            // Oui de Min's 5938 : « en deux minutes » remplace « en 1 minute ». Un parent qui a reçu l'ANCIEN objet hier
            // est reconnu (1 déjà reçu) : à J+2 (rattrapage du premier courriel), il ne reçoit PAS le nouveau.
            Assert.NotEqual(RelanceEssaiNonCommence.ObjetPremierSansEnfantAvant0912, RelanceEssaiNonCommence.ObjetPremierSansEnfant);
            Assert.Contains("en deux minutes", RelanceEssaiNonCommence.ObjetPremierSansEnfant);
            Assert.Contains(RelanceEssaiNonCommence.ObjetPremierSansEnfantAvant0912, RelanceEssaiNonCommence.Objets);

            var p = await ParentAsync();
            await JournalMailAsync(p, "Ajoutez votre enfant en 1 minute : son 1er cours l’attend", Maintenant.AddDays(-1));

            var ligne = (await CibleAsync()).Single(x => x.ParentId == p);
            Assert.Equal(1, ligne.DejaRecus);

            var aujourdhui = DateOnly.FromDateTime(Maintenant);
            var inscription = aujourdhui.AddDays(-2);
            Assert.Equal(1, RelanceEssaiNonCommence.Etape(aujourdhui, inscription, 0, null));          // sans le compte : repartait
            Assert.Equal(0, RelanceEssaiNonCommence.Etape(aujourdhui, inscription, ligne.DejaRecus,
                DateOnly.FromDateTime(ligne.DernierEnvoiUtc!.Value)));                                    // avec : rien
        }

        [Fact]
        public async Task Adoption_du_template_de_Mins_le_plus_recent_allume_dans_automatique()
        {
            await using (var c = _nouveau())
            {
                c.ModelesMail.Add(new ModeleMail { Id = 10, Nature = NatureModeleMail.Diffusion, Nom = "ancien", Sujet = "x", Texte = "?utm_campaign=essai-non-commence&amp;utm_content=avec-enfant" });
                c.ModelesMail.Add(new ModeleMail { Id = 40, Nature = NatureModeleMail.Diffusion, Nom = "A", Sujet = "x", Texte = "?utm_campaign=essai-non-commence&amp;utm_content=avec-enfant" });
                c.ModelesMail.Add(new ModeleMail { Id = 41, Nature = NatureModeleMail.Diffusion, Nom = "B", Sujet = "x", Texte = "?utm_campaign=essai-non-commence&amp;utm_content=sans-enfant" });
                await c.SaveChangesAsync();
            }

            await using (var c = _nouveau())
            {
                var depot = new ModeleMailRepository(c);
                var code = CodeModeleMail.EssaiNonCommence;
                Assert.Equal(40, await depot.AdopterAsync(code, [RelanceEssaiNonCommence.MarqueurCampagne, RelanceEssaiNonCommence.Marqueur(code)]));
                Assert.Equal(40, await depot.AdopterAsync(code, [RelanceEssaiNonCommence.MarqueurCampagne, RelanceEssaiNonCommence.Marqueur(code)]));
                code = CodeModeleMail.EssaiNonCommenceSansEnfant;
                Assert.Equal(41, await depot.AdopterAsync(code, [RelanceEssaiNonCommence.MarqueurCampagne, RelanceEssaiNonCommence.Marqueur(code)]));
            }

            await using (var c = _nouveau())
            {
                var a = await c.ModelesMail.SingleAsync(m => m.Id == 40);
                Assert.Equal(NatureModeleMail.Automatique, a.Nature);
                Assert.True(a.Actif);
                Assert.False(a.Promotion);
                Assert.Null((await c.ModelesMail.SingleAsync(m => m.Id == 10)).Code);
            }
        }

        // ------------------------------------------------------------------ service (faux envoi, faux journal)

        private sealed record Envoi(string Destinataire, string Sujet, IDictionary<string, string> Valeurs);

        private sealed class SessionFactice(List<Envoi> envois, bool reussit) : ISessionEnvoi
        {
            public int Envoyes { get; private set; }
            public int Echecs => 0;

            public Task<bool> EnvoyerAsync(string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                CancellationToken ct = default) => EnvoyerAsync(destinataire, sujet, gabarit, valeurs, null, null, null, ct);

            public Task<bool> EnvoyerAsync(string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                IReadOnlyList<PieceMail>? images, IReadOnlyList<PieceMail>? documents, IReadOnlyDictionary<string, string>? enTetes,
                CancellationToken ct = default)
            {
                if (!reussit) return Task.FromResult(false);
                envois.Add(new Envoi(destinataire, sujet, new Dictionary<string, string>(valeurs)));
                Envoyes++;
                return Task.FromResult(true);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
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

        private sealed class Banc
        {
            public required RelanceEssaiNonCommenceService Service { get; init; }
            public required List<Envoi> Envois { get; init; }
            public required HashSet<string> Cles { get; init; }
            public required Mock<IEnvoiAutomatiqueRepository> Journal { get; init; }
        }

        private static Banc Construire(IReadOnlyList<CandidatEssaiNonCommence> candidats, bool actifA = true, bool actifB = true, bool reussit = true, bool marqueur = true)
        {
            var modeles = new Mock<IModeleMailRepository>();
            foreach (var (code, id, sujet, actif) in new[]
                     {
                         (CodeModeleMail.EssaiNonCommence, 40, RelanceEssaiNonCommence.ObjetPremierAvecEnfant, actifA),
                         (CodeModeleMail.EssaiNonCommenceSansEnfant, 41, RelanceEssaiNonCommence.ObjetPremierSansEnfant, actifB),
                     })
            {
                modeles.Setup(m => m.GetParCodeAsync(code, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
                {
                    Id = id, Code = code, Nature = NatureModeleMail.Automatique, Nom = code, Sujet = sujet, Titre = "t",
                    Texte = $"<!DOCTYPE html><html><body>Bonjour {{{{prenom}}}} — {code}</body></html>" + (marqueur ? "\n" + HtmlComplet.Marqueur : ""), Actif = actif,
                });
                modeles.Setup(m => m.GetPiecesAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
            }

            var cles = new HashSet<string>();
            var journal = new Mock<IEnvoiAutomatiqueRepository>();
            journal.Setup(j => j.GetEssaiNonCommenceAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(),
                    It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(candidats);
            // LA REVÉRIFICATION AVANT L'ENVOI (13/12/2026) : situation inchangée dans ce banc (le candidat relu tel quel).
            journal.Setup(j => j.RelireEssaiNonCommenceAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                    It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, DateTime _, DateTime _, IReadOnlyCollection<string> _, IReadOnlyCollection<string> _, DateTime _, CancellationToken _) =>
                    candidats.FirstOrDefault(c => c.ParentId == id));
            journal.Setup(j => j.ReserverAsync(CodeModeleMail.EssaiNonCommence, It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string _, int _, string? cle, DateTime _, CancellationToken _) => cles.Add(cle!) ? cles.Count : (int?)null);

            var envois = new List<Envoi>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.OuvrirSession()).Returns(() => new SessionFactice(envois, reussit));

            var service = new RelanceEssaiNonCommenceService(
                modeles.Object, journal.Object, new ComposeurModeleMail(Diffusion()), email.Object,
                new ConfigurationBuilder().Build(), Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                NullLogger<RelanceEssaiNonCommenceService>.Instance);

            return new Banc { Service = service, Envois = envois, Cles = cles, Journal = journal };
        }

        private static CandidatEssaiNonCommence Candidat(int id, int enfants, DateTime inscrit, int recus = 0, DateTime? dernier = null, string? mail = null) =>
            new(id, mail ?? $"p{id}@famille.fr", "Camille", inscrit, enfants, recus, dernier);

        [Fact]
        public async Task J1_version_A_et_B_puis_rien_au_second_passage()
        {
            var b = Construire([Candidat(1, 1, Inscrit), Candidat(2, 0, Inscrit)]);

            Assert.NotNull(await b.Service.ExecuterAsync(Maintenant));
            Assert.Equal(2, b.Envois.Count);
            Assert.Equal(RelanceEssaiNonCommence.ObjetPremierAvecEnfant, b.Envois.Single(e => e.Destinataire == "p1@famille.fr").Sujet);
            Assert.Equal(RelanceEssaiNonCommence.ObjetPremierSansEnfant, b.Envois.Single(e => e.Destinataire == "p2@famille.fr").Sujet);
            Assert.Contains("parent:1:etape:1", b.Cles);

            // Le passage suivant (5 min plus tard) : la clé est prise, rien ne repart.
            Assert.Null(await b.Service.ExecuterAsync(Maintenant.AddMinutes(5)));
            Assert.Equal(2, b.Envois.Count);
        }

        [Fact]
        public async Task J3_relance_avec_son_objet()
        {
            var j3 = new DateTime(2026, 12, 10, 17, 0, 0, DateTimeKind.Utc);
            var b = Construire([
                Candidat(1, 1, Inscrit, 1, Inscrit.AddDays(1).AddHours(7)),
                Candidat(2, 0, Inscrit, 1, Inscrit.AddDays(1).AddHours(7)),
                Candidat(3, 0, Inscrit, 2, Inscrit.AddDays(3)), // déjà 2 : stop
            ]);

            await b.Service.ExecuterAsync(j3);
            Assert.Equal(2, b.Envois.Count);
            Assert.Equal(RelanceEssaiNonCommence.ObjetRelanceAvecEnfant, b.Envois.Single(e => e.Destinataire == "p1@famille.fr").Sujet);
            Assert.Equal(RelanceEssaiNonCommence.ObjetRelanceSansEnfant, b.Envois.Single(e => e.Destinataire == "p2@famille.fr").Sujet);
            Assert.Contains("parent:2:etape:2", b.Cles);
        }

        [Fact]
        public async Task Hors_de_18h_rien_meme_pas_la_requete()
        {
            var b = Construire([Candidat(1, 1, Inscrit)]);
            Assert.Null(await b.Service.ExecuterAsync(new DateTime(2026, 12, 8, 16, 55, 0, DateTimeKind.Utc))); // 17 h 55 Paris
            Assert.Null(await b.Service.ExecuterAsync(new DateTime(2026, 12, 8, 20, 0, 0, DateTimeKind.Utc)));  // 21 h Paris
            Assert.Empty(b.Envois);
            b.Journal.Verify(j => j.GetEssaiNonCommenceAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Interrupteur_eteint_par_version()
        {
            var b = Construire([Candidat(1, 1, Inscrit), Candidat(2, 0, Inscrit)], actifA: false);
            await b.Service.ExecuterAsync(Maintenant);
            Assert.Equal(["p2@famille.fr"], b.Envois.Select(e => e.Destinataire));

            var tout = Construire([Candidat(1, 1, Inscrit)], actifA: false, actifB: false);
            Assert.Null(await tout.Service.ExecuterAsync(Maintenant));
            Assert.Empty(tout.Envois);
        }

        [Fact]
        public async Task Adresse_de_test_ecartee_et_prenom_remplace()
        {
            var b = Construire([Candidat(1, 1, Inscrit, mail: "c0200-a@exemple.test"), Candidat(2, 1, Inscrit)]);
            await b.Service.ExecuterAsync(Maintenant);
            var envoi = Assert.Single(b.Envois);
            Assert.Equal("p2@famille.fr", envoi.Destinataire);
            Assert.DoesNotContain("{{prenom}}", string.Join(" ", envoi.Valeurs.Values));
            Assert.Contains("Camille", string.Join(" ", envoi.Valeurs.Values));
        }

        [Fact]
        public async Task Html_sans_marqueur_ne_part_pas()
        {
            var b = Construire([Candidat(1, 1, Inscrit)], marqueur: false);
            Assert.Null(await b.Service.ExecuterAsync(Maintenant));
            Assert.Empty(b.Envois);
        }

        [Fact]
        public async Task Echec_rend_la_cle()
        {
            var b = Construire([Candidat(1, 1, Inscrit)], reussit: false);
            await b.Service.ExecuterAsync(Maintenant);
            b.Journal.Verify(j => j.LibererApresEchecAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
            b.Journal.Verify(j => j.MarquerAsync(It.IsAny<int>(), StatutEnvoiAutomatique.Envoye, It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
