using System.Net;
using System.Security.Claims;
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
    /// RÉSEAUX EN DIRECT (08/12/2026, Min's 5706) : POST /admin/reseaux/{reseau}/live avec les plateformes SIMULÉES (faux
    /// HttpMessageHandler : aucun appel réseau, aucun jeton réel) et la base en mémoire. Cache, délai/repli, fusion avec le
    /// relevé planifié, compte inconnu, droit « reseaux ».
    /// </summary>
    public class ReseauxLiveTests
    {
        private sealed class FauxHttp : HttpMessageHandler
        {
            public readonly List<string> Appels = [];
            public Func<string, (HttpStatusCode, string)> Reponse = _ => (HttpStatusCode.NotFound, "{}");
            public TimeSpan Attente = TimeSpan.Zero;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            {
                Appels.Add(r.RequestUri!.AbsoluteUri);
                if (Attente > TimeSpan.Zero) await Task.Delay(Attente, ct);
                var (code, corps) = Reponse(r.RequestUri!.ToString());
                return new HttpResponseMessage(code) { Content = new StringContent(corps, Encoding.UTF8, "application/json") };
            }
        }

        private sealed class Fabrique(FauxHttp h) : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => new(h, disposeHandler: false);
        }

        private static readonly DateTime Midi = new(2026, 12, 8, 11, 0, 0, DateTimeKind.Utc); // 12h00 à Paris
        private static readonly DateOnly Jour = new(2026, 12, 8);

        private static ReseauxLive Live(FauxHttp h, Func<DateTime>? maintenant = null, Dictionary<string, string?>? conf = null) =>
            new(new Fabrique(h), new ConfigurationBuilder().AddInMemoryCollection(conf ?? new Dictionary<string, string?>
            {
                ["Reseaux:Live:Instagram:IdCompte"] = "IG1", ["Reseaux:Live:Meta:Jeton"] = "jeton-factice",
                ["Reseaux:Live:MetaAds:IdCompte"] = "act_1",
                ["Reseaux:Live:Youtube:CleApi"] = "cle-factice", ["Reseaux:Live:Youtube:IdChaine"] = "UC1",
                ["Reseaux:Live:DelaiSecondes"] = "1",
            }).Build(), NullLogger<ReseauxLive>.Instance, maintenant ?? (() => Midi));

        private static ReseauxController Controleur(SchoolWebAppDatabaseContext db, bool superAdmin = true)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync(Array.Empty<string>());
            var c = new ReseauxController(db, admin.Object, new Mock<ICurrentUserAccessor>().Object,
                new ConfigurationBuilder().Build(), NullLogger<ReseauxController>.Instance);
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid") };
            if (superAdmin) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));
            c.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } };
            return c;
        }

        /// <summary>Le relevé planifié du matin : un post avec insights (portée 120) et 1 j'aime, compte à 5 abonnés.</summary>
        private static async Task ReleveDuMatin(SchoolWebAppDatabaseContext db)
        {
            await new ReseauxReleves(db).EnregistrerAsync(new CorpsReleves
            {
                Version = 1, Reseau = "instagram", ReleveLe = Midi.AddHours(-5),
                Compte = new CompteEntrant { IdExterne = "IG1", Nom = "@mimiaoff" },
                Elements = [new ElementEntrant { Type = "reel", IdExterne = "M1", Nom = "Reel du matin", Statut = "PUBLIE", Cumule = true, PublieLe = Midi.AddHours(-6) }],
                Releves = [new ReleveEntrant { IdExterne = "M1", Jour = Jour, Portee = 120, Vues = 300, Jaime = 1, Commentaires = 0, Autres = JsonDocument.Parse("{\"insights\":\"ok\",\"follows\":2}").RootElement }],
                ComptesJour = [new CompteJourEntrant { Jour = Jour, Abonnes = 5, Publications = 3, PorteeCompte = 40 }],
            }, Midi.AddHours(-5), CancellationToken.None);
        }

        private const string IgCompte = "{\"username\":\"mimiaoff\",\"followers_count\":7,\"media_count\":4,\"id\":\"IG1\"}";
        private const string IgMedias = "{\"data\":[" +
            "{\"id\":\"M1\",\"caption\":\"Reel du matin\",\"media_type\":\"VIDEO\",\"media_product_type\":\"REELS\",\"like_count\":4,\"comments_count\":2,\"permalink\":\"https://www.instagram.com/reel/x/\",\"thumbnail_url\":\"https://exemple.invalid/v.jpg\",\"timestamp\":\"2026-12-08T05:00:00+0000\"}," +
            "{\"id\":\"M2\",\"caption\":\"Nouveau post\",\"media_type\":\"CAROUSEL_ALBUM\",\"media_product_type\":\"FEED\",\"like_count\":1,\"comments_count\":0,\"timestamp\":\"2026-12-08T10:30:00+0000\"}," +
            "{\"id\":\"VIEUX\",\"media_type\":\"IMAGE\",\"like_count\":9,\"timestamp\":\"2026-01-01T10:00:00+0000\"}]}";

        private static (HttpStatusCode, string) Instagram(string url) =>
            url.Contains("/IG1/media") ? (HttpStatusCode.OK, IgMedias) : url.Contains("/IG1?") ? (HttpStatusCode.OK, IgCompte) : (HttpStatusCode.NotFound, "{}");

        private static JsonElement Json(IActionResult r) => JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(r).Value);

        [Fact]
        public async Task Instagram_direct_met_a_jour_jaime_et_garde_les_insights_du_releve_planifie()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var h = new FauxHttp { Reponse = Instagram };

            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("instagram", Live(h), false, CancellationToken.None));
                Assert.Equal("direct", r.GetProperty("etat").GetString());
                Assert.Equal(Midi, r.GetProperty("dernierReleve").GetDateTime().ToUniversalTime());
            }

            await using (var db = fab())
            {
                var m1 = await db.ReseauRelevesJour.Include(l => l.Element).SingleAsync(l => l.Element!.IdExterne == "M1");
                Assert.Equal(4, m1.Jaime);              // le j'aime du matin est visible tout de suite
                Assert.Equal(2, m1.Commentaires);
                Assert.Equal(120, m1.Portee);           // insights du relevé planifié GARDÉS (fusion)
                Assert.Equal(300, m1.Vues);
                Assert.Equal(Midi, m1.ReleveLe);
                Assert.Equal("reel", m1.Element!.Type);
                using var autres = JsonDocument.Parse(m1.Autres!);
                Assert.Equal("ok", autres.RootElement.GetProperty("insights").GetString());
                Assert.Equal(2, autres.RootElement.GetProperty("follows").GetInt32());
                Assert.True(autres.RootElement.GetProperty("live").GetBoolean());

                var m2 = await db.ReseauElements.SingleAsync(e => e.IdExterne == "M2");   // publication de l'après-midi : apparaît
                Assert.Equal("carrousel", m2.Type);
                Assert.False(await db.ReseauElements.AnyAsync(e => e.IdExterne == "VIEUX")); // hors 90 jours

                var compte = await db.ReseauComptesJour.SingleAsync();
                Assert.Equal(7, compte.Abonnes);
                Assert.Equal(40, compte.PorteeCompte);  // gardée
            }
            Assert.DoesNotContain(h.Appels, u => u.Contains("insights"));
        }

        [Fact]
        public async Task Cache_un_second_clic_dans_les_90_s_n_appelle_pas_la_plateforme_et_actualiser_attend_15_s()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var h = new FauxHttp { Reponse = Instagram };
            var maintenant = Midi;
            var live = Live(h, () => maintenant);

            await using (var db = fab()) await Controleur(db).Live("instagram", live, false, CancellationToken.None);
            Assert.Equal(2, h.Appels.Count);

            maintenant = Midi.AddSeconds(60);
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("instagram", live, false, CancellationToken.None));
                Assert.Equal("cache", r.GetProperty("etat").GetString());
                Assert.Equal(Midi, r.GetProperty("dernierReleve").GetDateTime().ToUniversalTime());
            }
            Assert.Equal(2, h.Appels.Count);

            await using (var db = fab()) await Controleur(db).Live("instagram", live, true, CancellationToken.None); // Actualiser à 60 s > 15 s
            Assert.Equal(4, h.Appels.Count);

            maintenant = Midi.AddSeconds(65);
            await using (var db = fab())
                Assert.Equal("cache", Json(await Controleur(db).Live("instagram", live, true, CancellationToken.None)).GetProperty("etat").GetString());
            Assert.Equal(4, h.Appels.Count);

            maintenant = Midi.AddSeconds(200);
            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("instagram", live, false, CancellationToken.None)).GetProperty("etat").GetString());
        }

        [Fact]
        public async Task Delai_depasse_repli_sur_le_dernier_releve_rien_ecrit()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var h = new FauxHttp { Reponse = Instagram, Attente = TimeSpan.FromSeconds(5) };

            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("instagram", Live(h), false, CancellationToken.None));
                Assert.Equal("repli", r.GetProperty("etat").GetString());
                Assert.Contains("1 s", r.GetProperty("raison").GetString());
                Assert.Equal(Midi.AddHours(-5), r.GetProperty("dernierReleve").GetDateTime().ToUniversalTime()); // « relevé du 08/12 07h00 »
            }
            await using (var db = fab()) Assert.Equal(1, (await db.ReseauRelevesJour.SingleAsync()).Jaime);
        }

        [Fact]
        public async Task Refus_de_la_plateforme_repli_avec_le_code_sans_jeton_dans_la_reponse()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var h = new FauxHttp { Reponse = _ => (HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"Invalid OAuth access token\"}}") };
            await using var db2 = fab();
            var r = Json(await Controleur(db2).Live("instagram", Live(h), false, CancellationToken.None));
            Assert.Equal("repli", r.GetProperty("etat").GetString());
            Assert.Contains("code 400", r.GetProperty("raison").GetString());
            Assert.DoesNotContain("jeton-factice", r.GetRawText());
        }

        [Fact]
        public async Task Non_configure_repli_qui_nomme_la_cle_manquante_sans_appel()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using var db = fab();
            var h = new FauxHttp();
            var r = Json(await Controleur(db).Live("youtube", Live(h, conf: new()), false, CancellationToken.None));
            Assert.Equal("repli", r.GetProperty("etat").GetString());
            Assert.Contains("Reseaux:Live:Youtube", r.GetProperty("raison").GetString());
            Assert.Empty(h.Appels);
        }

        [Fact]
        public async Task Compte_lu_different_de_celui_des_releves_rien_cree()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var h = new FauxHttp { Reponse = u => u.Contains("/AUTRE/media") ? (HttpStatusCode.OK, IgMedias) : (HttpStatusCode.OK, IgCompte) };
            var conf = new Dictionary<string, string?> { ["Reseaux:Live:Instagram:IdCompte"] = "AUTRE", ["Reseaux:Live:Instagram:Jeton"] = "j" };
            await using (var db = fab())
                Assert.Equal("repli", Json(await Controleur(db).Live("instagram", Live(h, conf: conf), false, CancellationToken.None)).GetProperty("etat").GetString());
            await using (var db = fab())
            {
                Assert.Equal(1, await db.ReseauComptes.CountAsync());
                Assert.Equal(1, await db.ReseauElements.CountAsync());
            }
        }

        [Fact]
        public async Task Sans_le_droit_reseaux_403_et_reseau_inconnu_400()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using var db = fab();
            var h = new FauxHttp();
            Assert.Equal(403, Assert.IsType<ObjectResult>(await Controleur(db, superAdmin: false).Live("instagram", Live(h), false, CancellationToken.None)).StatusCode);
            Assert.IsType<BadRequestObjectResult>(await Controleur(db).Live("x", Live(h), false, CancellationToken.None));
            Assert.Empty(h.Appels);
        }

        [Fact]
        public async Task Youtube_direct_vues_jaime_chaine_et_type_short_garde()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab())
                await new ReseauxReleves(db).EnregistrerAsync(new CorpsReleves
                {
                    Version = 1, Reseau = "youtube", Compte = new CompteEntrant { IdExterne = "UC1", Nom = "@mimiafr" },
                    // le collecteur a su (journal de publication) que c'est un Short, même sans « #Shorts » dans le titre
                    Elements = [new ElementEntrant { Type = "short", IdExterne = "V1", Nom = "Mon short", Statut = "PUBLIE", Cumule = true }],
                    Releves = [new ReleveEntrant { IdExterne = "V1", Jour = Jour, Vues = 8, Jaime = 1, Commentaires = 0, Autres = JsonDocument.Parse("{\"duree_s\":45,\"short\":true}").RootElement }],
                    ComptesJour = [new CompteJourEntrant { Jour = Jour, Abonnes = 0, Publications = 1 }],
                }, Midi.AddHours(-3), CancellationToken.None);

            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/channels?")
                    ? (HttpStatusCode.OK, "{\"items\":[{\"id\":\"UC1\",\"snippet\":{\"title\":\"Mimia\",\"customUrl\":\"@mimiafr\"},\"statistics\":{\"subscriberCount\":\"3\",\"videoCount\":\"2\",\"viewCount\":\"130\"},\"contentDetails\":{\"relatedPlaylists\":{\"uploads\":\"UU1\"}}}]}")
                    : u.Contains("/playlistItems?")
                    ? (HttpStatusCode.OK, "{\"items\":[{\"contentDetails\":{\"videoId\":\"V1\"}},{\"contentDetails\":{\"videoId\":\"V2\"}}]}")
                    : u.Contains("/videos?")
                    ? (HttpStatusCode.OK, "{\"items\":[" +
                        "{\"id\":\"V1\",\"snippet\":{\"title\":\"Mon short\",\"publishedAt\":\"2026-12-07T23:35:40Z\"},\"contentDetails\":{\"duration\":\"PT45S\"},\"statistics\":{\"viewCount\":\"120\",\"likeCount\":\"6\",\"commentCount\":\"1\"}}," +
                        "{\"id\":\"V2\",\"snippet\":{\"title\":\"Longue vidéo\",\"publishedAt\":\"2026-12-08T09:00:00Z\",\"thumbnails\":{\"medium\":{\"url\":\"https://i.ytimg.com/vi/V2/mqdefault.jpg\"}}},\"contentDetails\":{\"duration\":\"PT4M10S\"},\"statistics\":{\"viewCount\":\"10\",\"likeCount\":\"0\",\"commentCount\":\"0\"}}]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("youtube", Live(h), false, CancellationToken.None)).GetProperty("etat").GetString());

            await using (var db = fab())
            {
                var v1 = await db.ReseauRelevesJour.Include(l => l.Element).SingleAsync(l => l.Element!.IdExterne == "V1");
                Assert.Equal(120, v1.Vues);
                Assert.Equal(6, v1.Jaime);
                Assert.Equal("short", v1.Element!.Type);                   // type du collecteur gardé
                Assert.Equal(45, ReseauxController.DureeS(v1.Autres));
                var v2 = await db.ReseauRelevesJour.Include(l => l.Element).SingleAsync(l => l.Element!.IdExterne == "V2");
                Assert.Equal("video", v2.Element!.Type);
                Assert.Equal(250, ReseauxController.DureeS(v2.Autres));
                Assert.Equal(3, (await db.ReseauComptesJour.SingleAsync()).Abonnes);
                Assert.Equal(130, (await db.ReseauComptesAnalytiqueJour.SingleAsync()).VuesTotales);
            }
            Assert.All(h.Appels, u => Assert.Contains("key=cle-factice", u));
        }

        [Fact]
        public async Task Meta_direct_chiffres_du_jour_par_pub_parent_connu_et_jours_precedents_intacts()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab())
                await new ReseauxReleves(db).EnregistrerAsync(new CorpsReleves
                {
                    Version = 1, Reseau = "meta_ads", Compte = new CompteEntrant { IdExterne = "act_1", Nom = "mimia" },
                    Elements =
                    [
                        new ElementEntrant { Type = "campagne", IdExterne = "C1", Nom = "Campagne", Statut = "ACTIVE" },
                        new ElementEntrant { Type = "ensemble", IdExterne = "E1", ParentIdExterne = "C1", Nom = "Ensemble", Statut = "ACTIVE" },
                        new ElementEntrant { Type = "pub", IdExterne = "P1", ParentIdExterne = "E1", Nom = "Pub 1", Statut = "ACTIVE" },
                    ],
                    Releves =
                    [
                        new ReleveEntrant { IdExterne = "P1", Jour = Jour.AddDays(-1), Depense = 9m, Impressions = 900, EssaisMeta = 1 },
                        new ReleveEntrant { IdExterne = "P1", Jour = Jour, Depense = 2m, Impressions = 200, EssaisMeta = 0, AbonnementsMeta = 0 },
                    ],
                }, Midi.AddHours(-4), CancellationToken.None);

            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?")
                    ? (HttpStatusCode.OK, "{\"data\":[{\"ad_id\":\"P1\",\"ad_name\":\"Pub 1\",\"adset_id\":\"E1\",\"spend\":\"5.40\",\"impressions\":\"610\",\"reach\":\"500\",\"clicks\":\"20\",\"inline_link_clicks\":\"9\"," +
                        "\"actions\":[{\"action_type\":\"video_view\",\"value\":\"140\"},{\"action_type\":\"start_trial_website\",\"value\":\"2\"}]}]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("meta_ads", Live(h), false, CancellationToken.None)).GetProperty("etat").GetString());
            Assert.Contains(Uri.EscapeDataString("{\"since\":\"2026-12-08\",\"until\":\"2026-12-08\"}"), h.Appels.Single());

            await using (var db = fab())
            {
                var lignes = await db.ReseauRelevesJour.OrderBy(l => l.Jour).ToListAsync();
                Assert.Equal(9m, lignes[0].Depense);           // hier : intact
                Assert.Equal(5.40m, lignes[1].Depense);        // aujourd'hui : en direct
                Assert.Equal(140, lignes[1].Vues3s);
                Assert.Equal(2, lignes[1].EssaisMeta);
                Assert.Equal(0, lignes[1].AbonnementsMeta);    // absent de Meta → gardé
                var p1 = await db.ReseauElements.Include(e => e.ParentElement).SingleAsync(e => e.IdExterne == "P1");
                Assert.Equal("E1", p1.ParentElement!.IdExterne);
                Assert.Equal("ACTIVE", p1.Statut);             // statut gardé (insights ne le donne pas)
            }
        }

        [Theory]
        [InlineData("PT45S", 45)]
        [InlineData("PT4M10S", 250)]
        [InlineData("P0D", 0)]
        [InlineData("n'importe quoi", null)]
        public void DureeIso_lit_la_duree_youtube(string iso, int? attendu) => Assert.Equal(attendu, ReseauxLive.DureeIso(iso));

        [Fact]
        public void EtatInsights_lit_autres()
        {
            Assert.Equal("droit_manquant", ReseauxController.EtatInsights("{\"insights\":\"droit_manquant\"}"));
            Assert.Null(ReseauxController.EtatInsights("{\"live\":true}"));
            Assert.Null(ReseauxController.EtatInsights("pas du json"));
        }
    }
}
