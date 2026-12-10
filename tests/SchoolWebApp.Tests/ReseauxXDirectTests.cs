using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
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
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// X EN DIRECT AU CLIC (10/12/2026, Min's 6089/6091) : <c>POST admin/reseaux/x/live</c> avec un FAUX service x-direct
    /// (HttpMessageHandler : aucun appel réseau) et la base en mémoire. Corps = format réel du service
    /// (<c>revues/2026-12-10-0040-onglet-x/exemple-x.json</c>, identifiants remplacés).
    /// </summary>
    public class ReseauxXDirectTests
    {
        private const string CorpsReel = """
        {
         "version": 1, "reseau": "x", "source": "x-publier.mjs", "releve_le": "2026-12-10T00:40:48.875Z",
         "periode": { "depuis": "2026-12-10", "jusqua": "2026-12-10" },
         "compte": { "id_externe": "1000", "nom": "@Mimiaoff" },
         "elements": [ { "type": "tweet", "id_externe": "2000", "parent_id_externe": null, "nom": "6/20 en maths…", "statut": "PUBLIE",
           "lien": "https://x.com/Mimiaoff/status/2000", "vignette_url": null, "cumule": true, "publie_le": "2026-12-10T00:33:17.258Z" } ],
         "releves": [ { "id_externe": "2000", "jour": "2026-12-10", "depense": null, "impressions": null, "portee": null, "clics": null,
           "clics_lien": null, "vues": 12, "vues_3s": null, "jaime": 0, "commentaires": 0, "enregistrements": null, "partages": 0,
           "duree_moyenne_vue_ms": null, "taux_passage": null, "essais_meta": null, "abonnements_meta": null,
           "autres": { "citations": null, "media": "video", "epingle": false, "source": "affichage" } } ],
         "comptes_jour": [ { "jour": "2026-12-10", "abonnes": 0, "publications": 1, "portee_compte": null } ]
        }
        """;

        private const string Empreinte = "3ABF69B46FA9C0422717552CAAC301FEF2F4247C01B25B41E9F0726DED216556";

        private sealed class FauxService(HttpStatusCode code, string corps, Exception? exception = null) : HttpMessageHandler
        {
            public int Appels;
            public HttpRequestMessage? Derniere;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Appels++;
                Derniere = request;
                if (exception is not null) throw exception;
                var r = new HttpResponseMessage(code) { Content = new StringContent(corps, Encoding.UTF8, "application/json") };
                if (code == HttpStatusCode.OK) r.Headers.Add("X-Cache", "MISS");
                return Task.FromResult(r);
            }
        }

        private sealed class Fabrique(HttpMessageHandler h) : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => new(h, disposeHandler: false);
        }

        private static IConfiguration Config(bool configure = true) => new ConfigurationBuilder().AddInMemoryCollection(configure
            ? new Dictionary<string, string?>
            {
                [ReseauxXDirect.CleUrl] = "https://vps.exemple.invalid:4791/",
                [ReseauxXDirect.CleCle] = "cle-de-test",
                [ReseauxXDirect.CleEmpreinte] = Empreinte,
            }
            : new Dictionary<string, string?>()).Build();

        private static ReseauxXDirect Service(HttpMessageHandler h, bool configure = true) =>
            new(new Fabrique(h), Config(configure), NullLogger<ReseauxXDirect>.Instance);

        private static ReseauxXLiveController Controleur(SchoolWebAppDatabaseContext db, bool superAdmin = true)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync(Array.Empty<string>());
            var c = new ReseauxXLiveController(db, admin.Object, new Mock<ICurrentUserAccessor>().Object,
                new ConfigurationBuilder().Build(), NullLoggerFactory.Instance);
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid") };
            if (superAdmin) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));
            c.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } };
            return c;
        }

        private static JsonElement Json(IActionResult r) => JsonDocument.Parse(JsonSerializer.Serialize(((ObjectResult)r).Value)).RootElement;

        [Fact]
        public async Task Direct_200_RangeEnBase_EtRenvoieLEcran_AvecLaCle()
        {
            var faux = new FauxService(HttpStatusCode.OK, CorpsReel);
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var json = Json(await Controleur(db).LiveX(Service(faux), default));
                Assert.Equal("direct", json.GetProperty("etat").GetString());
                Assert.Equal(JsonValueKind.Null, json.GetProperty("raison").ValueKind);
                Assert.Equal("MISS", json.GetProperty("cache").GetString());
                Assert.Equal(new DateTime(2026, 12, 10, 0, 40, 48, 875, DateTimeKind.Utc), json.GetProperty("dernierReleve").GetDateTime().ToUniversalTime());
                var ecran = json.GetProperty("ecran");
                Assert.Equal("@Mimiaoff", ecran.GetProperty("compte").GetProperty("nom").GetString());
                var post = ecran.GetProperty("posts")[0];
                Assert.Equal(12, post.GetProperty("vues").GetInt64());
                Assert.Equal(JsonValueKind.Null, post.GetProperty("citations").ValueKind);   // null fourni → null, jamais 0
            }
            Assert.Equal(1, faux.Appels);
            Assert.Equal("https://vps.exemple.invalid:4791/x/stats", faux.Derniere!.RequestUri!.ToString());
            Assert.Equal("cle-de-test", faux.Derniere.Headers.GetValues(ReseauxXDirect.EnTeteCle).Single());
            await using var relu = nouveau();
            Assert.Equal(1, await relu.ReseauComptes.CountAsync(c => c.Reseau == "x"));   // compte créé au 1er relevé
        }

        [Fact]
        public async Task Direct_DeuxFois_Fusion_SansDoublon()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau()) await Controleur(db).LiveX(Service(new FauxService(HttpStatusCode.OK, CorpsReel)), default);
            await using (var db = nouveau()) await Controleur(db).LiveX(Service(new FauxService(HttpStatusCode.OK, CorpsReel.Replace("\"vues\": 12", "\"vues\": 30"))), default);
            await using var relu = nouveau();
            Assert.Equal(1, await relu.ReseauElements.CountAsync(e => e.Reseau == "x"));
            var r = await relu.ReseauRelevesJour.SingleAsync();
            Assert.Equal(30, r.Vues);
        }

        [Theory]
        [InlineData(HttpStatusCode.Conflict, "{\"etat\":\"occupe\"}", "occupe", "X occupé, réessaie dans 1 min")]
        [InlineData(HttpStatusCode.GatewayTimeout, "{\"etat\":\"delai_depasse\"}", "delai", "X indisponible")]
        [InlineData(HttpStatusCode.BadGateway, "{\"etat\":\"non_connecte\"}", "non_connecte", "session X déconnectée : se reconnecter à X sur le VPS")]
        [InlineData(HttpStatusCode.BadGateway, "{\"etat\":\"erreur\"}", "erreur", "X indisponible")]
        [InlineData(HttpStatusCode.Unauthorized, "{\"etat\":\"cle_invalide\"}", "cle_invalide", "X indisponible")]
        [InlineData(HttpStatusCode.OK, "pas du json", "erreur", "X indisponible")]
        [InlineData(HttpStatusCode.OK, "{\"version\":1,\"reseau\":\"tiktok\"}", "erreur", "X indisponible")]
        public async Task Echec_RienEcrit_EcranDuDernierReleveEnBase(HttpStatusCode code, string corps, string cause, string raison)
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
                await new ReseauxReleves(db).EnregistrerAsync(JsonSerializer.Deserialize<CorpsReleves>(CorpsReel)!, new DateTime(2026, 12, 9, 8, 0, 0, DateTimeKind.Utc), default);
            await using (var db = nouveau())
            {
                var json = Json(await Controleur(db).LiveX(Service(new FauxService(code, corps)), default));
                Assert.Equal("repli", json.GetProperty("etat").GetString());
                Assert.Equal(cause, json.GetProperty("cause").GetString());
                Assert.Equal(raison, json.GetProperty("raison").GetString());
                Assert.Equal(JsonValueKind.Null, json.GetProperty("dernierReleve").ValueKind);
                var ecran = json.GetProperty("ecran");
                Assert.Equal(12, ecran.GetProperty("posts")[0].GetProperty("vues").GetInt64());   // dernier relevé en base
                Assert.NotEqual(JsonValueKind.Null, ecran.GetProperty("dernierReleve").ValueKind);
            }
            await using var relu = nouveau();
            Assert.Equal(1, await relu.ReseauRelevesJour.CountAsync());
        }

        [Fact]
        public async Task Injoignable_Et_Delai100s_SontDesReplis()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var j1 = Json(await Controleur(db).LiveX(Service(new FauxService(HttpStatusCode.OK, "", new HttpRequestException("pare-feu"))), default));
            Assert.Equal("injoignable", j1.GetProperty("cause").GetString());
            Assert.Equal("X injoignable", j1.GetProperty("raison").GetString());
            var j2 = Json(await Controleur(db).LiveX(Service(new FauxService(HttpStatusCode.OK, "", new TaskCanceledException("délai"))), default));
            Assert.Equal("delai", j2.GetProperty("cause").GetString());
            Assert.Equal(JsonValueKind.Null, j2.GetProperty("ecran").GetProperty("compte").ValueKind);   // base vide : écran vide, pas d'erreur
        }

        [Fact]
        public async Task NonConfigure_AucunAppel()
        {
            var faux = new FauxService(HttpStatusCode.OK, CorpsReel);
            await using var db = ContexteEnMemoire.Fabrique()();
            var json = Json(await Controleur(db).LiveX(Service(faux, configure: false), default));
            Assert.Equal("non_configure", json.GetProperty("cause").GetString());
            Assert.Equal("lecture en direct de X non configurée sur le serveur", json.GetProperty("raison").GetString());
            Assert.Equal(0, faux.Appels);
        }

        [Fact]
        public async Task SansDroit_403_AucunAppel()
        {
            var faux = new FauxService(HttpStatusCode.OK, CorpsReel);
            await using var db = ContexteEnMemoire.Fabrique()();
            var r = await Controleur(db, superAdmin: false).LiveX(Service(faux), default);
            Assert.Equal(403, ((ObjectResult)r).StatusCode);
            Assert.Equal(0, faux.Appels);
        }

        /// <summary>
        /// Omar 10/12 : le pare-feu du VPS JETTE les paquets (aucune réponse). La connexion TCP est bornée : on obtient
        /// « injoignable » (« X injoignable ») bien avant le délai de lecture de 100 s, et pas « délai ». Adresse qui jette
        /// les paquets : 10.255.255.1 (non routée) ; borne réduite à 0,5 s pour le test (10 s en vrai).
        /// </summary>
        [Fact]
        public async Task PareFeuQuiJetteLesPaquets_Injoignable_AvantLeDelaiDeLecture()
        {
            Assert.Equal(TimeSpan.FromSeconds(10), ReseauxXDirect.DelaiConnexion);
            using var gestionnaire = ReseauxXDirect.CreerGestionnaire(Empreinte, TimeSpan.FromMilliseconds(500));
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ReseauxXDirect.CleUrl] = "https://10.255.255.1:4791",
                [ReseauxXDirect.CleCle] = "cle-de-test",
                [ReseauxXDirect.CleEmpreinte] = Empreinte,
            }).Build();
            var service = new ReseauxXDirect(new Fabrique(gestionnaire), config, NullLogger<ReseauxXDirect>.Instance);
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            var r = await service.LireAsync(default);
            chrono.Stop();
            Assert.Equal("injoignable", r.Etat);
            Assert.Equal("X injoignable", ReseauxXDirect.Message(r.Etat));
            Assert.InRange(chrono.Elapsed.TotalSeconds, 0.4, 5);   // la borne a joué (ni échec immédiat, ni 100 s)

            using var client = new HttpClient(gestionnaire, disposeHandler: false);
            var e = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://10.255.255.1:4791/x/stats"));
            Assert.Contains("connexion non établie en 0,5 s", e.ToString().Replace("0.5", "0,5"));
        }

        [Fact]
        public void Empreinte_SeulCertificatEpingle()
        {
            using var rsa = RSA.Create(2048);
            var req = new CertificateRequest("CN=x-direct-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            var vraie = cert.GetCertHashString(HashAlgorithmName.SHA256);
            Assert.True(ReseauxXDirect.EmpreinteValide(cert, vraie));
            Assert.True(ReseauxXDirect.EmpreinteValide(cert, string.Join(":", vraie.ToLowerInvariant().Chunk(2).Select(c => new string(c)))));
            Assert.False(ReseauxXDirect.EmpreinteValide(cert, Empreinte));   // un autre certificat
            Assert.False(ReseauxXDirect.EmpreinteValide(cert, ""));
            Assert.False(ReseauxXDirect.EmpreinteValide(cert, null));
            Assert.False(ReseauxXDirect.EmpreinteValide(null, vraie));
        }
    }
}
