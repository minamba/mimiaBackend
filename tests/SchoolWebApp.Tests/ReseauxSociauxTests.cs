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
            c = Corps(); c.Reseau = "tiktok"; Assert.NotNull(ReseauxReleves.Verifier(c));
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
    }
}
