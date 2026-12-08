using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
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
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// YOUTUBE (08/12/2026, Min's 5335-5336) : le VRAI corps du collecteur VPS (niveau 1, `--essai` du 08/12) et le niveau 2
    /// (chiffres du jour YouTube Analytics) passent par le MÊME `POST /admin/reseaux/releves`. Base en mémoire, aucun SQL.
    /// </summary>
    public class ReseauxYoutubeTests
    {
        private const string Cle = "cle-de-test-youtube";
        private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web); // = options MVC du site

        private static string Fichier(string nom) =>
            System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "YoutubeReseaux", nom)));

        private static JsonObject Niveau1() => JsonNode.Parse(Fichier("exemple-corps-youtube-niveau1-reel.json"))!.AsObject();

        /// <summary>Le corps réel niveau 1 + les tableaux de l'extrait niveau 2 (fusion comme le fera le collecteur).</summary>
        private static JsonObject Niveau1Et2()
        {
            var corps = Niveau1();
            var n2 = JsonNode.Parse(Fichier("exemple-niveau2-extrait.json"))!.AsObject();
            foreach (var cle in new[] { "niveau2", "analytique_videos_jour", "analytique_chaine_jour" })
                corps[cle] = n2[cle]!.DeepClone();
            return corps;
        }

        private static CorpsReleves Lire(JsonObject o) => JsonSerializer.Deserialize<CorpsReleves>(o.ToJsonString(), Web)!;

        private static ReseauxController Controleur(SchoolWebAppDatabaseContext db, bool superAdmin = true, string[]? onglets = null)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync(onglets ?? []);
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection([new KeyValuePair<string, string?>(ReseauxController.CleConfiguration, Cle)])
                .Build();
            var c = new ReseauxController(db, admin.Object, new Mock<ICurrentUserAccessor>().Object, config, NullLogger<ReseauxController>.Instance);
            var http = new DefaultHttpContext();
            http.Request.Headers[ReseauxController.EnTeteCle] = Cle;
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid") };
            if (superAdmin) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));
            http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
            c.ControllerContext = new ControllerContext { HttpContext = http };
            return c;
        }

        private static async Task<(int Statut, ResultatReleves? Res)> Envoyer(Func<SchoolWebAppDatabaseContext> nouveau, JsonObject corps)
        {
            await using var db = nouveau();
            var r = await Controleur(db).Releves(Lire(corps), default);
            var o = Assert.IsAssignableFrom<ObjectResult>(r);
            return (o.StatusCode ?? 200, o.Value as ResultatReleves);
        }

        [Fact]
        public void Youtube_ReseauEtTypesConnus_VideoParDefaut()
        {
            Assert.Contains("youtube", ReseauxReleves.ReseauxConnus);
            Assert.Contains("short", ReseauxReleves.TypesConnus);
            Assert.Contains("video", ReseauxReleves.TypesConnus);
            Assert.Equal("video", ReseauxReleves.TypeNormalise(null, "youtube"));
            Assert.Equal("short", ReseauxReleves.TypeNormalise(" Short ", "youtube"));
        }

        [Fact]
        public async Task CorpsReelNiveau1_200_EtEnregistre()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var (statut, res) = await Envoyer(nouveau, Niveau1());
            Assert.Equal(200, statut);
            Assert.Equal(1, res!.Releves);
            Assert.Equal(0, res.Ignores);
            Assert.Equal(0, res.Analytiques); // niveau2 = pas_autorise, tableaux vides

            await using var v = nouveau();
            var el = await v.ReseauElements.SingleAsync();
            Assert.Equal(("youtube", "video", "Y2bOTdq_5QI", true), (el.Reseau, el.Type, el.IdExterne, el.Cumule));
            Assert.Equal(new DateTime(2026, 12, 7, 23, 35, 40), el.PublieLe);
            var l = await v.ReseauRelevesJour.SingleAsync();
            Assert.Equal((8L, 1L, 0L), (l.Vues, l.Jaime, l.Commentaires));
            Assert.Null(l.Impressions); // non fourni → null, jamais 0
            Assert.Equal(45, ReseauxController.DureeS(l.Autres));
            var cj = await v.ReseauComptesJour.SingleAsync();
            Assert.Equal((0L, 1), (cj.Abonnes, cj.Publications));
            Assert.Equal(0, await v.ReseauAnalytiquesJour.CountAsync());
        }

        [Fact]
        public async Task Niveau2_Ecrit_PuisRemplaceAuMemeJour()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var (statut, res) = await Envoyer(nouveau, Niveau1Et2());
            Assert.Equal(200, statut);
            Assert.Equal(2, res!.Analytiques);

            // 2e passage : mêmes jours, chiffres corrigés par YouTube → REMPLACEMENT, pas de 2e ligne
            var second = Niveau1Et2();
            second["analytique_videos_jour"]![0]!["vues"] = 11;
            second["analytique_videos_jour"]![0]!["sources_vues"] = new JsonObject { ["fil_shorts"] = 9, ["nouvelle_source"] = 2 };
            second["analytique_chaine_jour"]![0]!["vues"] = 20;
            (statut, res) = await Envoyer(nouveau, second);
            Assert.Equal(200, statut);
            Assert.Equal(2, res!.Analytiques);

            await using var v = nouveau();
            var a = await v.ReseauAnalytiquesJour.SingleAsync();
            Assert.Equal((new DateOnly(2026, 12, 6), 11L, 2m, 30m, 66.5m), (a.Jour, a.Vues, a.MinutesRegardees, a.DureeMoyenneVueS, a.PourcentageMoyenVu));
            var sources = ReseauxController.Sources(a.Sources);
            Assert.Equal(9, sources["fil_shorts"]);
            Assert.Equal(2, sources["nouvelle_source"]); // clé libre : nouvelle source acceptée
            Assert.False(sources.ContainsKey("recherche"));
            // la ligne (chaîne, 06/12) du niveau 2 ; le 08/12 ne porte que vues_totales du niveau 1 (#7)
            var c = await v.ReseauComptesAnalytiqueJour.SingleAsync(x => x.Jour == new DateOnly(2026, 12, 6));
            Assert.Equal((20L, 2L, 0L), (c.Vues, c.AbonnesGagnes, c.AbonnesPerdus));
            Assert.Null(c.VuesTotales);
        }

        [Fact]
        public async Task Niveau2_IdInconnuOuSansJour_Ignore_Jamais400()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var corps = Niveau1Et2();
            var videos = corps["analytique_videos_jour"]!.AsArray();
            videos.Add(new JsonObject { ["id_externe"] = "INCONNU", ["jour"] = "2026-12-06", ["vues"] = 3 });
            videos.Add(new JsonObject { ["id_externe"] = "Y2bOTdq_5QI", ["vues"] = 3 }); // sans jour
            videos.Add(new JsonObject { ["id_externe"] = "Y2bOTdq_5QI", ["jour"] = "2026-12-05", ["vues"] = 4,
                ["sources_vues"] = new JsonObject { ["accueil"] = "pas un nombre", ["playlists"] = 1 } });
            corps["analytique_chaine_jour"]!.AsArray().Add(new JsonObject { ["vues"] = 1 }); // sans jour

            var (statut, res) = await Envoyer(nouveau, corps);
            Assert.Equal(200, statut);
            Assert.Equal(3, res!.Ignores);
            Assert.Equal(3, res.Analytiques);
            await using var v = nouveau();
            Assert.Equal(2, await v.ReseauAnalytiquesJour.CountAsync());
            var j5 = await v.ReseauAnalytiquesJour.SingleAsync(a => a.Jour == new DateOnly(2026, 12, 5));
            Assert.Equal(new Dictionary<string, long> { ["playlists"] = 1 }, ReseauxController.Sources(j5.Sources));
        }

        [Fact]
        public async Task Niveau2_TableauxAbsentsOuNull_RienTouche()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            Assert.Equal(200, (await Envoyer(nouveau, Niveau1Et2())).Statut);

            var sansN2 = Niveau1();
            sansN2.Remove("analytique_videos_jour");
            sansN2["analytique_chaine_jour"] = null;
            sansN2["niveau2"] = "erreur";
            var (statut, res) = await Envoyer(nouveau, sansN2);
            Assert.Equal(200, statut);
            Assert.Equal(0, res!.Analytiques);
            await using var v = nouveau();
            Assert.Equal(8, (await v.ReseauAnalytiquesJour.SingleAsync()).Vues);
            Assert.Equal(16, (await v.ReseauComptesAnalytiqueJour.SingleAsync(x => x.Jour == new DateOnly(2026, 12, 6))).Vues);
        }

        [Fact]
        public async Task MetaEtInstagram_SansTableauxAnalytiques_Inchanges()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var insta = JsonNode.Parse("""
                { "version": 1, "reseau": "instagram", "releve_le": "2026-12-07T08:00:00.000Z", "compte": { "id_externe": "ig1", "nom": "@mimiaoff" },
                  "elements": [ { "type": "reel", "id_externe": "M1", "publie_le": "2026-12-06T15:40:27+0000", "cumule": true } ],
                  "releves": [ { "id_externe": "M1", "jour": "2026-12-07", "vues": 10 } ], "comptes_jour": [ { "jour": "2026-12-07", "abonnes": 120 } ] }
                """)!.AsObject();
            var meta = JsonNode.Parse("""
                { "version": 1, "reseau": "meta_ads", "releve_le": "2026-12-07T09:30:00+0100", "compte": { "id_externe": "act_1", "nom": "mimia" },
                  "elements": [ { "type": "pub", "id_externe": "P1", "nom": "Pub", "statut": "ACTIVE", "cumule": false } ],
                  "releves": [ { "id_externe": "P1", "jour": "2026-12-06", "depense": 1.5, "impressions": 100 } ], "comptes_jour": [] }
                """)!.AsObject();
            foreach (var corps in new[] { insta, meta })
            {
                var (statut, res) = await Envoyer(nouveau, corps);
                Assert.Equal(200, statut);
                Assert.Equal((1, 0, 0), (res!.Releves, res.Ignores, res.Analytiques));
            }
            await using var v = nouveau();
            Assert.Equal(0, await v.ReseauAnalytiquesJour.CountAsync());
        }

        [Fact]
        public async Task GetYoutube_SansDroit_403()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var r = await Controleur(db, superAdmin: false, onglets: ["parents", "instagram"]).Youtube(default);
            Assert.Equal(403, Assert.IsAssignableFrom<ObjectResult>(r).StatusCode);
        }

        [Fact]
        public async Task GetYoutube_RendLaChaine_LesVideos_EtLeNiveau2()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            // jours recalés sur aujourd'hui : la fenêtre de 90 j de l'écran ne dépend pas de la date du test
            var paris = ReseauxController.FuseauParis();
            var auj = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, paris));
            string J(int recul) => auj.AddDays(-recul).ToString("yyyy-MM-dd");

            var premier = Niveau1Et2();
            premier["releves"]![0]!["jour"] = J(200); // très ancien : sert seulement de point de départ
            premier["comptes_jour"]![0]!["jour"] = J(200);
            premier["analytique_videos_jour"]![0]!["jour"] = J(200); // hors fenêtre : pas rendu
            premier["analytique_chaine_jour"]![0]!["jour"] = J(200);
            Assert.Equal(200, (await Envoyer(nouveau, premier)).Statut);

            foreach (var (recul, vues) in new[] { (40, 50), (3, 70), (0, 80) })
            {
                var c = Niveau1Et2();
                c["releves"]![0]!["jour"] = J(recul);
                c["releves"]![0]!["vues"] = vues;
                c["comptes_jour"]![0]!["jour"] = J(recul);
                c["comptes_jour"]![0]!["abonnes"] = 10 + recul;
                c["analytique_videos_jour"]![0]!["jour"] = J(recul + 2);
                c["analytique_chaine_jour"]![0]!["jour"] = J(recul + 2);
                Assert.Equal(200, (await Envoyer(nouveau, c)).Statut);
            }

            await using var db = nouveau();
            var r = await Controleur(db, superAdmin: false, onglets: [ReseauxController.Droit]).Youtube(default);
            var json = JsonDocument.Parse(JsonSerializer.Serialize(Assert.IsAssignableFrom<ObjectResult>(r).Value)).RootElement;
            Assert.True(json.GetProperty("niveau2").GetBoolean());
            var compte = json.GetProperty("comptes")[0];
            Assert.Equal("@mimiafr-y1w", compte.GetProperty("Nom").GetString());
            Assert.Equal(3, compte.GetProperty("jours").GetArrayLength()); // J-200 hors fenêtre
            Assert.Equal(3, compte.GetProperty("analytique").GetArrayLength()); // les lignes « vues_totales seules » n'y sont pas
            Assert.Equal(0, compte.GetProperty("jours")[0].GetProperty("vuesTotales").GetInt64());

            var video = json.GetProperty("videos")[0];
            Assert.Equal("video", video.GetProperty("Type").GetString());
            Assert.Equal(45, video.GetProperty("dureeS").GetInt32());
            Assert.Equal(80, video.GetProperty("dernier").GetProperty("Vues").GetInt64());
            Assert.Equal(70, video.GetProperty("precedent").GetProperty("Vues").GetInt64());
            // la ligne juste avant la fenêtre (J-200) est gardée comme point de départ : 1 + 3 lignes
            var jours = video.GetProperty("jours").EnumerateArray().ToList();
            Assert.Equal(4, jours.Count);
            Assert.Equal(J(200), jours[0].GetProperty("jour").GetString());
            var anal = video.GetProperty("analytique").EnumerateArray().ToList();
            Assert.Equal(3, anal.Count);
            Assert.Equal(7, anal[0].GetProperty("sources").GetProperty("fil_shorts").GetInt64());
            Assert.Equal(66.5m, anal[0].GetProperty("PourcentageMoyenVu").GetDecimal());
        }

        [Fact]
        public async Task GetYoutube_Vide_SansNiveau2()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var r = await Controleur(db).Youtube(default);
            var json = JsonDocument.Parse(JsonSerializer.Serialize(Assert.IsAssignableFrom<ObjectResult>(r).Value)).RootElement;
            Assert.False(json.GetProperty("niveau2").GetBoolean());
            Assert.Equal(0, json.GetProperty("videos").GetArrayLength());
            Assert.Equal(JsonValueKind.Null, json.GetProperty("dernierReleve").ValueKind);
        }

        /// <summary>
        /// Le corps RÉEL tel que le collecteur peut l'envoyer dans les cas limites (relu par Omar) : statut `INCONNU`
        /// (statutYt), `publie_le: null` (dateIso), `pourcentage_moyen_vu` décimal, minutes/durée null, `analytique_*` = [].
        /// </summary>
        [Fact]
        public async Task CorpsReel_CasLimitesDuCollecteur_200()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var corps = Niveau1Et2();
            corps["elements"]![0]!["statut"] = "INCONNU";
            corps["elements"]![0]!["publie_le"] = null;
            corps["analytique_videos_jour"]![0]!["pourcentage_moyen_vu"] = 66.5;
            corps["analytique_videos_jour"]![0]!["minutes_regardees"] = null;
            corps["analytique_chaine_jour"]![0]!["duree_moyenne_vue_s"] = null;
            var (statut, res) = await Envoyer(nouveau, corps);
            Assert.Equal(200, statut);
            Assert.Equal((1, 0, 2), (res!.Releves, res.Ignores, res.Analytiques));
            await using var v = nouveau();
            var el = await v.ReseauElements.SingleAsync();
            Assert.Equal("INCONNU", el.Statut);
            Assert.Null(el.PublieLe);
            var a = await v.ReseauAnalytiquesJour.SingleAsync();
            Assert.Equal(66.5m, a.PourcentageMoyenVu);
            Assert.Null(a.MinutesRegardees);
        }

        /// <summary>
        /// Contrôle Omar #7 (décision du coordinateur) : `comptes_jour[].autres.vues_totales` est STOCKÉ (colonne neuve
        /// `vues_totales` de ReseauCompteAnalytiqueJour). Il ne fait PAS passer l'écran au niveau 2, n'efface pas le niveau 2
        /// du même jour, et un `autres` absent / non numérique ne donne jamais de 400.
        /// </summary>
        [Fact]
        public async Task VuesTotales_StockeesAuNiveau1_SansToucherAuNiveau2()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var paris = ReseauxController.FuseauParis();
            var auj = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, paris)).ToString("yyyy-MM-dd");

            var n1 = Niveau1();
            n1["comptes_jour"]![0]!["jour"] = auj;
            n1["comptes_jour"]![0]!["autres"] = new JsonObject { ["vues_totales"] = 500 };
            Assert.Equal(200, (await Envoyer(nouveau, n1)).Statut);

            // niveau 1 seul → l'écran reste « sans niveau 2 », mais le total de la chaîne est rendu
            await using (var db = nouveau())
            {
                var r = await Controleur(db).Youtube(default);
                var json = JsonDocument.Parse(JsonSerializer.Serialize(Assert.IsAssignableFrom<ObjectResult>(r).Value)).RootElement;
                Assert.False(json.GetProperty("niveau2").GetBoolean());
                var compte = json.GetProperty("comptes")[0];
                Assert.Equal(0, compte.GetProperty("analytique").GetArrayLength());
                Assert.Equal(500, compte.GetProperty("jours")[0].GetProperty("vuesTotales").GetInt64());
            }

            // niveau 2 du MÊME jour, puis niveau 1 à nouveau : chacun garde ses colonnes
            var n2 = Niveau1Et2();
            n2["comptes_jour"]![0]!["jour"] = auj;
            n2["comptes_jour"]![0]!["autres"] = new JsonObject { ["vues_totales"] = 510 };
            n2["analytique_chaine_jour"]![0]!["jour"] = auj;
            Assert.Equal(200, (await Envoyer(nouveau, n2)).Statut);
            n1["comptes_jour"]![0]!["autres"] = new JsonObject { ["vues_totales"] = 520 };
            Assert.Equal(200, (await Envoyer(nouveau, n1)).Statut);
            await using (var v = nouveau())
            {
                var l = await v.ReseauComptesAnalytiqueJour.SingleAsync();
                Assert.Equal((16L, 520L), (l.Vues, l.VuesTotales));
            }

            // autres absent, texte ou négatif → rien écrit, jamais 400 ; la valeur déjà là reste
            foreach (JsonNode? autres in new JsonNode?[] { null, new JsonObject { ["vues_totales"] = "beaucoup" }, new JsonObject { ["vues_totales"] = -3 } })
            {
                n1["comptes_jour"]![0]!["autres"] = autres;
                Assert.Equal(200, (await Envoyer(nouveau, n1)).Statut);
            }
            await using (var v = nouveau())
                Assert.Equal(520L, (await v.ReseauComptesAnalytiqueJour.SingleAsync()).VuesTotales);
        }

        [Fact]
        public void Migration_CreeSeulementLesDeuxTables()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d is not null && !File.Exists(Path.Combine(d.FullName, "SchoolWebApp.Dal", "SchoolWebApp.Dal.csproj"))) d = d.Parent;
            Assert.NotNull(d);
            var source = File.ReadAllText(Path.Combine(d!.FullName, "SchoolWebApp.Dal", "Migrations", "20270106000000_YoutubeAnalytique.cs"));
            var up = source[..source.IndexOf("protected override void Down", StringComparison.Ordinal)];
            Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(up, @"CreateTable\(").Count);
            Assert.Contains("vues_totales = table.Column<long>(type: \"bigint\", nullable: true)", up); // #7 : colonne nullable de la table neuve
            foreach (var interdit in new[] { "DropTable", "DropColumn", "AlterColumn", "AddColumn", "Sql(", "RenameColumn" })
                Assert.DoesNotContain(interdit, up);
        }
    }
}
