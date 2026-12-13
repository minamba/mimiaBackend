using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Dal.Seed;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LA DEMANDE D'AVIS APRÈS 1 H DE COURS (Min's, 08/12/2026, 5445/5447 ; règles de Slimane et d'Othman) : sans base réelle
    /// ni envoi réel, aucun appel au modèle. Seuil 3 599 / 3 600 s, plusieurs enfants, avis / heure offerte déjà là, comptes
    /// exclus, désinscrits des avis, pas de période en cours, modèle 24 déjà reçu à la main, antérieurs, double passage.
    /// </summary>
    public class DemandeAvis1hTests
    {
        // ------------------------------------------------------------------ requête (vrai dépôt, base en mémoire)

        private readonly Func<ContexteEnMemoire> _nouveau = ContexteEnMemoire.Fabrique();
        private int _id = 1000;
        private static readonly DateTime Maintenant = new(2026, 12, 8, 17, 5, 0, DateTimeKind.Utc);
        private static readonly DateTime Debut = new(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);

        private async Task<int> ParentAsync(
            int[]? secondes = null, bool essai = false, bool admin = false, bool avis = false, bool cadeau = false,
            string? desabonne = null, bool banni = false, string? prenomEnfant = null, string? mail = null, int? id = null,
            DateTime? dateFin = null, DateTime? periodeFin = null, string statut = StatutAbonnement.Actif,
            string? journal = null)
        {
            var p = id ?? ++_id;
            var adresse = mail ?? $"parent{p}@famille.fr";
            await using var c = _nouveau();
            if (!await c.Offres.AnyAsync())
            {
                c.Offres.Add(new Offre { Id = 1, Code = "ESSAI", Libelle = "Essai", EstEssai = true, MinutesPotMensuel = 30, MinutesPlafondEnfant = 30, Active = true });
                c.Offres.Add(new Offre { Id = 2, Code = "SOLO", Libelle = "Solo", EstEssai = false, MinutesPotMensuel = 600, MinutesPlafondEnfant = 600, Active = true });
            }

            c.Parents.Add(new Dal.Entities.Parent
            {
                Id = p, IdentityUserId = $"id-{p}", Mail = adresse, Prenom = "Camille", DateCreation = Debut, EstAdministrateur = admin,
            });

            var a = ++_id;
            c.Abonnements.Add(new Abonnement
            {
                Id = a, ParentId = p, OffreId = essai ? 1 : 2, DateDebut = Debut, PeriodeDebut = Debut,
                PeriodeFin = periodeFin ?? Maintenant.AddDays(20), DateCreation = Debut, Statut = statut, DateFin = dateFin,
            });

            // UN ENFANT PAR VALEUR, chacun sur son propre abonnement-période : le cumul doit tout additionner.
            foreach (var s in secondes ?? [3600])
            {
                var e = ++_id;
                c.Eleves.Add(new Dal.Entities.Eleve { Id = e, ParentId = p, Prenom = prenomEnfant ?? "Léa", DateCreation = Debut });
                c.ConsommationsEleves.Add(new ConsommationEleve
                {
                    AbonnementId = a, EleveId = e, PeriodeDebut = Debut, SecondesConsommees = s, DerniereActivite = Maintenant,
                });
            }

            if (avis) c.AvisClients.Add(new AvisClient { ParentId = p, Note = 5, DateCreation = Maintenant, Publie = true });
            if (cadeau) c.CadeauxAvis.Add(new CadeauAvis { ParentId = p, Statut = CadeauAvis.Anterieur, CreeLe = Maintenant });
            if (desabonne is not null) c.DesabonnementsMail.Add(new DesabonnementMail { ParentId = p, Categorie = desabonne, DateCreation = Maintenant });
            if (banni) c.MailsBannis.Add(new MailBanni { Mail = adresse, DateCreation = Maintenant });
            if (journal is not null) c.JournalMails.Add(new JournalMail { DateEnvoi = Maintenant.AddDays(-1), Destinataire = adresse, Sujet = journal, Gabarit = "diffusion" });
            await c.SaveChangesAsync();
            return p;
        }

        private async Task<HashSet<int>> CibleAsync(params string[] exclues)
        {
            await using var c = _nouveau();
            return (await new EnvoiAutomatiqueRepository(c).GetDemandeAvis1hAsync(
                    exclues, DemandeAvis1h.ParentsExclusParDefaut, Maintenant, 500))
                .Select(d => d.ParentId).ToHashSet();
        }

        [Fact]
        public async Task Seuil_3599_non_3600_oui_et_cumul_de_plusieurs_enfants()
        {
            var a3599 = await ParentAsync(secondes: [3599]);
            var a3600 = await ParentAsync(secondes: [3600]);
            var deuxEnfants = await ParentAsync(secondes: [1800, 1800]);
            var deuxEnfantsJuste = await ParentAsync(secondes: [1800, 1799]);

            var ids = await CibleAsync();
            Assert.DoesNotContain(a3599, ids);
            Assert.Contains(a3600, ids);
            Assert.Contains(deuxEnfants, ids);
            Assert.DoesNotContain(deuxEnfantsJuste, ids);
        }

        [Fact]
        public async Task Exclusions_avis_cadeau_comptes_desabonnes_bannis()
        {
            var retenu = await ParentAsync();
            var desabonneDesOffres = await ParentAsync(desabonne: CategorieDesabonnement.Diffusion); // catégorie « avis » seule
            var exclus = new[]
            {
                await ParentAsync(avis: true),
                await ParentAsync(cadeau: true),
                await ParentAsync(admin: true),
                await ParentAsync(desabonne: CategorieDesabonnement.Avis),
                await ParentAsync(banni: true),
                await ParentAsync(prenomEnfant: "Test Adam"),
                await ParentAsync(mail: "adam@testeur.fr"),
                await ParentAsync(id: 84), // compte interne (Othman)
            };

            var ids = await CibleAsync(" ADAM@testeur.fr");
            Assert.Contains(retenu, ids);
            Assert.Contains(desabonneDesOffres, ids);
            Assert.All(exclus, e => Assert.DoesNotContain(e, ids));
        }

        [Fact]
        public async Task Pas_de_periode_en_cours_rien()
        {
            var payantEnCours = await ParentAsync(periodeFin: Maintenant.AddDays(-2)); // période renouvelée à la lecture
            var essaiEnCours = await ParentAsync(essai: true);
            var exclus = new[]
            {
                await ParentAsync(essai: true, periodeFin: Maintenant.AddHours(-1)), // essai expiré resté « Actif »
                await ParentAsync(dateFin: Maintenant.AddHours(-1)),                 // formule terminée
                await ParentAsync(statut: StatutAbonnement.Resilie),
            };

            var ids = await CibleAsync();
            Assert.Contains(payantEnCours, ids);
            Assert.Contains(essaiEnCours, ids);
            Assert.All(exclus, e => Assert.DoesNotContain(e, ids));
        }

        [Fact]
        public async Task Modele_24_deja_recu_a_la_main_rien()
        {
            await using (var c = _nouveau())
            {
                c.ModelesMail.Add(new ModeleMail { Id = 24, Nature = NatureModeleMail.Diffusion, Nom = "Demande d'avis : 1 h offerte", Sujet = "1 h offerte contre votre avis", Titre = "t", Texte = "x" });
                await c.SaveChangesAsync();
            }

            var recu = await ParentAsync(journal: "1 h offerte contre votre avis");
            var autre = await ParentAsync(journal: "Bienvenue sur Mimia");

            var ids = await CibleAsync();
            Assert.DoesNotContain(recu, ids);
            Assert.Contains(autre, ids);
        }

        [Fact]
        public async Task Anterieur_ou_deja_reserve_rien_mais_un_echec_se_retente()
        {
            var anterieur = await ParentAsync();
            var reserve = await ParentAsync();
            var echec = await ParentAsync();
            await using (var c = _nouveau())
            {
                foreach (var (p, statut) in new[] { (anterieur, StatutEnvoiAutomatique.Anterieur), (reserve, StatutEnvoiAutomatique.Reserve), (echec, StatutEnvoiAutomatique.Echec) })
                {
                    c.EnvoisAutomatiques.Add(new EnvoiAutomatique { CodeModele = CodeModeleMail.AvisDemande1h, ParentId = p, Cle = statut == StatutEnvoiAutomatique.Echec ? null : DemandeAvis1h.Cle(p), Occurrence = Maintenant, DateEnvoi = Maintenant, Statut = statut });
                }

                await c.SaveChangesAsync();
            }

            var ids = await CibleAsync();
            Assert.DoesNotContain(anterieur, ids);
            Assert.DoesNotContain(reserve, ids);
            Assert.Contains(echec, ids);
        }

        [Fact]
        public async Task Trois_echecs_on_arrete_deux_echecs_on_retente()
        {
            var deux = await ParentAsync();
            var trois = await ParentAsync();
            await using (var c = _nouveau())
            {
                foreach (var (p, n) in new[] { (deux, 2), (trois, DemandeAvis1h.EchecsMaximum) })
                {
                    for (var i = 0; i < n; i++)
                    {
                        c.EnvoisAutomatiques.Add(new EnvoiAutomatique { CodeModele = CodeModeleMail.AvisDemande1h, ParentId = p, Cle = $"parent:{p}|echec:{i}", Occurrence = Maintenant, DateEnvoi = Maintenant, Statut = StatutEnvoiAutomatique.Echec });
                    }
                }

                await c.SaveChangesAsync();
            }

            var ids = await CibleAsync();
            Assert.Contains(deux, ids);
            Assert.DoesNotContain(trois, ids);
        }

        [Fact]
        public async Task Domaines_de_test_ecartes_avant_la_limite_du_lot()
        {
            // Les 4 premiers parents (ordre des ids) sont des adresses de test : avec un lot de 1, le vrai parent passe quand même.
            foreach (var mail in new[] { "a@exemple.test", "b@EXEMPLE.invalid", "c@example.com", "d@example.org" })
            {
                await ParentAsync(mail: mail);
            }

            var vrai = await ParentAsync();
            await using var c = _nouveau();
            var lot = await new EnvoiAutomatiqueRepository(c).GetDemandeAvis1hAsync([], DemandeAvis1h.ParentsExclusParDefaut, Maintenant, 1);
            Assert.Equal([vrai], lot.Select(d => d.ParentId));
        }

        [Fact]
        public void La_cible_se_traduit_en_SQL()
        {
            using var c = new SchoolWebAppDatabaseContext(new DbContextOptionsBuilder<SchoolWebAppDatabaseContext>()
                .UseSqlServer("Server=aucun.invalid;Database=SCHOOL_Database_Test;TrustServerCertificate=True;").Options);
            var sql = new EnvoiAutomatiqueRepository(c).RequeteDemandeAvis1h(
                ["Sujet"], ["adam@exemple.invalid"], DemandeAvis1h.ParentsExclusParDefaut, DateTime.UtcNow).Take(50).ToQueryString();

            foreach (var table in new[] { "[ConsommationEleve]", "[AvisClient]", "[CadeauAvis]", "[EnvoiAutomatique]", "[JournalMail]", "[DesabonnementMail]", "[MailBanni]" })
            {
                Assert.Contains(table, sql);
            }

            Assert.Contains("SUM(", sql);
            if (Environment.GetEnvironmentVariable("MIMIA_TEST_SQL") is { Length: > 0 } fichier) File.WriteAllText(fichier, sql);
        }

        [Fact]
        public void Code_relie_categorie_avis_interrupteur_seul()
        {
            var code = CodeModeleMail.AvisDemande1h;
            Assert.True(CodeModeleMail.SurEvenement(code));
            Assert.True(CodeModeleMail.EstRelieAUnEnvoi(code));
            Assert.False(CodeModeleMail.EnvoiGenerique(code));
            Assert.Equal(CategorieDesabonnement.Avis, CodeModeleMail.Categorie(code));
            Assert.NotNull(CodeModeleMail.DestinatairesFixes(code));
        }

        // ------------------------------------------------------------------ migration : antérieurs marqués, rien envoyé

        private sealed class MigrationLisible : Dal.Migrations.AvisDemande1h
        {
            public IReadOnlyList<MigrationOperation> Operations()
            {
                var b = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
                Up(b);
                return b.Operations;
            }
        }

        [Fact]
        public void Migration_marque_les_anterieurs_et_cree_le_modele_eteint()
        {
            var sql = new MigrationLisible().Operations().OfType<SqlOperation>().Select(o => o.Sql).ToList();
            Assert.Equal(2, sql.Count);
            Assert.Contains("N'AVIS_DEMANDE_1H'", sql[0]);
            Assert.Contains("[actif]", sql[0]);
            Assert.Contains("0, 0, SYSUTCDATETIME()", sql[0]); // promotion 0, actif 0

            // LE TEXTE VALIDÉ À L'IDENTIQUE (Omar #1), sans dépendre du modèle manuel 24.
            Assert.Contains("N'" + ModeleAvisDemande1h.Texte.Replace("'", "''") + "'", sql[0]);
            Assert.Contains("N'" + ModeleAvisDemande1h.Sujet + "'", sql[0]);
            Assert.DoesNotContain("[nom] IN", sql[0]);
            Assert.DoesNotContain("1 h offerte", sql[0]);
            if (Environment.GetEnvironmentVariable("MIMIA_TEST_MIGRATION_SQL") is { Length: > 0 } fichier) File.WriteAllText(fichier, sql[0]);
            Assert.Contains("N'Anterieur'", sql[1]);
            Assert.Contains(">= 3600", sql[1]);
            Assert.Contains("CONCAT(N'parent:'", sql[1]); // même clé que l'envoi : l'index unique bloque tout doublon
        }

        [Fact]
        public void Texte_du_modele_egal_au_mail_valide_et_seme_tel_quel()
        {
            // SHA-256 (UTF-8, LF) de mail.html validé par Min's (livraison 2026-12-08_avis-auto-1h).
            var empreinte = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(ModeleAvisDemande1h.Texte))).ToLowerInvariant();
            Assert.Equal("70242928156baeccf465c57c90eb11adeab12ef86fd4c7d886258c07267d9ab7", empreinte);
            Assert.True(HtmlComplet.Est(ModeleAvisDemande1h.Texte));
            Assert.Contains("{{lien_desinscription}}", ModeleAvisDemande1h.Texte);
        }

        // ------------------------------------------------------------------ service (faux envoi, faux journal)

        private sealed record Envoi(string Destinataire, string Sujet, IDictionary<string, string> Valeurs, IReadOnlyDictionary<string, string>? EnTetes);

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
                envois.Add(new Envoi(destinataire, sujet, new Dictionary<string, string>(valeurs), enTetes));
                Envoyes++;
                return Task.FromResult(true);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        private static JetonDesabonnement Jetons() => new(
            new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Courrier:CleDesabonnement"] = "cle-de-test-uniquement-0123456789" }).Build(),
            Mock.Of<Microsoft.Extensions.Hosting.IHostEnvironment>(h => h.EnvironmentName == "Production"),
            Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
            NullLogger<JetonDesabonnement>.Instance);

        private static DiffusionService Diffusion()
        {
            var services = new ServiceCollection();
            services.AddScoped(_ => Mock.Of<IEnvoiAutomatiqueRepository>());
            services.AddSingleton(Mock.Of<IServiceEmail>());
            return new DiffusionService(
                services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), Jetons(), NullLogger<DiffusionService>.Instance);
        }

        private sealed class Banc
        {
            public required DemandeAvis1hService Service { get; init; }
            public required List<Envoi> Envois { get; init; }
            public required HashSet<string> Cles { get; init; }
            public required Mock<IEnvoiAutomatiqueRepository> Journal { get; init; }
        }

        private static Banc Construire(IReadOnlyList<DestinataireAutomatique> candidats, bool actif = true, bool reussit = true, string? texte = null)
        {
            var modeles = new Mock<IModeleMailRepository>();
            modeles.Setup(m => m.GetParCodeAsync(CodeModeleMail.AvisDemande1h, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
            {
                Id = 77, Code = CodeModeleMail.AvisDemande1h, Nature = NatureModeleMail.Automatique, Nom = "n",
                Sujet = "Votre avis compte", Titre = "t",
                Texte = texte ?? "Bonjour {{prenom}}, [[Donner mon avis]]({{lienAvis}}) — se désinscrire : {{lien_desinscription}}", Actif = actif,
            });
            modeles.Setup(m => m.GetPiecesAsync(77, It.IsAny<CancellationToken>())).ReturnsAsync([]);

            var cles = new HashSet<string>();
            var journal = new Mock<IEnvoiAutomatiqueRepository>();
            journal.Setup(j => j.GetDemandeAvis1hAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<IReadOnlyCollection<int>>(),
                    It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(candidats);
            // LA REVÉRIFICATION AVANT L'ENVOI (13/12/2026) : situation inchangée dans ce banc.
            journal.Setup(j => j.RelireDemandeAvis1hAsync(It.IsAny<int>(), It.IsAny<IReadOnlyCollection<string>>(),
                    It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            journal.Setup(j => j.ReserverAsync(CodeModeleMail.AvisDemande1h, It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string _, int _, string? cle, DateTime _, CancellationToken _) => cles.Add(cle!) ? cles.Count : (int?)null);

            var envois = new List<Envoi>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.OuvrirSession()).Returns(() => new SessionFactice(envois, reussit));

            var service = new DemandeAvis1hService(
                modeles.Object, journal.Object, new ComposeurModeleMail(Diffusion()), Diffusion(), Jetons(), email.Object,
                new ConfigurationBuilder().Build(), Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                NullLogger<DemandeAvis1hService>.Instance);

            return new Banc { Service = service, Envois = envois, Cles = cles, Journal = journal };
        }

        private static DestinataireAutomatique Candidat(int id, string? mail = null) => new(id, mail ?? $"p{id}@famille.fr", "Camille");

        [Fact]
        public async Task Modele_eteint_rien_pas_meme_la_requete()
        {
            var b = Construire([Candidat(1)], actif: false);
            Assert.Null(await b.Service.ExecuterAsync(Maintenant));
            Assert.Empty(b.Envois);
            b.Journal.Verify(j => j.GetDemandeAvis1hAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Un_seul_envoi_par_parent_meme_au_double_declenchement()
        {
            var b = Construire([Candidat(1), Candidat(2)]);

            Assert.Equal("2 envoyé(s), 0 échec(s)", await b.Service.ExecuterAsync(Maintenant));
            Assert.Contains("parent:1", b.Cles);

            // Deux passages (ou deux serveurs) : la clé est prise, rien ne repart.
            Assert.Null(await b.Service.ExecuterAsync(Maintenant.AddMinutes(5)));
            Assert.Equal(2, b.Envois.Count);
        }

        [Fact]
        public async Task Lien_de_desinscription_des_avis_et_entetes()
        {
            var b = Construire([Candidat(1)]);
            await b.Service.ExecuterAsync(Maintenant);
            var envoi = Assert.Single(b.Envois);
            var tout = string.Join(" ", envoi.Valeurs.Values);
            Assert.DoesNotContain("{{", tout);
            Assert.Contains("Camille", tout);
            Assert.Contains("/donner-mon-avis", tout);
            Assert.Contains("desabonnement", tout, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(envoi.EnTetes);
            Assert.True(envoi.EnTetes!.ContainsKey("List-Unsubscribe"));
        }

        [Fact]
        public async Task Mail_valide_compose_par_le_vrai_composeur_un_pied_jeton_avis()
        {
            var b = Construire([Candidat(1)], texte: ModeleAvisDemande1h.Texte);
            await b.Service.ExecuterAsync(Maintenant);
            var envoi = Assert.Single(b.Envois);
            var html = Assert.Single(envoi.Valeurs.Values, v => v.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase));

            Assert.DoesNotContain("{{", html);
            Assert.Contains("Camille", html);
            Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(html, "Ne plus recevoir").Count); // un seul pied

            // LE JETON DU LIEN, DÉCODÉ = CATÉGORIE « avis » (Omar #2).
            var jeton = System.Text.RegularExpressions.Regex.Match(html, @"/desabonnement\?jeton=([^""'&<\s]+)").Groups[1].Value;
            Assert.False(string.IsNullOrEmpty(jeton), "lien /desabonnement?jeton=… absent");
            var lu = Jetons().Lire(Uri.UnescapeDataString(jeton));
            Assert.NotNull(lu);
            Assert.Equal((1, CategorieDesabonnement.Avis), lu!.Value);
            // Le libellé que GET /desabonnement renvoie pour ce jeton : la page affiche « Ne plus recevoir les demandes d’avis ? ».
            Assert.Equal("les demandes d’avis", CategorieDesabonnement.Libelle(lu.Value.Categorie));

            Assert.True(envoi.EnTetes!.ContainsKey("List-Unsubscribe"));
            Assert.Contains("desabonnement", envoi.EnTetes["List-Unsubscribe"], StringComparison.OrdinalIgnoreCase);
            if (Environment.GetEnvironmentVariable("MIMIA_TEST_MAIL_HTML") is { Length: > 0 } fichier) File.WriteAllText(fichier, html);
        }

        [Fact]
        public async Task Adresse_de_test_ecartee_et_echec_rend_la_cle()
        {
            var b = Construire([Candidat(1, "c0200@exemple.test"), Candidat(2)]);
            await b.Service.ExecuterAsync(Maintenant);
            Assert.Equal(["p2@famille.fr"], b.Envois.Select(e => e.Destinataire));

            var ko = Construire([Candidat(3)], reussit: false);
            await ko.Service.ExecuterAsync(Maintenant);
            ko.Journal.Verify(j => j.LibererApresEchecAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
            ko.Journal.Verify(j => j.MarquerAsync(It.IsAny<int>(), StatutEnvoiAutomatique.Envoye, It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
