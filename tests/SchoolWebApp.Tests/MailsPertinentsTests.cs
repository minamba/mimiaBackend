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
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// MAILS PERTINENTS — Min's, le 13/12/2026 (oui 7231) : l'accueil refait (2 versions, envoyé par l'API ~10 min après la
    /// fiche Parent), la revérification juste avant chaque envoi automatique, le plafond « 1 courriel non transactionnel par
    /// 24 h », les objets des relances manuelles 30/31 comptés, et les avertissements de l'écran d'envoi.
    /// </summary>
    public class MailsPertinentsTests
    {
        private static readonly DateTime Maintenant = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        private static readonly string[] Transactionnels = ["Le bilan de", "Votre prélèvement n’a pas pu être effectué", "Merci pour votre avis : 1 heure de cours vous est offerte 🎁"];

        // ------------------------------------------------------------------ règles pures

        [Fact]
        public void Plafond_ne_compte_que_les_diffusions_non_transactionnelles_des_24_h()
        {
            Assert.True(PlafondMarketing.Compte("diffusion", "Le 1er cours de votre enfant l’attend", Transactionnels));
            Assert.False(PlafondMarketing.Compte("diffusion", "Le bilan de Léa — 07/12", Transactionnels));
            Assert.False(PlafondMarketing.Compte("diffusion", "Votre prélèvement n’a pas pu être effectué", Transactionnels));
            Assert.False(PlafondMarketing.Compte("confirmation", "Confirmez votre adresse — Mimia", Transactionnels));
            Assert.False(PlafondMarketing.Compte("reinitialisation", "Réinitialiser votre mot de passe Mimia", Transactionnels));
            Assert.False(PlafondMarketing.Compte("bilan", "Le bilan de Léa", Transactionnels));
            Assert.False(PlafondMarketing.Compte("quota", "Il reste 2 h sur votre forfait", Transactionnels));

            var recus = new List<(DateTime, string, string)>
            {
                (Maintenant.AddHours(-25), "diffusion", "Promo d'il y a 25 h"),   // hors fenêtre
                (Maintenant.AddHours(-2), "bilan", "Le bilan de Léa"),            // transactionnel
                (Maintenant.AddHours(-1), "diffusion", "Le bilan de Léa — 07/12"),// modèle transactionnel
            };
            Assert.Null(PlafondMarketing.DernierQuiCompte(recus, Maintenant, Transactionnels));

            recus.Add((Maintenant.AddHours(-23), "diffusion", "Plus vous parrainez, moins vous payez"));
            Assert.Equal(Maintenant.AddHours(-23), PlafondMarketing.DernierQuiCompte(recus, Maintenant, Transactionnels));

            // L'accueil ignoré pour la relance J+1 (figée à 18 h par Min's) : il ne la repousse pas.
            var accueil = new List<(DateTime, string, string)> { (Maintenant.AddHours(-20), "diffusion", "Bienvenue sur Mimia : il ne reste qu’à ajouter votre enfant") };
            Assert.NotNull(PlafondMarketing.DernierQuiCompte(accueil, Maintenant, Transactionnels));
            Assert.Null(PlafondMarketing.DernierQuiCompte(accueil, Maintenant, Transactionnels,
                [PlafondMarketing.PrefixeObjet("Bienvenue sur Mimia : il ne reste qu’à ajouter votre enfant")]));
        }

        [Fact]
        public void Prefixe_objet_coupe_a_la_premiere_variable()
        {
            Assert.Equal("Le bilan de", PlafondMarketing.PrefixeObjet("Le bilan de {{prenomEnfant}} — {{dateDebut}}"));
            Assert.Equal("Votre parrainage vous rapporte", PlafondMarketing.PrefixeObjet("Votre parrainage vous rapporte {{reduction}} de réduction"));
            Assert.Equal("", PlafondMarketing.PrefixeObjet(null));
        }

        [Fact]
        public void Accueil_version_et_codes_relies()
        {
            Assert.Equal(CodeModeleMail.BienvenueSansEnfant, Bienvenue.Code(0));
            Assert.Equal(CodeModeleMail.BienvenueAvecEnfant, Bienvenue.Code(1));
            Assert.Equal(CodeModeleMail.BienvenueAvecEnfant, Bienvenue.Code(3));
            foreach (var code in new[] { CodeModeleMail.BienvenueSansEnfant, CodeModeleMail.BienvenueAvecEnfant })
            {
                Assert.True(CodeModeleMail.EstRelieAUnEnvoi(code));
                Assert.True(CodeModeleMail.SurEvenement(code));
                Assert.NotNull(CodeModeleMail.DestinatairesFixes(code));
                Assert.Null(CodeModeleMail.Categorie(code));
            }
        }

        [Fact]
        public void Relances_manuelles_30_31_et_modele_24_comptent_comme_deja_recus()
        {
            Assert.Contains("Un clic, et son 1er cours commence", RelanceEssaiNonCommence.Objets);
            Assert.Contains("Deux minutes, et votre enfant commence son 1er cours", RelanceEssaiNonCommence.Objets);
            Assert.Equal("Votre avis sur Mimia = 1 heure de cours offerte", DemandeAvis1h.ObjetModeleManuel);
        }

        [Fact]
        public void Avertissements_deja_recu_ce_modele_et_deja_un_mail_aujourdhui()
        {
            var destinataires = new List<(int?, string, string?)> { (1, "a@famille.fr", "A"), (2, "b@famille.fr", "B"), (3, "c@famille.fr", "C") };
            var recus = new List<MailRecu>
            {
                new(1, "a@famille.fr", Maintenant.AddDays(-5), "diffusion", "Plus vous parrainez, moins vous payez"), // même modèle, il y a 5 j
                new(2, "b@famille.fr", Maintenant.AddHours(-3), "diffusion", "Ses 30 minutes offertes sont toujours là"), // mail du jour
                new(3, "c@famille.fr", Maintenant.AddHours(-3), "bilan", "Le bilan de Léa"), // transactionnel : rien
            };

            var avertis = PlafondMarketing.Avertissements(destinataires, recus, "Plus vous parrainez, moins vous payez", Maintenant, Transactionnels);

            Assert.Equal(2, avertis.Count);
            var a = avertis.Single(x => x.ParentId == 1);
            Assert.Equal(Maintenant.AddDays(-5), a.ModeleRecuLeUtc);
            Assert.Null(a.DernierMailLeUtc);
            var b = avertis.Single(x => x.ParentId == 2);
            Assert.Null(b.ModeleRecuLeUtc);
            Assert.Equal(Maintenant.AddHours(-3), b.DernierMailLeUtc);
            Assert.Equal("Ses 30 minutes offertes sont toujours là", b.DernierMailSujet);
        }

        // ------------------------------------------------------------------ l'accueil (service)

        private sealed record Envoi(string Destinataire, string Sujet);

        private sealed class SessionFactice(List<Envoi> envois) : ISessionEnvoi
        {
            public int Envoyes => envois.Count;
            public int Echecs => 0;

            public Task<bool> EnvoyerAsync(string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                CancellationToken ct = default) => EnvoyerAsync(destinataire, sujet, gabarit, valeurs, null, null, null, ct);

            public Task<bool> EnvoyerAsync(string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                IReadOnlyList<PieceMail>? images, IReadOnlyList<PieceMail>? documents, IReadOnlyDictionary<string, string>? enTetes,
                CancellationToken ct = default)
            {
                envois.Add(new Envoi(destinataire, sujet));
                return Task.FromResult(true);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        private sealed class BancAccueil
        {
            public required BienvenueService Service { get; init; }
            public required List<Envoi> Envois { get; init; }
            public required Mock<IEnvoiAutomatiqueRepository> Journal { get; init; }
            public required Mock<IPlafondMarketing> Plafond { get; init; }
            public required List<string> Textes { get; init; }
        }

        private const string ObjetSans = "Bienvenue : il ne reste qu’à ajouter votre enfant";
        private const string ObjetAvec = "Bienvenue : le 1er cours de votre enfant l’attend";

        private static BancAccueil Accueil(
            IReadOnlyList<CandidatBienvenue> candidats, Func<int, CandidatBienvenue?> relu, bool sansActif = true, bool avecActif = true,
            DateTime? plafondDepuis = null)
        {
            var modeles = new Mock<IModeleMailRepository>();
            foreach (var (code, id, sujet, actif) in new[]
                     {
                         (CodeModeleMail.BienvenueSansEnfant, 50, ObjetSans, sansActif),
                         (CodeModeleMail.BienvenueAvecEnfant, 51, ObjetAvec, avecActif),
                     })
            {
                modeles.Setup(m => m.GetParCodeAsync(code, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
                {
                    Id = id, Code = code, Nature = NatureModeleMail.Automatique, Nom = code, Sujet = sujet, Titre = "t",
                    Texte = "Bonjour {{prenom}} {{lienEnfant}}", Actif = actif,
                });
                modeles.Setup(m => m.GetPiecesAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
            }

            var cles = new HashSet<string>();
            var journal = new Mock<IEnvoiAutomatiqueRepository>();
            journal.Setup(j => j.GetBienvenueAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(),
                    It.IsAny<int>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(candidats);
            journal.Setup(j => j.GetBienvenueAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(),
                    It.IsAny<int>(), It.IsNotNull<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((DateTime _, DateTime _, IReadOnlyCollection<string> _, int _, int? id, CancellationToken _) =>
                    relu(id!.Value) is { } r ? [r] : []);
            journal.Setup(j => j.ReserverAsync(Bienvenue.CodeJournal, It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string _, int _, string? cle, DateTime _, CancellationToken _) => cles.Add(cle!) ? cles.Count : (int?)null);

            var plafond = new Mock<IPlafondMarketing>();
            plafond.Setup(p => p.DejaServiAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<DateTime>(),
                    It.IsAny<IReadOnlyCollection<string>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(plafondDepuis);

            var textes = new List<string>();
            var envois = new List<Envoi>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.OuvrirSession()).Returns(() => new SessionFactice(envois));

            var composeur = new Mock<IComposeurModeleMail>();
            composeur.Setup(c => c.Composer(It.IsAny<ModeleMailDetail>(), It.IsAny<IReadOnlyList<PieceModeleMailContenu>>(),
                    It.IsAny<IReadOnlyDictionary<string, ValeurVariable>?>(), It.IsAny<string?>()))
                .Returns((ModeleMailDetail m, IReadOnlyList<PieceModeleMailContenu> _, IReadOnlyDictionary<string, ValeurVariable>? _, string? _) =>
                {
                    textes.Add(m.Texte);
                    return new CourrielCompose(m.Sujet, new Dictionary<string, string>(), [], []);
                });

            var service = new BienvenueService(
                modeles.Object, journal.Object, composeur.Object, email.Object, plafond.Object,
                new ConfigurationBuilder().Build(), Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                NullLogger<BienvenueService>.Instance);

            return new BancAccueil { Service = service, Envois = envois, Journal = journal, Plafond = plafond, Textes = textes };
        }

        private static CandidatBienvenue Nouveau(int id, int enfants) =>
            new(id, $"p{id}@famille.fr", "Camille", Maintenant.AddMinutes(-15), enfants);

        [Fact]
        public async Task Accueil_sans_enfant_et_avec_enfant_une_seule_fois()
        {
            var b = Accueil([Nouveau(1, 0), Nouveau(2, 2)], id => id == 1 ? Nouveau(1, 0) : Nouveau(2, 2));

            Assert.NotNull(await b.Service.ExecuterAsync(Maintenant));
            Assert.Equal(ObjetSans, b.Envois.Single(e => e.Destinataire == "p1@famille.fr").Sujet);
            Assert.Equal(ObjetAvec, b.Envois.Single(e => e.Destinataire == "p2@famille.fr").Sujet);

            // Passage suivant : la clé BIENVENUE parent:{id} est prise, rien ne repart.
            await b.Service.ExecuterAsync(Maintenant.AddMinutes(5));
            Assert.Equal(2, b.Envois.Count);
        }

        [Fact]
        public async Task Accueil_enfant_cree_entre_la_requete_et_l_envoi_prend_la_version_avec_enfant()
        {
            // LE CAS D'EMILIE : 0 enfant au moment de la requête du lot, 1 enfant à la relecture → JAMAIS « ajoutez votre enfant ».
            var b = Accueil([Nouveau(1, 0)], _ => Nouveau(1, 1));

            await b.Service.ExecuterAsync(Maintenant);
            Assert.Equal(ObjetAvec, Assert.Single(b.Envois).Sujet);
        }

        [Fact]
        public async Task Accueil_annule_si_la_condition_n_est_plus_vraie()
        {
            // Relecture vide : parent banni, devenu admin, déjà accueilli… → rien ne part, rien n'est réservé.
            var b = Accueil([Nouveau(1, 0)], _ => null);

            Assert.Null(await b.Service.ExecuterAsync(Maintenant));
            Assert.Empty(b.Envois);
            b.Journal.Verify(j => j.ReserverAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Accueil_reporte_par_le_plafond_puis_part_au_passage_suivant()
        {
            var b = Accueil([Nouveau(1, 0)], _ => Nouveau(1, 0), plafondDepuis: Maintenant.AddHours(-2));
            Assert.Null(await b.Service.ExecuterAsync(Maintenant));
            Assert.Empty(b.Envois);

            // Le plafond se libère : le passage suivant l'envoie.
            b.Plafond.Setup(p => p.DejaServiAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<DateTime>(),
                    It.IsAny<IReadOnlyCollection<string>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((DateTime?)null);
            await b.Service.ExecuterAsync(Maintenant.AddMinutes(5));
            Assert.Single(b.Envois);
        }

        [Fact]
        public async Task Accueil_version_eteinte_ne_part_pas_l_autre_si()
        {
            var b = Accueil([Nouveau(1, 0), Nouveau(2, 1)], id => id == 1 ? Nouveau(1, 0) : Nouveau(2, 1), sansActif: false);
            await b.Service.ExecuterAsync(Maintenant);
            Assert.Equal("p2@famille.fr", Assert.Single(b.Envois).Destinataire);

            var eteints = Accueil([Nouveau(1, 0)], _ => Nouveau(1, 0), sansActif: false, avecActif: false);
            Assert.Null(await eteints.Service.ExecuterAsync(Maintenant));
            eteints.Journal.Verify(j => j.GetBienvenueAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Accueil_variables_par_connexion()
        {
            var v = BienvenueService.Variables(Nouveau(1, 0), "https://mimia.fr");
            Assert.Equal("Camille", v["prenom"].Texte);
            Assert.Equal("https://mimia.fr/connexion?suite=%2Feleves%2Fnouveau", v["lienEnfant"].Lien);
            Assert.Equal("https://mimia.fr/connexion?suite=%2Feleves", v["lienCours"].Lien);
            await Task.CompletedTask;
        }

        // ------------------------------------------------------------------ relance J+1 / J+3 : revérification et plafond

        private static readonly DateTime Soir = new(2026, 12, 8, 17, 5, 0, DateTimeKind.Utc); // 18 h 05 Paris
        private static readonly DateTime Hier = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

        private static (RelanceEssaiNonCommenceService Service, List<Envoi> Envois, Mock<IPlafondMarketing> Plafond) Relance(
            CandidatEssaiNonCommence candidat, CandidatEssaiNonCommence? relu, DateTime? plafondDepuis = null)
        {
            var modeles = new Mock<IModeleMailRepository>();
            foreach (var (code, id, sujet) in new[]
                     {
                         (CodeModeleMail.EssaiNonCommence, 40, RelanceEssaiNonCommence.ObjetPremierAvecEnfant),
                         (CodeModeleMail.EssaiNonCommenceSansEnfant, 41, RelanceEssaiNonCommence.ObjetPremierSansEnfant),
                         (CodeModeleMail.BienvenueSansEnfant, 50, ObjetSans),
                         (CodeModeleMail.BienvenueAvecEnfant, 51, ObjetAvec),
                     })
            {
                modeles.Setup(m => m.GetParCodeAsync(code, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
                {
                    Id = id, Code = code, Nature = NatureModeleMail.Automatique, Nom = code, Sujet = sujet, Titre = "t",
                    Texte = "Bonjour {{prenom}}", Actif = true,
                });
                modeles.Setup(m => m.GetPiecesAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
            }

            var journal = new Mock<IEnvoiAutomatiqueRepository>();
            journal.Setup(j => j.GetEssaiNonCommenceAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(),
                    It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([candidat]);
            journal.Setup(j => j.RelireEssaiNonCommenceAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                    It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(relu);
            var n = 0;
            journal.Setup(j => j.ReserverAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => ++n);

            var plafond = new Mock<IPlafondMarketing>();
            plafond.Setup(p => p.DejaServiAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<DateTime>(),
                    It.IsAny<IReadOnlyCollection<string>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(plafondDepuis);

            var envois = new List<Envoi>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.OuvrirSession()).Returns(() => new SessionFactice(envois));

            var composeur = new Mock<IComposeurModeleMail>();
            composeur.Setup(c => c.Composer(It.IsAny<ModeleMailDetail>(), It.IsAny<IReadOnlyList<PieceModeleMailContenu>>(),
                    It.IsAny<IReadOnlyDictionary<string, ValeurVariable>?>(), It.IsAny<string?>()))
                .Returns((ModeleMailDetail m, IReadOnlyList<PieceModeleMailContenu> _, IReadOnlyDictionary<string, ValeurVariable>? _, string? _) =>
                    new CourrielCompose(m.Sujet, new Dictionary<string, string>(), [], []));

            var service = new RelanceEssaiNonCommenceService(
                modeles.Object, journal.Object, composeur.Object, email.Object, new ConfigurationBuilder().Build(),
                Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }), NullLogger<RelanceEssaiNonCommenceService>.Instance,
                null, plafond.Object);

            return (service, envois, plafond);
        }

        private static CandidatEssaiNonCommence Essai(int enfants, int recus = 0) => new(1, "p1@famille.fr", "Camille", Hier, enfants, recus, null);

        [Fact]
        public void Relance_annulee_si_un_cours_a_commence_entre_temps()
        {
            var (service, envois, _) = Relance(Essai(0), relu: null); // la règle ne le trouve plus (cours, abonnement, désinscription)
            service.ExecuterAsync(Soir).GetAwaiter().GetResult();
            Assert.Empty(envois);
        }

        [Fact]
        public void Relance_annulee_si_l_enfant_a_ete_cree_ou_un_mail_manuel_est_parti()
        {
            // « Il ne manque plus que votre enfant » alors qu'il vient de le créer : JAMAIS.
            var (s1, e1, _) = Relance(Essai(0), relu: Essai(1));
            s1.ExecuterAsync(Soir).GetAwaiter().GetResult();
            Assert.Empty(e1);

            // Un envoi manuel entre la requête et l'envoi (déjà reçus 0 → 1).
            var (s2, e2, _) = Relance(Essai(0), relu: Essai(0, recus: 1));
            s2.ExecuterAsync(Soir).GetAwaiter().GetResult();
            Assert.Empty(e2);
        }

        [Fact]
        public void Relance_situation_inchangee_part_et_le_plafond_ignore_l_accueil()
        {
            var (service, envois, plafond) = Relance(Essai(0), relu: Essai(0));
            service.ExecuterAsync(Soir).GetAwaiter().GetResult();
            Assert.Equal(RelanceEssaiNonCommence.ObjetPremierSansEnfant, Assert.Single(envois).Sujet);

            // Le plafond est demandé SANS compter l'accueil (la relance reste à J+1 18 h, oui 7231 point 1).
            plafond.Verify(p => p.DejaServiAsync(1, "p1@famille.fr", It.IsAny<DateTime>(),
                It.Is<IReadOnlyCollection<string>?>(o => o != null && o.Contains(ObjetSans) && o.Contains(ObjetAvec)),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public void Relance_reportee_par_le_plafond()
        {
            var (service, envois, _) = Relance(Essai(0), relu: Essai(0), plafondDepuis: Soir.AddHours(-3));
            service.ExecuterAsync(Soir).GetAwaiter().GetResult();
            Assert.Empty(envois);
        }

        // ------------------------------------------------------------------ dépôt (base en mémoire + traduction SQL)

        private readonly Func<ContexteEnMemoire> _nouveau = ContexteEnMemoire.Fabrique();

        private async Task ParentAsync(int id, DateTime creeLe, int enfants = 0, bool admin = false, bool dejaAccueilli = false, string? mail = null)
        {
            await using var c = _nouveau();
            c.Parents.Add(new Dal.Entities.Parent
            {
                Id = id, IdentityUserId = $"id-{id}", Mail = mail ?? $"p{id}@famille.fr", Prenom = "Camille", DateCreation = creeLe,
                EstAdministrateur = admin,
            });
            for (var i = 0; i < enfants; i++)
            {
                c.Eleves.Add(new Dal.Entities.Eleve { Id = id * 100 + i, ParentId = id, Prenom = "Léa", DateCreation = creeLe });
            }
            if (dejaAccueilli)
            {
                c.EnvoisAutomatiques.Add(new EnvoiAutomatique
                {
                    CodeModele = Bienvenue.CodeJournal, ParentId = id, Cle = Bienvenue.Cle(id), Occurrence = creeLe, DateEnvoi = creeLe,
                    Statut = StatutEnvoiAutomatique.Envoye,
                });
            }
            await c.SaveChangesAsync();
        }

        [Fact]
        public async Task Depot_accueil_fenetre_enfants_et_deja_accueilli()
        {
            await ParentAsync(1, Maintenant.AddMinutes(-15));               // à accueillir, 0 enfant
            await ParentAsync(2, Maintenant.AddMinutes(-20), enfants: 1);   // à accueillir, 1 enfant
            await ParentAsync(3, Maintenant.AddMinutes(-5));                // trop récent (< 10 min)
            await ParentAsync(4, Maintenant.AddHours(-7));                  // trop ancien (> 6 h)
            await ParentAsync(5, Maintenant.AddMinutes(-15), dejaAccueilli: true);
            await ParentAsync(6, Maintenant.AddMinutes(-15), admin: true);
            await ParentAsync(7, Maintenant.AddMinutes(-15), mail: "adam@exemple.test");

            await using var c = _nouveau();
            var depot = new EnvoiAutomatiqueRepository(c);
            var lot = await depot.GetBienvenueAsync(Maintenant.AddHours(-6), Maintenant.AddMinutes(-10), [], 50);

            Assert.Equal([1, 2], lot.Select(l => l.ParentId).OrderBy(i => i).ToArray());
            Assert.Equal(0, lot.Single(l => l.ParentId == 1).NombreEnfants);
            Assert.Equal(1, lot.Single(l => l.ParentId == 2).NombreEnfants);

            // La relecture d'UN parent : même règle.
            Assert.Single(await depot.GetBienvenueAsync(Maintenant.AddHours(-6), Maintenant.AddMinutes(-10), [], 1, 2));
            Assert.Empty(await depot.GetBienvenueAsync(Maintenant.AddHours(-6), Maintenant.AddMinutes(-10), [], 1, 5));
        }

        [Fact]
        public void Depot_accueil_se_traduit_en_sql_server()
        {
            var options = new DbContextOptionsBuilder<SchoolWebAppDatabaseContext>()
                .UseSqlServer("Server=aucun.invalid;Database=SCHOOL_Database_Test;TrustServerCertificate=True;").Options;
            using var c = new SchoolWebAppDatabaseContext(options);
            var sql = new EnvoiAutomatiqueRepository(c).RequeteBienvenue(Maintenant.AddHours(-6), Maintenant.AddMinutes(-10), ["x@y.fr"]).ToQueryString();
            Assert.Contains("[EnvoiAutomatique]", sql);
            Assert.Contains("BIENVENUE", sql);
        }

        [Fact]
        public async Task Depot_mails_recus_par_parents_fenetre_et_meme_modele()
        {
            await using (var c = _nouveau())
            {
                c.Parents.Add(new Dal.Entities.Parent { Id = 1, IdentityUserId = "id-1", Mail = "a@famille.fr", DateCreation = Maintenant.AddDays(-30) });
                c.JournalMails.Add(new JournalMail { DateEnvoi = Maintenant.AddDays(-10), Destinataire = "a@famille.fr", ParentId = 1, Sujet = "Plus vous parrainez, moins vous payez", Gabarit = "diffusion" });
                c.JournalMails.Add(new JournalMail { DateEnvoi = Maintenant.AddDays(-9), Destinataire = "a@famille.fr", ParentId = 1, Sujet = "Autre vieux mail", Gabarit = "diffusion" });
                c.JournalMails.Add(new JournalMail { DateEnvoi = Maintenant.AddHours(-2), Destinataire = "a@famille.fr", ParentId = null, Sujet = "Confirmez votre adresse — Mimia", Gabarit = "confirmation" });
                c.JournalMails.Add(new JournalMail { DateEnvoi = Maintenant.AddHours(-1), Destinataire = "a@famille.fr", ParentId = 1, Sujet = "En copie", Gabarit = "diffusion", EnCopie = true });
                await c.SaveChangesAsync();
            }

            await using var l = _nouveau();
            var recus = await new EnvoiAutomatiqueRepository(l).GetMailsRecusParParentsAsync(
                [1], ["a@famille.fr"], Maintenant.AddHours(-24), "Plus vous parrainez, moins vous payez");

            Assert.Equal(2, recus.Count); // le même modèle (10 j) + le mail des 24 h par l'adresse ; ni le vieux, ni la copie
            Assert.Contains(recus, r => r.Sujet.StartsWith("Plus vous parrainez"));
            Assert.Contains(recus, r => r.Gabarit == "confirmation");
        }

        // ------------------------------------------------------------------ RECORRECTION Omar (13/12, tâche 0405)

        private int _seq = 1000;

        /// <summary>Un essai (offre 1), et selon le cas une conversation ou des secondes consommées sur un enfant.</summary>
        private async Task CoursAsync(int parentId, bool conversation = false, int secondes = 0)
        {
            await using var c = _nouveau();
            if (!await c.Offres.AnyAsync(o => o.Id == 1))
            {
                c.Offres.Add(new Offre { Id = 1, Code = "ESSAI", Libelle = "Essai", EstEssai = true, MinutesPotMensuel = 30, MinutesPlafondEnfant = 30, Active = true });
            }
            var a = ++_seq;
            c.Abonnements.Add(new Abonnement
            {
                Id = a, ParentId = parentId, OffreId = 1, DateDebut = Maintenant.AddDays(-5), PeriodeDebut = Maintenant.AddDays(-5),
                PeriodeFin = Maintenant.AddDays(25), DateCreation = Maintenant.AddDays(-5), Statut = StatutAbonnement.Actif,
            });
            if (conversation || secondes > 0)
            {
                var e = ++_seq;
                c.Eleves.Add(new Dal.Entities.Eleve { Id = e, ParentId = parentId, Prenom = "Léa", DateCreation = Maintenant.AddDays(-5) });
                if (conversation) c.Conversations.Add(new Dal.Entities.Conversation { Id = ++_seq, EleveId = e, MatiereId = 1, DateCreation = Maintenant });
                if (secondes > 0)
                {
                    c.ConsommationsEleves.Add(new ConsommationEleve
                    {
                        AbonnementId = a, EleveId = e, PeriodeDebut = Maintenant.AddDays(-5), SecondesConsommees = secondes, DerniereActivite = Maintenant,
                    });
                }
            }
            await c.SaveChangesAsync();
        }

        [Fact]
        public async Task Depot_accueil_exclut_le_parent_dont_un_cours_a_commence()
        {
            await ParentAsync(1, Maintenant.AddMinutes(-15));                 // essai, aucun cours → accueilli
            await CoursAsync(1);
            await ParentAsync(2, Maintenant.AddMinutes(-15));                 // une conversation → exclu
            await CoursAsync(2, conversation: true);
            await ParentAsync(3, Maintenant.AddMinutes(-15));                 // des secondes consommées → exclu
            await CoursAsync(3, secondes: 120);

            await using var c = _nouveau();
            var lot = await new EnvoiAutomatiqueRepository(c).GetBienvenueAsync(Maintenant.AddHours(-6), Maintenant.AddMinutes(-10), [], 50);
            Assert.Equal([1], lot.Select(l => l.ParentId).ToArray());
        }

        [Fact]
        public async Task Accueil_cours_commence_entre_la_requete_et_l_envoi_annule_condition()
        {
            // Le lot est lu : le parent 1 n'a aucun cours. Puis il lance le cours AVANT l'envoi : la relecture (même requête,
            // vraie base en mémoire) ne le rend plus → « annulé : condition », rien ne part, rien n'est réservé.
            await ParentAsync(1, Maintenant.AddMinutes(-15));
            await CoursAsync(1);

            await using var lecture = _nouveau();
            var depot = new EnvoiAutomatiqueRepository(lecture);
            var lot = await depot.GetBienvenueAsync(Maintenant.AddHours(-6), Maintenant.AddMinutes(-10), [], 50);
            Assert.Single(lot);

            await CoursAsync(1, conversation: true);

            await using var relecture = _nouveau();
            var relu = await new EnvoiAutomatiqueRepository(relecture)
                .GetBienvenueAsync(Maintenant.AddHours(-6), Maintenant.AddMinutes(-10), [], 1, 1);
            Assert.Empty(relu);

            var b = Accueil(lot, _ => relu.FirstOrDefault());
            Assert.Null(await b.Service.ExecuterAsync(Maintenant));
            Assert.Empty(b.Envois);
            b.Journal.Verify(j => j.ReserverAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Depot_avis_essai_exige_au_moins_un_cours_fait()
        {
            await ParentAsync(1, Maintenant.AddDays(-5));                     // essai sans cours → pas de demande d'avis
            await CoursAsync(1);
            await ParentAsync(2, Maintenant.AddDays(-5));                     // une conversation → demandé
            await CoursAsync(2, conversation: true);
            await ParentAsync(3, Maintenant.AddDays(-5));                     // des secondes consommées → demandé
            await CoursAsync(3, secondes: 600);

            await using var c = _nouveau();
            var cible = await new EnvoiAutomatiqueRepository(c).GetAvisEssaiAsync(Maintenant.AddDays(-14), Maintenant.AddDays(-3), 50);
            Assert.Equal([2, 3], cible.Select(d => d.ParentId).OrderBy(i => i).ToArray());
        }

        [Fact]
        public void Depot_avis_essai_et_accueil_se_traduisent_en_sql_server()
        {
            var options = new DbContextOptionsBuilder<SchoolWebAppDatabaseContext>()
                .UseSqlServer("Server=aucun.invalid;Database=SCHOOL_Database_Test;TrustServerCertificate=True;").Options;
            using var c = new SchoolWebAppDatabaseContext(options);
            var depot = new EnvoiAutomatiqueRepository(c);
            Assert.Contains("[Conversation", depot.RequeteAvisEssai(Maintenant.AddDays(-14), Maintenant.AddDays(-3)).ToQueryString());
            Assert.Contains("[Conversation", depot.RequeteBienvenue(Maintenant.AddHours(-6), Maintenant.AddMinutes(-10), []).ToQueryString());
        }

        [Theory]
        [InlineData("Bonjour {{prenom}},\n\nBienvenue", "Bonjour,\n\nBienvenue")]
        [InlineData("<p>Bonjour&nbsp;{{ prenom }},</p>", "<p>Bonjour,</p>")]
        [InlineData("Bonjour\u00A0{{prenom}} !", "Bonjour !")]
        [InlineData("{{prenom}}, votre enfant", ", votre enfant")]
        public void Prenom_vide_retire_la_variable_et_son_espace(string texte, string attendu) =>
            Assert.Equal(attendu, BienvenueService.RetirerPrenom(texte));

        [Fact]
        public async Task Accueil_prenom_vide_bonjour_virgule_sans_espace_et_prenom_garde_sinon()
        {
            var b = Accueil(
                [new CandidatBienvenue(1, "p1@famille.fr", null, Maintenant.AddMinutes(-15), 0),
                 new CandidatBienvenue(2, "p2@famille.fr", "  ", Maintenant.AddMinutes(-15), 1),
                 Nouveau(3, 0)],
                id => id switch
                {
                    1 => new CandidatBienvenue(1, "p1@famille.fr", null, Maintenant.AddMinutes(-15), 0),
                    2 => new CandidatBienvenue(2, "p2@famille.fr", "  ", Maintenant.AddMinutes(-15), 1),
                    _ => Nouveau(3, 0),
                });

            await b.Service.ExecuterAsync(Maintenant);

            // Les 2 modèles BIENVENUE_* : « Bonjour {{prenom}} … » → sans prénom, plus d'espace avant la suite.
            Assert.Equal(["Bonjour {{lienEnfant}}", "Bonjour {{lienEnfant}}", "Bonjour {{prenom}} {{lienEnfant}}"], b.Textes.ToArray());
            Assert.Equal(3, b.Envois.Count);
        }
    }
}
