using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services.Reseaux;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// L'ONGLET « RÉSEAUX SOCIAUX », lot 1 (07/12/2026) — cas figés du plan validé par Min's (§ 5) : 1 et 2 (droits),
    /// 3 (clé du collecteur), 4 (jours comblés à 0), 5 (remplacement de la ligne du jour), 10 (jamais effacé).
    /// Base en mémoire : aucun SQL Server, aucune base touchée.
    /// </summary>
    public class ReseauxSociauxTests
    {
        private const string Cle = "cle-de-test-reseaux";

        private static CorpsReleves Corps((string pub, string jour, decimal depense, int essais)[]? jours = null, string releveLe = "2026-12-07T08:00:00Z")
        {
            var elements = new List<ElementEntrant>
            {
                new() { Type = "campagne", IdExterne = "C1", Nom = "Campagne test", Statut = "ACTIVE" },
                new() { Type = "ensemble", IdExterne = "E1", ParentIdExterne = "C1", Nom = "Ensemble", Statut = "ACTIVE" },
                new() { Type = "pub", IdExterne = "P1", ParentIdExterne = "E1", Nom = "Pub 1", Statut = "ACTIVE" },
                new() { Type = "pub", IdExterne = "P2", ParentIdExterne = "E1", Nom = "Pub 2", Statut = "PAUSED" },
            };
            return new CorpsReleves
            {
                Version = 1,
                Reseau = "meta_ads",
                ReleveLe = DateTime.Parse(releveLe, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal),
                Compte = new CompteEntrant { IdExterne = "act_1", Nom = "mimia" },
                Elements = elements,
                Releves = (jours ?? []).Select(j => new ReleveEntrant
                {
                    IdExterne = j.pub, Jour = DateOnly.Parse(j.jour), Depense = j.depense, Impressions = 1000, ClicsLien = 10, EssaisMeta = j.essais,
                    Autres = JsonDocument.Parse("{\"cpm\":5.2}").RootElement,
                }).ToList(),
            };
        }

        private static ReseauxController Controleur(
            SchoolWebAppDatabaseContext db, string? cleConfig = Cle, string? cleRecue = null, bool superAdmin = true, string[]? onglets = null)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync(onglets ?? []);
            var utilisateur = new Mock<ICurrentUserAccessor>();
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(cleConfig is null ? [] : [new KeyValuePair<string, string?>(ReseauxController.CleConfiguration, cleConfig)])
                .Build();
            var c = new ReseauxController(db, admin.Object, utilisateur.Object, config, NullLogger<ReseauxController>.Instance);
            var http = new DefaultHttpContext();
            if (cleRecue is not null) http.Request.Headers[ReseauxController.EnTeteCle] = cleRecue;
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid") };
            if (superAdmin) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));
            http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
            c.ControllerContext = new ControllerContext { HttpContext = http };
            return c;
        }

        private static int Statut(IActionResult r) => r switch
        {
            ObjectResult o => o.StatusCode ?? 200,
            StatusCodeResult s => s.StatusCode,
            _ => -1,
        };

        // ---------------------------------------------------------------- cas 3 : la clé du collecteur

        [Theory]
        [InlineData(Cle, null)]          // pas d'en-tête
        [InlineData(Cle, "")]            // en-tête vide
        [InlineData(Cle, "mauvaise")]    // mauvaise clé
        [InlineData(Cle, "cle-de-test-reseaux ")] // un espace de trop
        [InlineData(null, "")]           // aucune clé configurée, en-tête vide
        [InlineData(null, "n-importe")]  // aucune clé configurée : porte FERMÉE
        [InlineData("", "")]             // clé configurée vide : porte FERMÉE
        public async Task Cas3_MauvaiseCle_401_RienEcrit(string? cleConfig, string? recue)
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var r = await Controleur(db, cleConfig, recue).Releves(Corps([("P1", "2026-12-01", 5m, 1)]), default);

            Assert.Equal(401, Statut(r));
            await using var verif = nouveau();
            Assert.Equal(0, await verif.ReseauComptes.CountAsync());
            Assert.Equal(0, await verif.ReseauElements.CountAsync());
            Assert.Equal(0, await verif.ReseauRelevesJour.CountAsync());
        }

        [Fact]
        public async Task Cas3_BonneCle_200_Ecrit()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var r = await Controleur(db, Cle, Cle, superAdmin: false).Releves(Corps([("P1", "2026-12-01", 5m, 1)]), default);

            Assert.Equal(200, Statut(r));
            await using var verif = nouveau();
            Assert.Equal(1, await verif.ReseauComptes.CountAsync());
            Assert.Equal(4, await verif.ReseauElements.CountAsync());
            Assert.Equal(1, await verif.ReseauRelevesJour.CountAsync());
            var p1 = await verif.ReseauElements.Include(e => e.ParentElement).SingleAsync(e => e.IdExterne == "P1");
            Assert.Equal("E1", p1.ParentElement!.IdExterne);
            var e1 = await verif.ReseauElements.Include(e => e.ParentElement).SingleAsync(e => e.IdExterne == "E1");
            Assert.Equal("C1", e1.ParentElement!.IdExterne);
            Assert.Contains("\"cpm\"", (await verif.ReseauRelevesJour.SingleAsync()).Autres);
        }

        [Fact]
        public async Task Cas3_LaCleNOuvrePasLesGet_SansDroit403()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            // la bonne clé du collecteur, mais pas d'administrateur avec le droit « reseaux » → 403
            var r = await Controleur(db, Cle, Cle, superAdmin: false, onglets: ["mails"]).PubsMeta(null, null, default);
            Assert.Equal(403, Statut(r));
        }

        [Fact]
        public void Cas3_CleValide_TempsConstant_Et_Fermee_SansConfiguration()
        {
            Assert.True(ReseauxController.CleValide("abc", "abc"));
            Assert.False(ReseauxController.CleValide("abc", "abd"));
            Assert.False(ReseauxController.CleValide("abc", "ab"));
            Assert.False(ReseauxController.CleValide(null, "abc"));
            Assert.False(ReseauxController.CleValide("  ", "  "));
            Assert.False(ReseauxController.CleValide("abc", null));
        }

        // ---------------------------------------------------------------- cas 1 et 2 : les droits

        [Fact]
        public async Task Cas2_RoleAvecReseauxCoche_Voit()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var r = await Controleur(db, superAdmin: false, onglets: ["reseaux"]).PubsMeta(null, null, default);
            Assert.Equal(200, Statut(r));
        }

        [Fact]
        public void Cas2_LaCleReseauxEstUnDroitConnu()
        {
            Assert.Contains("reseaux", OngletsAdmin.Toutes);
            Assert.Equal(["reseaux"], OngletsAdmin.Lire("reseaux"));
        }

        // ---------------------------------------------------------------- cas 5 et 10 : remplacement, jamais effacé

        [Fact]
        public async Task Cas5_RelevéRepasse_RemplaceLaLigne_SansDoublon()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
                await new ReseauxReleves(db).EnregistrerAsync(
                    Corps([("P1", "2026-12-06", 5m, 1), ("P1", "2026-12-07", 1m, 0)], "2026-12-07T02:00:00Z"), DateTime.UtcNow, default);

            // 2e passage : Meta a corrigé le 06/12 et le 07/12 a avancé
            await using (var db = nouveau())
                await new ReseauxReleves(db).EnregistrerAsync(
                    Corps([("P1", "2026-12-06", 6.5m, 2), ("P1", "2026-12-07", 3m, 1)], "2026-12-07T08:00:00Z"), DateTime.UtcNow, default);

            await using var verif = nouveau();
            var lignes = await verif.ReseauRelevesJour.OrderBy(l => l.Jour).ToListAsync();
            Assert.Equal(2, lignes.Count);
            Assert.Equal(6.5m, lignes[0].Depense);
            Assert.Equal(2, lignes[0].EssaisMeta);
            Assert.Equal(3m, lignes[1].Depense);
            Assert.All(lignes, l => Assert.Equal(new DateTime(2026, 12, 7, 8, 0, 0, DateTimeKind.Utc), l.ReleveLe));
            Assert.Equal(4, await verif.ReseauElements.CountAsync());
        }

        [Fact]
        public async Task Cas5_MemeJourDeuxFoisDansLeMemeCorps_UneSeuleLigne()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
                await new ReseauxReleves(db).EnregistrerAsync(
                    Corps([("P1", "2026-12-06", 5m, 1), ("P1", "2026-12-06", 7m, 1)]), DateTime.UtcNow, default);
            await using var verif = nouveau();
            Assert.Equal(7m, (await verif.ReseauRelevesJour.SingleAsync()).Depense);
        }

        [Fact]
        public async Task Cas10_PubAbsenteDuRelevéSuivant_ResteEnBase_AvecSonStatut()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
                await new ReseauxReleves(db).EnregistrerAsync(Corps([("P2", "2026-12-02", 2m, 0)]), DateTime.UtcNow, default);

            var sansP2 = Corps([("P1", "2026-12-03", 1m, 0)]);
            sansP2.Elements!.RemoveAll(e => e.IdExterne == "P2");
            sansP2.Elements.Single(e => e.IdExterne == "P1").Statut = "DISAPPROVED";
            await using (var db = nouveau())
                await new ReseauxReleves(db).EnregistrerAsync(sansP2, DateTime.UtcNow, default);

            await using var verif = nouveau();
            var p2 = await verif.ReseauElements.SingleAsync(e => e.IdExterne == "P2");
            Assert.Equal("PAUSED", p2.Statut);
            Assert.Equal(1, await verif.ReseauRelevesJour.CountAsync(r => r.ElementId == p2.Id));
            Assert.Equal("DISAPPROVED", (await verif.ReseauElements.SingleAsync(e => e.IdExterne == "P1")).Statut);
        }

        [Fact]
        public async Task RelevéSurPubInconnue_Ignoré_PasDErreur()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var res = await new ReseauxReleves(db).EnregistrerAsync(Corps([("P9", "2026-12-06", 5m, 1)]), DateTime.UtcNow, default);
            Assert.Equal(1, res.Ignores);
            Assert.Equal(0, await db.ReseauRelevesJour.CountAsync());
        }

        [Fact]
        public void Verifier_RefuseLesCorpsMalFormes()
        {
            Assert.Null(ReseauxReleves.Verifier(Corps([("P1", "2026-12-06", 5m, 1)])));
            Assert.NotNull(ReseauxReleves.Verifier(null));
            var c = Corps(); c.Version = 2; Assert.NotNull(ReseauxReleves.Verifier(c));
            c = Corps(); c.Reseau = "linkedin"; Assert.NotNull(ReseauxReleves.Verifier(c));
            c = Corps(); c.Compte = null; Assert.NotNull(ReseauxReleves.Verifier(c));
            c = Corps(); c.Elements![0].Type = "inconnu"; Assert.NotNull(ReseauxReleves.Verifier(c));
            c = Corps([("P1", "2026-12-06", 5m, 1)]); c.Releves![0].Jour = null; Assert.NotNull(ReseauxReleves.Verifier(c));
        }

        // ---------------------------------------------------------------- cas 4 : pas de trou dans la courbe

        [Fact]
        public void Cas4_JoursComblesAZero_EntrePremiereEtDerniereDiffusion()
        {
            var j = ReseauxReleves.CompleterJours(
            [
                new JourPub(new DateOnly(2026, 12, 4), 3m, 100, 1, 0, 0, 0, 0, true),
                new JourPub(new DateOnly(2026, 12, 1), 5m, 100, 1, 0, 1, 0, 0, true),
            ]);
            Assert.Equal(4, j.Count);
            Assert.Equal(new DateOnly(2026, 12, 1), j[0].Jour);
            Assert.Equal(new DateOnly(2026, 12, 4), j[3].Jour);
            Assert.Equal(0m, j[1].Depense);
            Assert.False(j[1].Mesure);
            Assert.Equal(0m, j[2].Depense);
            Assert.True(j[3].Mesure);
            Assert.Empty(ReseauxReleves.CompleterJours([]));
        }

        [Fact]
        public async Task PubsMeta_Periode_Comblement_EssaisBase()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                await new ReseauxReleves(db).EnregistrerAsync(
                    Corps([("P1", "2026-12-01", 5m, 1), ("P1", "2026-12-04", 2m, 0)]), DateTime.UtcNow, default);
                // essais EN BASE : un compte de repères, sans rien lire d'autre (cas 9 et 20)
                db.ReperesMeta.Add(new RepereMetaParent { ParentId = 1, Fbp = "fb.1", Navigateur = "x", ReleveLe = DateTime.UtcNow, EssaiEnvoyeLe = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc) });
                db.ReperesMeta.Add(new RepereMetaParent { ParentId = 2, Fbp = "fb.2", Navigateur = "x", ReleveLe = DateTime.UtcNow, EssaiEnvoyeLe = new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc) });
                db.ReperesMeta.Add(new RepereMetaParent { ParentId = 3, Fbp = "fb.3", Navigateur = "x", ReleveLe = DateTime.UtcNow });
                await db.SaveChangesAsync();
            }

            await using var lecture = nouveau();
            var r = await Controleur(lecture).PubsMeta(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3), default);
            var json = JsonDocument.Parse(JsonSerializer.Serialize(((ObjectResult)r).Value)).RootElement;

            Assert.Equal(1, json.GetProperty("essaisBase").GetInt32());
            // « dernier relevé » = l'heure de RÉCEPTION par le site (pas l'horloge du collecteur) : il y a un instant.
            var dernier = json.GetProperty("dernierReleve").GetDateTime().ToUniversalTime();
            Assert.InRange(dernier, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(1));
            var pubs = json.GetProperty("pubs").EnumerateArray().ToList();
            Assert.Equal(2, pubs.Count);
            var p1 = pubs.Single(p => p.GetProperty("IdExterne").GetString() == "P1");
            Assert.Equal("Campagne test", p1.GetProperty("campagne").GetProperty("Nom").GetString());
            var jours = p1.GetProperty("jours").EnumerateArray().Select(j => j.GetProperty("jour").GetString()).ToList();
            Assert.Equal(["2026-12-01", "2026-12-02", "2026-12-03"], jours); // 04/12 hors période ; 02 et 03 comblés à 0
            Assert.Equal(0m, p1.GetProperty("jours")[1].GetProperty("Depense").GetDecimal());
            var p2 = pubs.Single(p => p.GetProperty("IdExterne").GetString() == "P2");
            Assert.Empty(p2.GetProperty("jours").EnumerateArray());
        }
        // ---------------------------------------------------------------- lot 2 : pastilles d'Othman (cas 11)

        private static PubAJuger Pub(decimal dep, long impr, long clics, int essais = 0, int abos = 0, decimal dep24 = 5m, string statut = "ACTIVE", string campagne = "CBO principale") =>
            new(statut, campagne, dep, impr, clics, essais, abos, dep24);

        [Fact]
        public void Cas11_JeuB_EtatDu0212_CommeOthman()
        {
            // montants Meta BRUTS (HT affichée par Meta), sans × 1,20 (décision d'Othman du 07/12)
            Assert.Equal("vert", SeuilsOthman.Juger(Pub(15.40m, 1726, 28), false).Code);           // Fil rouge 1,62 % / 0,55 €
            var bulle = SeuilsOthman.Juger(Pub(6.60m, 694, 14), false);                               // La Bulle vide
            Assert.Equal("trop_tot", bulle.Code);
            Assert.Equal("vert", bulle.Tendance);
            Assert.Equal("veille", SeuilsOthman.Juger(Pub(3.53m, 403, 2, dep24: 0.16m), false).Code); // La Boucle
        }

        [Theory]
        [InlineData(20, 2000, 10, "rouge")]   // CTR 0,5 %
        [InlineData(20, 1000, 15, "rouge")]   // CTR 1,5 % mais CPC 1,60 €
        [InlineData(12, 1000, 10, "rouge")]   // CTR 1 % mais CPC 1,20 € > 1,00 €
        [InlineData(10, 1000, 10, "jaune")]   // CPC 1,00 € pile : pas rouge
        [InlineData(84, 10000, 100, "jaune")] // CPC Meta 0,84 € : pas rouge (rouge à tort avec × 1,20)
        [InlineData(10, 1000, 14, "jaune")]   // CTR 1,4 %, CPC 0,71 € → surveiller
        [InlineData(10, 1000, 20, "vert")]    // CTR 2 %, CPC 0,60 €
        public void Cas11_JeuB_Seuils(decimal dep, long impr, long clics, string attendu)
        {
            var p = SeuilsOthman.Juger(Pub(dep, impr, clics), false);
            Assert.Equal(attendu, p.Code);
            Assert.DoesNotMatch("(?i)coup|pause|garder", p.Raison); // règle de Min's : libellés neutres
        }

        [Theory]
        [InlineData(12, 0, 0, "rouge")]    // 12 € Meta, 0 essai
        [InlineData(11, 0, 0, "jaune")]    // 11 € Meta, 0 essai : pas encore 12 € (rouge à tort avec × 1,20)
        [InlineData(20, 2, 0, "rouge")]    // 10 €/essai > 8 € après 16 €
        [InlineData(15, 1, 0, "jaune")]    // 15 €/essai mais pas encore 16 € dépensés
        [InlineData(16, 1, 0, "rouge")]    // 16 €/essai après 16 €
        [InlineData(20, 4, 0, "jaune")]    // 5 €/essai
        [InlineData(20, 8, 0, "vert")]     // 2,50 €/essai
        [InlineData(60, 20, 1, "rouge")]   // 60 € par abonné > 40 €
        [InlineData(60, 20, 2, "vert")]    // 30 € par abonné, 3 €/essai
        public void Cas11_JeuA_Seuils(decimal dep, int essais, int abos, string attendu)
        {
            var p = SeuilsOthman.Juger(Pub(dep, 5000, 100, essais, abos), true);
            Assert.Equal(attendu, p.Code);
            Assert.DoesNotMatch("(?i)coup|pause|garder", p.Raison);
        }

        [Fact]
        public void Cas11_PasDePastilleSurInactiveNiInteraction_EtTropTotJamaisRouge()
        {
            Assert.Equal("inactive", SeuilsOthman.Juger(Pub(50, 5000, 5, statut: "PAUSED"), false).Code);
            Assert.Equal("hors_seuils", SeuilsOthman.Juger(Pub(50, 5000, 5, campagne: "Interaction Q1 devoirs"), false).Code);
            var tot = SeuilsOthman.Juger(Pub(5, 5000, 1), false); // 5 € < 8 € : jamais 🔴, tendance rouge
            Assert.Equal("trop_tot", tot.Code);
            Assert.Equal("rouge", tot.Tendance);
            Assert.Equal("trop_tot", SeuilsOthman.Juger(Pub(50, 700, 20), false).Code); // < 800 impressions
            Assert.Equal("trop_tot", SeuilsOthman.Juger(Pub(7, 5000, 100), false).Code); // 7 € Meta : encore trop tôt (8,40 € avec × 1,20)
            Assert.NotEqual("trop_tot", SeuilsOthman.Juger(Pub(8, 5000, 100), false).Code); // 8 € pile : on juge
            Assert.Equal("veille", SeuilsOthman.Juger(Pub(50, 5000, 100, dep24: 0.90m), false).Code); // 0,90 €/24 h : veille (1,08 € avec × 1,20)
            Assert.NotEqual("veille", SeuilsOthman.Juger(Pub(50, 5000, 100, dep24: 1m), false).Code);
        }

        [Fact]
        public void Cas11_SuiviFiable_Et_Depense24h()
        {
            Assert.False(SeuilsOthman.SuiviFiable(0, 0, 1)); // cas actuel : 0 essai vu, 1 en base
            Assert.True(SeuilsOthman.SuiviFiable(3, 0, 0));
            Assert.True(SeuilsOthman.SuiviFiable(3, 4, 5));
            Assert.False(SeuilsOthman.SuiviFiable(3, 3, 5));
            var j = new DateOnly(2026, 12, 7);
            var parJour = new Dictionary<DateOnly, decimal> { [j] = 0.5m, [j.AddDays(-1)] = 2.4m, [j.AddDays(-2)] = 9m };
            Assert.Equal(0.5m + 2.4m * 18m / 24m, SeuilsOthman.Depense24h(parJour, j, 6)); // relevé à 6 h
        }

        /// <summary>
        /// JEU A/B (09/12/2026) : Meta compte hier + aujourd'hui (jours de Paris, aujourd'hui arrêté au relevé) ; la base
        /// était sur 48 h glissantes jusqu'à maintenant → faux écart. Même fenêtre des deux côtés désormais.
        /// </summary>
        [Fact]
        public void JeuAB_meme_fenetre_que_Meta_hier_et_aujourd_hui_jusqu_au_releve()
        {
            var paris = ReseauxController.FuseauParis();
            var releve = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);           // 11 h à Paris
            var (debut, fin) = SeuilsOthman.FenetreSuivi(new DateOnly(2026, 12, 9), releve, paris);
            Assert.Equal(new DateTime(2026, 12, 7, 23, 0, 0), debut);                     // 08/12 0 h à Paris (hiver, UTC+1)
            Assert.Equal(new DateTime(2026, 12, 9, 10, 0, 0), fin);

            // un essai d'avant-hier 23 h 30 (Paris) : dans les anciennes 48 h glissantes, HORS des jours de Meta
            var avantHierSoir = new DateTime(2026, 12, 7, 22, 30, 0);
            Assert.True(avantHierSoir >= releve.AddHours(-48));
            Assert.False(avantHierSoir >= debut);
            // l'été (UTC+2) : minuit de Paris = 22 h UTC la veille
            var (debutEte, _) = SeuilsOthman.FenetreSuivi(new DateOnly(2026, 7, 10), new DateTime(2026, 7, 10, 8, 0, 0), paris);
            Assert.Equal(new DateTime(2026, 7, 8, 22, 0, 0), debutEte);
        }

        [Fact]
        public async Task Cas11_PubsMeta_RenvoieLaPastille_SurToutLHistorique()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var auj = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ReseauxController.FuseauParis()));
            await using (var db = nouveau())
                await new ReseauxReleves(db).EnregistrerAsync(
                    Corps([("P1", auj.AddDays(-20).ToString("yyyy-MM-dd"), 30m, 0), ("P1", auj.ToString("yyyy-MM-dd"), 5m, 0)],
                        DateTime.UtcNow.ToString("o")), DateTime.UtcNow, default);
            await using var lecture = nouveau();
            // période = aujourd'hui seulement : la pastille juge quand même les 35 € depuis le lancement
            var r = await Controleur(lecture).PubsMeta(auj, auj, default);
            var json = JsonDocument.Parse(JsonSerializer.Serialize(((ObjectResult)r).Value)).RootElement;
            var p1 = json.GetProperty("pubs").EnumerateArray().Single(p => p.GetProperty("IdExterne").GetString() == "P1");
            var pastille = p1.GetProperty("pastille");
            Assert.Equal("rouge", pastille.GetProperty("Code").GetString()); // jeu B : 2000 impr., 20 clics → CTR 1 %, CPC 2,10 €
            Assert.Equal("B", pastille.GetProperty("Jeu").GetString());
            var p2 = json.GetProperty("pubs").EnumerateArray().Single(p => p.GetProperty("IdExterne").GetString() == "P2");
            Assert.Equal("inactive", p2.GetProperty("pastille").GetProperty("Code").GetString());
        }

        // ---------------------------------------------------------------- lot 2 : Instagram

        [Fact]
        public async Task Instagram_RelevéEnregistré_PuisRelu_SansInventer()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var corps = new CorpsReleves
            {
                Version = 1, Reseau = "instagram", ReleveLe = DateTime.UtcNow,
                Compte = new CompteEntrant { IdExterne = "1784", Nom = "@mimiaoff" },
                Elements =
                [
                    new() { Type = "reel", IdExterne = "M1", Nom = "Reel devoirs", Statut = "PUBLIE", Lien = "https://www.instagram.com/reel/x/",
                            PublieLe = new DateTime(2026, 12, 5, 23, 30, 0, DateTimeKind.Utc), Cumule = true },
                    new() { Type = "post", IdExterne = "M2", Nom = "Post", Statut = "PUBLIE", PublieLe = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), Cumule = true },
                ],
                Releves =
                [
                    new() { IdExterne = "M1", Jour = new DateOnly(2026, 12, 6), Vues = 100, Portee = 80, Jaime = 5, DureeMoyenneVueMs = 4200 },
                    new() { IdExterne = "M1", Jour = new DateOnly(2026, 12, 7), Vues = 150, Portee = 110, Jaime = 7, DureeMoyenneVueMs = 4300 },
                ],
                ComptesJour = [new() { Jour = new DateOnly(2026, 12, 7), Abonnes = 321, Publications = 12 }],
            };
            Assert.Null(ReseauxReleves.Verifier(corps));
            await using (var db = nouveau())
                await new ReseauxReleves(db).EnregistrerAsync(corps, DateTime.UtcNow, default);

            await using var lecture = nouveau();
            var r = await Controleur(lecture).Instagram(default);
            var json = JsonDocument.Parse(JsonSerializer.Serialize(((ObjectResult)r).Value)).RootElement;
            var compte = json.GetProperty("comptes")[0];
            Assert.Equal("@mimiaoff", compte.GetProperty("Nom").GetString());
            Assert.Single(compte.GetProperty("jours").EnumerateArray()); // cas 14 : rien avant le 1er relevé
            var pubs = json.GetProperty("publications").EnumerateArray().ToList();
            Assert.Equal("M1", pubs[0].GetProperty("IdExterne").GetString()); // la plus récente d'abord
            Assert.Equal("2026-12-06", pubs[0].GetProperty("jourPublication").GetString()); // 23h30 UTC = 00h30 à Paris
            var j = pubs[0].GetProperty("jours")[1];
            Assert.Equal(150, j.GetProperty("Vues").GetInt64());
            Assert.Equal(JsonValueKind.Null, j.GetProperty("TauxPassage").ValueKind); // cas 13 : non fourni → null, jamais 0
            Assert.Equal(JsonValueKind.Null, j.GetProperty("Enregistrements").ValueKind);
        }

        [Fact]
        public async Task Instagram_SansDroit_403()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            Assert.Equal(403, Statut(await Controleur(db, superAdmin: false, onglets: ["parents"]).Instagram(default)));
        }

        // ---------------------------------------------------------------- contrôle Omar 07/12 : VRAI corps JSON du collecteur

        /// <summary>Corps tel que le collecteur l'envoie, avec les dates BRUTES de Meta (« +0100 » sans deux-points).</summary>
        private const string CorpsMetaBrut = """
            {
              "version": 1, "reseau": "meta_ads", "source": "graph_api", "releve_le": "2026-12-07T09:30:00+0100",
              "compte": { "id_externe": "act_1", "nom": "mimia" },
              "elements": [
                { "type": "campagne", "id_externe": "C1", "parent_id_externe": null, "nom": "CBO", "statut": "ACTIVE", "vignette_url": null, "publie_le": "2026-12-01T04:48:54+0100", "cumule": false },
                { "type": "ensemble", "id_externe": "E1", "parent_id_externe": "C1", "nom": "Broad", "statut": "ACTIVE", "vignette_url": null, "publie_le": "2026-12-01T04:48:54+0000", "cumule": false },
                { "type": "pub", "id_externe": "P1", "parent_id_externe": "E1", "nom": "Fil rouge", "statut": "ACTIVE", "vignette_url": "https://x/v.jpg", "publie_le": "2026-12-06T15:40:27+0100", "cumule": false },
                { "type": "pub", "id_externe": "P2", "parent_id_externe": "77", "nom": "Supprimée", "statut": "INCONNU", "vignette_url": null, "publie_le": "pas une date", "cumule": false },
                { "id_externe": "P3", "parent_id_externe": "E1", "nom": "Sans type", "statut": "PAUSED", "publie_le": 1733500000, "cumule": false }
              ],
              "releves": [
                { "id_externe": "P1", "jour": "2026-12-06", "depense": 12.34, "impressions": 900, "portee": 800, "clics": 20, "clics_lien": 12, "vues": null, "vues_3s": 300,
                  "jaime": null, "commentaires": null, "enregistrements": null, "partages": null, "duree_moyenne_vue_ms": null, "taux_passage": null,
                  "essais_meta": 2, "abonnements_meta": 0, "autres": { "cpm": 13.7 } },
                { "id_externe": "P2", "jour": "2026-12-06", "depense": 1.5, "impressions": 100, "essais_meta": null, "autres": null }
              ],
              "comptes_jour": []
            }
            """;

        [Fact]
        public async Task CorpsReelDuCollecteur_DatesMetaSansDeuxPoints_DeserialiseEtEnregistre()
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web); // = options MVC du site (AddControllers sans AddJsonOptions)
            var corps = JsonSerializer.Deserialize<CorpsReleves>(CorpsMetaBrut, options);
            Assert.NotNull(corps);
            Assert.Null(ReseauxReleves.Verifier(corps));
            Assert.Equal(new DateTime(2026, 12, 7, 8, 30, 0, DateTimeKind.Utc), corps!.ReleveLe);
            Assert.Equal(new DateTime(2026, 12, 6, 14, 40, 27, DateTimeKind.Utc), corps.Elements![2].PublieLe); // +0100 → UTC
            Assert.Equal(new DateTime(2026, 12, 1, 4, 48, 54, DateTimeKind.Utc), corps.Elements[1].PublieLe);   // +0000
            Assert.Null(corps.Elements[3].PublieLe); // illisible → null, pas 400
            Assert.Null(corps.Elements[4].PublieLe); // nombre au lieu d'un texte → null, pas 400

            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var res = await new ReseauxReleves(db).EnregistrerAsync(corps, DateTime.UtcNow, default);
                Assert.Equal(2, res.Releves);
                Assert.Equal(0, res.Ignores);
            }
            await using var verif = nouveau();
            Assert.Equal(5, await verif.ReseauElements.CountAsync());
            var p1 = await verif.ReseauElements.SingleAsync(e => e.IdExterne == "P1");
            Assert.Equal(new DateTime(2026, 12, 6, 14, 40, 27), p1.PublieLe);
            var p3 = await verif.ReseauElements.SingleAsync(e => e.IdExterne == "P3");
            Assert.Equal("pub", p3.Type); // sans type → type par défaut du réseau (meta_ads → pub)
            var ligne = await verif.ReseauRelevesJour.SingleAsync(r => r.Element.IdExterne == "P1");
            Assert.Equal(12.34m, ligne.Depense);
            Assert.Equal(new DateTime(2026, 12, 7, 8, 30, 0), ligne.ReleveLe);
        }

        [Fact]
        public async Task CorpsReelPassantParLeControleur_DatesMeta_200()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var corps = JsonSerializer.Deserialize<CorpsReleves>(CorpsMetaBrut, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.Equal(200, Statut(await Controleur(db, cleRecue: Cle).Releves(corps, default)));
        }

        [Fact]
        public void TypesInstagram_Connus_EtTypeParDefautDuReseau()
        {
            foreach (var t in new[] { "post", "carrousel", "reel", "story" }) Assert.Contains(t, ReseauxReleves.TypesConnus);
            Assert.Equal("post", ReseauxReleves.TypeNormalise(null, "instagram"));
            Assert.Equal("pub", ReseauxReleves.TypeNormalise("", "meta_ads"));
            Assert.Equal("reel", ReseauxReleves.TypeNormalise(" REEL ", "instagram"));
            var json = """
                { "version": 1, "reseau": "instagram", "releve_le": "2026-12-07T08:00:00.000Z", "compte": { "id_externe": "ig1", "nom": "@mimiaoff" },
                  "elements": [
                    { "type": "post", "id_externe": "M1", "publie_le": "2026-12-06T15:40:27+0000", "cumule": true },
                    { "type": "carrousel", "id_externe": "M2", "publie_le": "2026-12-05T10:00:00.000Z", "cumule": true },
                    { "type": "reel", "id_externe": "M3", "publie_le": "2026-12-04T10:00:00+0100", "cumule": true },
                    { "type": "story", "id_externe": "M4", "publie_le": null, "cumule": true },
                    { "id_externe": "M5", "cumule": true } ],
                  "releves": [], "comptes_jour": [ { "jour": "2026-12-07", "abonnes": 120 } ] }
                """;
            var corps = JsonSerializer.Deserialize<CorpsReleves>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.Null(ReseauxReleves.Verifier(corps));
        }
    }
}
