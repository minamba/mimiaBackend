using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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
    /// L'ONGLET X (10/12/2026, Min's 6083) : relevés X envoyés par le collecteur navigateur (`x-publier.mjs stats`) puis
    /// relus par `GET admin/reseaux/x`. Base en mémoire : aucun SQL Server, aucune base touchée.
    /// </summary>
    public class ReseauxXTests
    {
        /// <summary>Corps au format du collecteur (même forme que `revues/2026-12-10-0040-onglet-x/exemple-x-minsu.json`).</summary>
        private const string CorpsX = """
        {
          "version": 1, "reseau": "x", "source": "navigateur", "releve_le": "2026-12-10T07:30:00Z",
          "compte": { "id_externe": "mimia_fr", "nom": "@mimia_fr" },
          "elements": [
            { "type": "tweet", "id_externe": "T1", "nom": "Devoirs du soir", "lien": "https://x.com/mimia_fr/status/T1", "publie_le": "2026-12-09T17:05:00+0100", "cumule": true },
            { "type": "tweet", "id_externe": "T2", "nom": "", "lien": "https://x.com/mimia_fr/status/T2", "publie_le": "2026-12-04T09:00:00Z", "cumule": true }
          ],
          "releves": [
            { "id_externe": "T1", "jour": "2026-12-09", "vues": 120, "jaime": 4, "commentaires": 1, "partages": 0, "enregistrements": 1 },
            { "id_externe": "T1", "jour": "2026-12-10", "vues": 340, "jaime": 12, "commentaires": 3, "partages": 2, "enregistrements": 4, "autres": { "citations": 1 } },
            { "id_externe": "T2", "jour": "2026-12-10", "vues": 980, "jaime": 25, "commentaires": 6, "partages": 5, "enregistrements": 9 }
          ],
          "comptes_jour": [
            { "jour": "2026-12-08", "abonnes": 118, "publications": 14 },
            { "jour": "2026-12-10", "abonnes": 125, "publications": 15 }
          ]
        }
        """;

        private static ReseauxController Controleur(SchoolWebAppDatabaseContext db, bool superAdmin = true, string[]? onglets = null)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync(onglets ?? []);
            var c = new ReseauxController(db, admin.Object, new Mock<ICurrentUserAccessor>().Object,
                new ConfigurationBuilder().Build(), NullLogger<ReseauxController>.Instance);
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid") };
            if (superAdmin) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));
            c.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } };
            return c;
        }

        private static JsonElement Json(IActionResult r) => JsonDocument.Parse(JsonSerializer.Serialize(((ObjectResult)r).Value)).RootElement;

        [Fact]
        public async Task X_ReleveDuCollecteur_ReluDepuisLaBase_DernierReleveParPost()
        {
            var corps = JsonSerializer.Deserialize<CorpsReleves>(CorpsX)!;
            Assert.Null(ReseauxReleves.Verifier(corps));
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
                await new ReseauxReleves(db).EnregistrerAsync(corps, new DateTime(2026, 12, 10, 7, 31, 0, DateTimeKind.Utc), default);

            await using var lecture = nouveau();
            var json = Json(await Controleur(lecture).X(default));

            var compte = json.GetProperty("compte");
            Assert.Equal("@mimia_fr", compte.GetProperty("nom").GetString());
            Assert.Equal(125, compte.GetProperty("abonnes").GetInt64());      // le DERNIER jour relevé
            Assert.Equal(15, compte.GetProperty("publications").GetInt32());
            Assert.Equal(2, json.GetProperty("jours").GetArrayLength());
            Assert.NotEqual(JsonValueKind.Null, json.GetProperty("dernierReleve").ValueKind);

            var posts = json.GetProperty("posts").EnumerateArray().ToList();
            Assert.Equal(2, posts.Count);
            var t1 = posts[0];                                                  // le plus récent d'abord
            Assert.Equal("T1", t1.GetProperty("id").GetString());
            Assert.Equal("2026-12-10", t1.GetProperty("jour").GetString());     // dernier relevé, pas le 1er
            Assert.Equal(340, t1.GetProperty("vues").GetInt64());
            Assert.Equal(12, t1.GetProperty("jaime").GetInt64());
            Assert.Equal(3, t1.GetProperty("reponses").GetInt64());
            Assert.Equal(2, t1.GetProperty("reposts").GetInt64());
            Assert.Equal(4, t1.GetProperty("signets").GetInt64());
            Assert.Equal(1, t1.GetProperty("citations").GetInt64());
            Assert.Equal(new DateTime(2026, 12, 9, 16, 5, 0, DateTimeKind.Utc), t1.GetProperty("publieLe").GetDateTime().ToUniversalTime());
            Assert.Equal("https://x.com/mimia_fr/status/T1", t1.GetProperty("lien").GetString());
            Assert.Equal(JsonValueKind.Null, posts[1].GetProperty("citations").ValueKind); // non fourni → null, jamais 0
        }

        [Fact]
        public async Task X_AucunReleve_CompteNull_PostsVides()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var json = Json(await Controleur(db).X(default));
            Assert.Equal(JsonValueKind.Null, json.GetProperty("compte").ValueKind);
            Assert.Equal(JsonValueKind.Null, json.GetProperty("dernierReleve").ValueKind);
            Assert.Equal(0, json.GetProperty("posts").GetArrayLength());
        }

        [Fact]
        public async Task X_SansDroit_403()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var r = await Controleur(db, superAdmin: false, onglets: ["parents"]).X(default);
            Assert.Equal(403, ((ObjectResult)r).StatusCode);
        }

        [Theory]
        [InlineData("{\"citations\":3}", 3L)]
        [InlineData("{\"citations\":\"3\"}", null)]
        [InlineData("{}", null)]
        [InlineData("pas du json", null)]
        [InlineData(null, null)]
        public void NombreAutres_Lit_SansErreur(string? autres, long? attendu) =>
            Assert.Equal(attendu, ReseauxController.NombreAutres(autres, "citations"));
    }
}
