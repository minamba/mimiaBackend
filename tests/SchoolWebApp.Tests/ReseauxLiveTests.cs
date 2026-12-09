using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
            public readonly List<string> Entetes = [];
            public Func<string, (HttpStatusCode, string)> Reponse = _ => (HttpStatusCode.NotFound, "{}");
            public TimeSpan Attente = TimeSpan.Zero;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            {
                Appels.Add(r.RequestUri!.AbsoluteUri);
                Entetes.Add(string.Join(" | ", r.Headers.Select(x => $"{x.Key}: {string.Join(",", x.Value)}")));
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
            // la clé d'API part en en-tête, jamais dans l'URL
            Assert.All(h.Appels, u => Assert.DoesNotContain("cle-factice", u));
            Assert.All(h.Entetes, e => Assert.Contains("X-Goog-Api-Key: cle-factice", e));
        }

        /// <summary>Journal qui capture TOUT (niveau Trace), comme le ferait la prod sans filtre.</summary>
        private sealed class JournalCapture : ILoggerProvider
        {
            public readonly System.Collections.Concurrent.ConcurrentQueue<string> Lignes = new();
            public ILogger CreateLogger(string categorie) => new Journal(this, categorie);
            public void Dispose() { }
            private sealed class Journal(JournalCapture p, string categorie) : ILogger
            {
                public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
                public bool IsEnabled(LogLevel niveau) => true;
                public void Log<TState>(LogLevel niveau, EventId id, TState etat, Exception? e, Func<TState, Exception?, string> f) =>
                    p.Lignes.Enqueue($"{niveau} {categorie} {f(etat, e)} {(etat is IEnumerable<KeyValuePair<string, object?>> kv ? string.Join(";", kv.Select(x => $"{x.Key}={x.Value}")) : "")}");
            }
        }

        /// <summary>
        /// 🔴 Omar (08/12) : en .NET 8, le HttpClient de la fabrique journalise l'URL complète au niveau Information. Vrai
        /// <c>AddHttpClient("reseaux-live")</c> + journal qui capture tout (Trace) : après Instagram, Meta et YouTube (clé d'API),
        /// aucune ligne ne contient le jeton, la clé, <c>access_token=</c> ni <c>?key=</c>/<c>&amp;key=</c> ; les en-têtes secrets sont masqués (« * »).
        /// </summary>
        [Fact]
        public async Task Aucun_jeton_ni_cle_dans_les_journaux_du_client_http()
        {
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/IG1") ? Instagram(u)
                    : u.Contains("/insights?") || u.Contains("/ads?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : u.Contains("/channels?") ? (HttpStatusCode.OK, "{\"items\":[{\"id\":\"UC1\",\"snippet\":{\"title\":\"Mimia\"},\"statistics\":{\"subscriberCount\":\"3\"},\"contentDetails\":{\"relatedPlaylists\":{\"uploads\":\"UU1\"}}}]}")
                    : u.Contains("/playlistItems?") ? (HttpStatusCode.OK, "{\"items\":[]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            var capture = new JournalCapture();
            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
            Microsoft.Extensions.DependencyInjection.LoggingServiceCollectionExtensions.AddLogging(services, b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
            ReseauxLive.AjouterClient(services).ConfigurePrimaryHttpMessageHandler(() => h);   // même enregistrement que Program.cs
            using var sp = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);
            var fabrique = (IHttpClientFactory)sp.GetService(typeof(IHttpClientFactory))!;
            var live = new ReseauxLive(fabrique, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Reseaux:Live:Instagram:IdCompte"] = "IG1", ["Reseaux:Live:Meta:Jeton"] = "jeton-factice",
                ["Reseaux:Live:MetaAds:IdCompte"] = "act_1",
                ["Reseaux:Live:Youtube:CleApi"] = "cle-factice", ["Reseaux:Live:Youtube:IdChaine"] = "UC1",
            }).Build(), ((ILoggerFactory)sp.GetService(typeof(ILoggerFactory))!).CreateLogger<ReseauxLive>(), () => Midi);

            foreach (var reseau in ReseauxLive.Reseaux)
                Assert.Equal("direct", (await live.ActualiserAsync(reseau, _ => Task.FromResult(1), false, CancellationToken.None)).Etat);

            Assert.Equal(6, h.Appels.Count);                                        // 2 Instagram + 2 Meta (chiffres, pubs) + 2 YouTube (aucune vidéo)
            Assert.Contains(capture.Lignes, l => l.Contains("System.Net.Http.HttpClient.reseaux-live"));   // le framework journalise bien
            foreach (var interdit in new[] { "jeton-factice", "cle-factice", "access_token=", "?key=", "&key=" })
                if (capture.Lignes.FirstOrDefault(l => l.Contains(interdit, StringComparison.OrdinalIgnoreCase)) is { } fuite)
                    Assert.Fail($"« {interdit} » trouvé dans le journal : {fuite}");
            Assert.Contains(capture.Lignes, l => l.Contains("Authorization: *"));                          // en-têtes masqués
            Assert.All(h.Appels, u => { Assert.DoesNotContain("jeton-factice", u); Assert.DoesNotContain("cle-factice", u); });
            Assert.Equal(4, h.Entetes.Count(e => e.Contains("Authorization: Bearer jeton-factice")));     // les 4 appels Graph
            Assert.Equal(2, h.Entetes.Count(e => e.Contains("X-Goog-Api-Key: cle-factice")));             // les 2 appels YouTube
        }

        /// <summary>🟡 Omar (08/12) : après un échec, « Actualiser » ne relance pas d'appel avant 15 s (quotas).</summary>
        [Fact]
        public async Task Apres_un_echec_actualiser_attend_15_s_avant_un_nouvel_appel()
        {
            var t = Midi;
            var h = new FauxHttp { Reponse = _ => (HttpStatusCode.InternalServerError, "{}") };
            var live = Live(h, () => t);
            Task<int> Rien(CorpsReleves _) => Task.FromResult(1);

            var r1 = await live.ActualiserAsync("instagram", Rien, true, CancellationToken.None);
            Assert.Equal("repli", r1.Etat);
            Assert.Single(h.Appels);
            t = Midi.AddSeconds(10);
            var r2 = await live.ActualiserAsync("instagram", Rien, true, CancellationToken.None);
            Assert.Equal("repli", r2.Etat);
            Assert.Equal(r1.Raison, r2.Raison);
            Assert.Single(h.Appels);                                                 // pas de nouvel appel
            t = Midi.AddSeconds(16);
            await live.ActualiserAsync("instagram", Rien, true, CancellationToken.None);
            Assert.Equal(2, h.Appels.Count);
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
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("meta_ads", Live(h), false, CancellationToken.None)).GetProperty("etat").GetString());
            Assert.Contains(Uri.EscapeDataString("{\"since\":\"2026-12-08\",\"until\":\"2026-12-08\"}"), h.Appels.Single(u => u.Contains("/insights?")));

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

        /// <summary>
        /// Camara (08/12) : pubs coupées et pubs importées chez Meta invisibles malgré « Actualiser ». La lecture en direct
        /// lit aussi la liste des pubs : P1 passe en pause, P2 (nouvel ensemble E2 de la campagne C1) apparaît, rattachée.
        /// </summary>
        [Fact]
        public async Task Meta_direct_statuts_et_nouvelles_pubs_sans_attendre_le_releve()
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
                    Releves = [new ReleveEntrant { IdExterne = "P1", Jour = Jour.AddDays(-1), Depense = 9m }],
                }, Midi.AddHours(-4), CancellationToken.None);

            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, "{\"data\":[" +
                        "{\"id\":\"P1\",\"name\":\"Pub 1\",\"effective_status\":\"PAUSED\",\"adset\":{\"id\":\"E1\",\"name\":\"Ensemble\",\"effective_status\":\"ACTIVE\",\"campaign\":{\"id\":\"C1\",\"name\":\"Campagne\",\"effective_status\":\"ACTIVE\"}}}," +
                        "{\"id\":\"P2\",\"name\":\"Pub neuve\",\"effective_status\":\"ACTIVE\",\"adset\":{\"id\":\"E2\",\"name\":\"Ensemble 2\",\"effective_status\":\"ACTIVE\",\"campaign\":{\"id\":\"C1\",\"name\":\"Campagne\",\"effective_status\":\"ACTIVE\"}}}]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("meta_ads", Live(h), true, CancellationToken.None)).GetProperty("etat").GetString());

            await using (var db = fab())
            {
                Assert.Equal("PAUSED", (await db.ReseauElements.SingleAsync(e => e.IdExterne == "P1")).Statut);
                var p2 = await db.ReseauElements.Include(e => e.ParentElement).ThenInclude(e => e!.ParentElement).SingleAsync(e => e.IdExterne == "P2");
                Assert.Equal("pub", p2.Type);
                Assert.Equal("ACTIVE", p2.Statut);
                Assert.Equal("E2", p2.ParentElement!.IdExterne);
                Assert.Equal("C1", p2.ParentElement.ParentElement!.IdExterne);
                Assert.Equal(9m, (await db.ReseauRelevesJour.SingleAsync()).Depense);   // l'historique d'hier intact
            }
        }

        private static async Task<Func<SchoolWebAppDatabaseContext>> MetaDuMatin()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using var db = fab();
            await new ReseauxReleves(db).EnregistrerAsync(new CorpsReleves
            {
                Version = 1, Reseau = "meta_ads", Compte = new CompteEntrant { IdExterne = "act_1", Nom = "mimia" },
                Elements =
                [
                    new ElementEntrant { Type = "campagne", IdExterne = "C1", Nom = "Campagne", Statut = "ACTIVE" },
                    new ElementEntrant { Type = "ensemble", IdExterne = "E1", ParentIdExterne = "C1", Nom = "Ensemble", Statut = "ACTIVE" },
                    new ElementEntrant { Type = "pub", IdExterne = "P1", ParentIdExterne = "E1", Nom = "Pub 1", Statut = "ACTIVE" },
                ],
                Releves = [new ReleveEntrant { IdExterne = "P1", Jour = Jour.AddDays(-1), Depense = 9m }],
            }, Midi.AddHours(-4), CancellationToken.None);
            return fab;
        }

        private const string InsightsP1 = "{\"data\":[{\"ad_id\":\"P1\",\"ad_name\":\"Pub 1\",\"adset_id\":\"E1\",\"spend\":\"5.40\",\"impressions\":\"610\"}]}";

        /// <summary>
        /// 09/12/2026 : un échec de /ads faisait tomber TOUT le live Meta (repli). Désormais les chiffres du jour passent,
        /// la structure et les statuts restent ceux du relevé, et la raison dit « liste des pubs indisponible » (même au cache).
        /// </summary>
        [Fact]
        public async Task Meta_ads_en_echec_les_chiffres_du_jour_passent_et_la_liste_des_pubs_est_dite_indisponible()
        {
            var fab = await MetaDuMatin();
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?") ? (HttpStatusCode.OK, InsightsP1)
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.InternalServerError, "{\"error\":{}}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            var live = Live(h);
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("meta_ads", live, true, CancellationToken.None));
                Assert.Equal("direct", r.GetProperty("etat").GetString());
                Assert.Equal(ReseauxLive.PubsIndisponibles + " (code 500)", r.GetProperty("raison").GetString());
                Assert.DoesNotContain("jeton", r.GetRawText());
            }
            await using (var db = fab())
            {
                Assert.Equal(5.40m, (await db.ReseauRelevesJour.SingleAsync(l => l.Jour == Jour)).Depense);
                Assert.Equal(9m, (await db.ReseauRelevesJour.SingleAsync(l => l.Jour == Jour.AddDays(-1))).Depense);
                var p1 = await db.ReseauElements.Include(e => e.ParentElement).SingleAsync(e => e.IdExterne == "P1");
                Assert.Equal("ACTIVE", p1.Statut);
                Assert.Equal("E1", p1.ParentElement!.IdExterne);
            }
            // second clic dans les 90 s : cache, et l'avertissement est redit
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("meta_ads", live, false, CancellationToken.None));
                Assert.Equal("cache", r.GetProperty("etat").GetString());
                Assert.StartsWith(ReseauxLive.PubsIndisponibles, r.GetProperty("raison").GetString());
            }
        }

        [Fact]
        public async Task Meta_ads_pagine_suit_paging_next_et_lit_toutes_les_pubs()
        {
            var fab = await MetaDuMatin();
            const string page2 = "https://graph.facebook.com/v21.0/act_1/ads?limit=500&after=CURSEUR2";
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : u.Contains("after=CURSEUR2") ? (HttpStatusCode.OK, "{\"data\":[" +
                        "{\"id\":\"P2\",\"name\":\"Pub page 2\",\"effective_status\":\"ACTIVE\",\"adset\":{\"id\":\"E1\",\"name\":\"Ensemble\",\"effective_status\":\"ACTIVE\",\"campaign\":{\"id\":\"C1\",\"name\":\"Campagne\",\"effective_status\":\"ACTIVE\"}}}]}")
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, "{\"data\":[" +
                        "{\"id\":\"P1\",\"name\":\"Pub 1\",\"effective_status\":\"PAUSED\",\"adset\":{\"id\":\"E1\",\"name\":\"Ensemble\",\"effective_status\":\"ACTIVE\",\"campaign\":{\"id\":\"C1\",\"name\":\"Campagne\",\"effective_status\":\"ACTIVE\"}}}]," +
                        "\"paging\":{\"cursors\":{\"after\":\"CURSEUR2\"},\"next\":\"" + page2 + "\"}}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("meta_ads", Live(h), true, CancellationToken.None));
                Assert.Equal("direct", r.GetProperty("etat").GetString());
                Assert.Equal(JsonValueKind.Null, r.GetProperty("raison").ValueKind);
            }
            Assert.Equal(2, h.Appels.Count(u => u.Contains("/act_1/ads?")));
            await using (var db = fab())
            {
                Assert.Equal("PAUSED", (await db.ReseauElements.SingleAsync(e => e.IdExterne == "P1")).Statut);
                Assert.Equal("ACTIVE", (await db.ReseauElements.SingleAsync(e => e.IdExterne == "P2")).Statut);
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
