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
            /// <summary>Attente propre à certaines URL (ex. insights lents) ; null = <see cref="Attente"/>.</summary>
            public Func<string, TimeSpan?> AttenteUrl = _ => null;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            {
                Appels.Add(r.RequestUri!.AbsoluteUri);
                Entetes.Add(string.Join(" | ", r.Headers.Select(x => $"{x.Key}: {string.Join(",", x.Value)}")));
                var attente = AttenteUrl(r.RequestUri!.ToString()) ?? Attente;
                if (attente > TimeSpan.Zero) await Task.Delay(attente, ct);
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
            // 10/12 : les insights sont demandés (ici refusés par la fausse plateforme) → les valeurs du relevé restent
            Assert.Contains(h.Appels, u => u.Contains("/M1/insights?"));
            Assert.Contains(h.Appels, u => u.Contains("/IG1/stories?"));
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
            Assert.Equal(5, h.Appels.Count);   // compte, médias, stories + insights de M1 et M2

            maintenant = Midi.AddSeconds(60);
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("instagram", live, false, CancellationToken.None));
                Assert.Equal("cache", r.GetProperty("etat").GetString());
                Assert.Equal(Midi, r.GetProperty("dernierReleve").GetDateTime().ToUniversalTime());
            }
            Assert.Equal(5, h.Appels.Count);

            await using (var db = fab()) await Controleur(db).Live("instagram", live, true, CancellationToken.None); // Actualiser à 60 s > 15 s
            Assert.Equal(10, h.Appels.Count);

            maintenant = Midi.AddSeconds(65);
            await using (var db = fab())
                Assert.Equal("cache", Json(await Controleur(db).Live("instagram", live, true, CancellationToken.None)).GetProperty("etat").GetString());
            Assert.Equal(10, h.Appels.Count);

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
            // … vers l'API seulement : jamais vers youtube.com/shorts/ (tranchage Short/vidéo, page publique)
            Assert.All(h.Entetes, e => Assert.True(e.Contains("SOCS=CAI") ^ e.Contains("X-Goog-Api-Key: cle-factice"), e));
            Assert.Equal(h.Appels.Count(u => u.Contains("youtube.com/shorts/")), h.Entetes.Count(e => e.Contains("SOCS=CAI")));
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

            Assert.Equal(9, h.Appels.Count);                                        // 5 Instagram (compte, médias, stories, 2 insights) + 2 Meta (chiffres, pubs) + 2 YouTube (aucune vidéo)
            Assert.Contains(capture.Lignes, l => l.Contains("System.Net.Http.HttpClient.reseaux-live"));   // le framework journalise bien
            foreach (var interdit in new[] { "jeton-factice", "cle-factice", "access_token=", "?key=", "&key=" })
                if (capture.Lignes.FirstOrDefault(l => l.Contains(interdit, StringComparison.OrdinalIgnoreCase)) is { } fuite)
                    Assert.Fail($"« {interdit} » trouvé dans le journal : {fuite}");
            Assert.Contains(capture.Lignes, l => l.Contains("Authorization: *"));                          // en-têtes masqués
            Assert.All(h.Appels, u => { Assert.DoesNotContain("jeton-factice", u); Assert.DoesNotContain("cle-factice", u); });
            Assert.Equal(7, h.Entetes.Count(e => e.Contains("Authorization: Bearer jeton-factice")));     // les 7 appels Graph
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
            Assert.Equal(3, h.Appels.Count);                                         // compte, médias, stories (en parallèle)
            t = Midi.AddSeconds(10);
            var r2 = await live.ActualiserAsync("instagram", Rien, true, CancellationToken.None);
            Assert.Equal("repli", r2.Etat);
            Assert.Equal(r1.Raison, r2.Raison);
            Assert.Equal(3, h.Appels.Count);                                         // pas de nouvel appel
            t = Midi.AddSeconds(16);
            await live.ActualiserAsync("instagram", Rien, true, CancellationToken.None);
            Assert.Equal(6, h.Appels.Count);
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
            // 10/12 (Omar) : J-6 → J à chaque clic, jour par jour, comme le relevé programmé (attribution 7 jours)
            Assert.Contains(Uri.EscapeDataString("{\"since\":\"2026-12-02\",\"until\":\"2026-12-08\"}"), h.Appels.Single(u => u.Contains("/insights?")));
            Assert.Contains("time_increment=1", h.Appels.Single(u => u.Contains("/insights?")));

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
        /// <summary>11/12/2026 : Meta répond 200 mais vide / sans « data » → repli avec un message clair, aucune exception, rien d'écrit.</summary>
        [Theory]
        [InlineData("")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"error\":{\"message\":\"(#2) Service temporarily unavailable\",\"code\":2}}")]
        [InlineData("<html>Bad gateway</html>")]
        public async Task Meta_reponse_vide_ou_illisible_repli_propre_sans_exception(string corps)
        {
            var fab = await MetaDuMatin();
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?") ? (HttpStatusCode.OK, corps)
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, corps)
                    : (HttpStatusCode.NotFound, "{}"),
            };
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("meta_ads", Live(h), true, CancellationToken.None));
                Assert.Equal("repli", r.GetProperty("etat").GetString());
                Assert.Equal(ReseauxLive.MetaReponseIllisible, r.GetProperty("raison").GetString());
                Assert.DoesNotContain("jeton-factice", r.GetRawText());
            }
            await using (var db = fab())
                Assert.Equal(9m, (await db.ReseauRelevesJour.SingleAsync(l => l.Jour == Jour.AddDays(-1))).Depense); // relevé intact
        }

        /// <summary>11/12/2026 : ligne de chiffres d'une forme inattendue (nombre au lieu d'un objet) → repli, jamais une erreur 500.</summary>
        [Fact]
        public async Task Meta_ligne_inattendue_repli_sans_exception()
        {
            var fab = await MetaDuMatin();
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?") ? (HttpStatusCode.OK, "{\"data\":[42]}")
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            await using var db = fab();
            var r = Json(await Controleur(db).Live("meta_ads", Live(h), true, CancellationToken.None));
            Assert.Equal("repli", r.GetProperty("etat").GetString());
            Assert.False(string.IsNullOrWhiteSpace(r.GetProperty("raison").GetString()));
        }

        /// <summary>11/12/2026 : une erreur Meta en HTTP garde son message habituel (« a refusé … (code 400) ») : comportement inchangé.</summary>
        [Fact]
        public async Task Meta_refus_http_message_inchange()
        {
            var fab = await MetaDuMatin();
            var h = new FauxHttp { Reponse = _ => (HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"Invalid OAuth access token\",\"code\":190}}") };
            await using var db = fab();
            var r = Json(await Controleur(db).Live("meta_ads", Live(h), true, CancellationToken.None));
            Assert.Equal("repli", r.GetProperty("etat").GetString());
            Assert.Equal("Meta a refusé la lecture en direct (code 400).", r.GetProperty("raison").GetString());
        }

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


        /* ------------------------------------------------------------------ 10/12/2026 : DIRECT COMPLET (Min's 6089) */

        /// <summary>Instagram : insights par média (reel, carrousel) et story en cours lus au clic, rangés en base.</summary>
        [Fact]
        public async Task Instagram_direct_lit_les_insights_et_les_stories_en_cours()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/M1/insights?")
                    ? (HttpStatusCode.OK, "{\"data\":[{\"name\":\"views\",\"values\":[{\"value\":950}]},{\"name\":\"reach\",\"values\":[{\"value\":610}]},{\"name\":\"saved\",\"values\":[{\"value\":7}]},{\"name\":\"shares\",\"values\":[{\"value\":3}]},{\"name\":\"likes\",\"values\":[{\"value\":5}]},{\"name\":\"ig_reels_avg_watch_time\",\"values\":[{\"value\":4200}]},{\"name\":\"total_interactions\",\"values\":[{\"value\":18}]}]}")
                    : u.Contains("/M2/insights?") ? (HttpStatusCode.OK, "{\"data\":[{\"name\":\"reach\",\"total_value\":{\"value\":40}}]}")
                    : u.Contains("/S1/insights?") ? (HttpStatusCode.OK, "{\"data\":[{\"name\":\"views\",\"values\":[{\"value\":33}]},{\"name\":\"replies\",\"values\":[{\"value\":1}]}]}")
                    : u.Contains("/IG1/stories?") ? (HttpStatusCode.OK, "{\"data\":[{\"id\":\"S1\",\"media_type\":\"IMAGE\",\"media_url\":\"https://exemple.invalid/s.jpg\",\"timestamp\":\"2026-12-08T08:00:00+0000\"}]}")
                    : Instagram(u),
            };
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("instagram", Live(h), false, CancellationToken.None));
                Assert.Equal("direct", r.GetProperty("etat").GetString());
                Assert.Equal(JsonValueKind.Null, r.GetProperty("raison").ValueKind);
            }
            await using (var db = fab())
            {
                var m1 = await db.ReseauRelevesJour.Include(l => l.Element).SingleAsync(l => l.Element!.IdExterne == "M1");
                Assert.Equal(950, m1.Vues);
                Assert.Equal(610, m1.Portee);
                Assert.Equal(7, m1.Enregistrements);
                Assert.Equal(3, m1.Partages);
                Assert.Equal(5, m1.Jaime);                       // l'insight « likes » prime sur like_count
                Assert.Equal(4200, m1.DureeMoyenneVueMs);
                using (var a = JsonDocument.Parse(m1.Autres!))
                {
                    Assert.Equal("ok", a.RootElement.GetProperty("insights").GetString());
                    Assert.Equal(18, a.RootElement.GetProperty("total_interactions").GetInt32());
                }
                var m2 = await db.ReseauRelevesJour.Include(l => l.Element).SingleAsync(l => l.Element!.IdExterne == "M2");
                Assert.Equal(40, m2.Portee);                     // total_value lu
                Assert.Equal(1, m2.Jaime);                       // repli like_count
                var s1 = await db.ReseauRelevesJour.Include(l => l.Element).SingleAsync(l => l.Element!.IdExterne == "S1");
                Assert.Equal("story", s1.Element!.Type);
                Assert.Equal("EN_COURS", s1.Element.Statut);
                Assert.Equal(33, s1.Vues);
                Assert.Null(s1.Jaime);                           // pas de j'aime publics sur une story
            }
            // les insights de chaque type ne demandent que leurs mesures
            Assert.Contains("ig_reels_avg_watch_time", h.Appels.Single(u => u.Contains("/M1/insights?")));
            Assert.DoesNotContain("ig_reels_avg_watch_time", h.Appels.Single(u => u.Contains("/M2/insights?")));
            Assert.Contains("replies", h.Appels.Single(u => u.Contains("/S1/insights?")));
        }

        /// <summary>Droit instagram_manage_insights absent (code 10) : « droit_manquant », dit à l'écran, chiffres publics écrits.</summary>
        [Fact]
        public async Task Instagram_droit_insights_manquant_le_dit_et_ecrit_les_chiffres_publics()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/insights?") ? (HttpStatusCode.Forbidden, "{\"error\":{\"message\":\"(#10) Application does not have permission for this action\",\"code\":10}}")
                    : u.Contains("/IG1/stories?") ? (HttpStatusCode.OK, "{\"data\":[]}") : Instagram(u),
            };
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("instagram", Live(h), false, CancellationToken.None));
                Assert.Equal("direct", r.GetProperty("etat").GetString());
                Assert.Contains("instagram_manage_insights", r.GetProperty("raison").GetString());
            }
            await using (var db = fab())
            {
                var m2 = await db.ReseauRelevesJour.Include(l => l.Element).SingleAsync(l => l.Element!.IdExterne == "M2");
                Assert.Equal(1, m2.Jaime);
                Assert.Equal("droit_manquant", ReseauxController.EtatInsights(m2.Autres));
            }
        }

        /// <summary>Mesure refusée pour un type (erreur 100 qui la cite) : relance sans elle, retenue pour les médias suivants.</summary>
        [Fact]
        public async Task Instagram_mesure_refusee_relance_sans_elle()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/M1/insights?") && u.Contains("ig_reels_video_view_total_time")
                    ? (HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"(#100) metric[8] ig_reels_video_view_total_time is not supported\",\"code\":100}}")
                    : u.Contains("/M1/insights?") ? (HttpStatusCode.OK, "{\"data\":[{\"name\":\"views\",\"values\":[{\"value\":77}]}]}")
                    : u.Contains("/IG1/stories?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : u.Contains("/M2/insights?") ? (HttpStatusCode.OK, "{\"data\":[]}") : Instagram(u),
            };
            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("instagram", Live(h), false, CancellationToken.None)).GetProperty("etat").GetString());
            await using (var db = fab())
                Assert.Equal(77, (await db.ReseauRelevesJour.Include(l => l.Element).SingleAsync(l => l.Element!.IdExterne == "M1")).Vues);
            Assert.Equal(2, h.Appels.Count(u => u.Contains("/M1/insights?")));
        }

        /// <summary>
        /// Insights trop lents : les chiffres publics partent dans le délai TOTAL (ici 2 s), l'écran dit « partiels »,
        /// les insights du relevé restent.
        /// </summary>
        [Fact]
        public async Task Instagram_insights_lents_les_chiffres_de_base_partent_quand_meme()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/insights?") ? (HttpStatusCode.OK, "{\"data\":[{\"name\":\"reach\",\"values\":[{\"value\":999}]}]}")
                    : u.Contains("/IG1/stories?") ? (HttpStatusCode.OK, "{\"data\":[]}") : Instagram(u),
                AttenteUrl = u => u.Contains("/insights?") ? TimeSpan.FromSeconds(20) : null,
            };
            var conf = new Dictionary<string, string?>
            {
                ["Reseaux:Live:Instagram:IdCompte"] = "IG1", ["Reseaux:Live:Meta:Jeton"] = "jeton-factice",
                ["Reseaux:Live:DelaiSecondes"] = "1", ["Reseaux:Live:DelaiCompletSecondes"] = "2",
            };
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("instagram", Live(h, conf: conf), false, CancellationToken.None));
                Assert.Equal("direct", r.GetProperty("etat").GetString());
                Assert.Contains("partiels", r.GetProperty("raison").GetString());
            }
            Assert.True(chrono.Elapsed < TimeSpan.FromSeconds(6), $"{chrono.Elapsed}");
            await using (var db = fab())
            {
                var m1 = await db.ReseauRelevesJour.Include(l => l.Element).SingleAsync(l => l.Element!.IdExterne == "M1");
                Assert.Equal(4, m1.Jaime);      // base écrite
                Assert.Equal(120, m1.Portee);   // insight du relevé gardé
            }
        }

        /// <summary>Meta : J-6 → J lus jour par jour (date_start) ; essais lus dans « conversions » ; mêmes champs que le collecteur.</summary>
        [Fact]
        public async Task Meta_direct_ferme_la_veille_et_lit_les_conversions()
        {
            var fab = await MetaDuMatin();
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?") ? (HttpStatusCode.OK, "{\"data\":[" +
                        "{\"ad_id\":\"P1\",\"adset_id\":\"E1\",\"date_start\":\"2026-12-07\",\"spend\":\"12.10\",\"impressions\":\"1500\",\"conversions\":[{\"action_type\":\"start_trial_total\",\"value\":\"3\"}],\"video_play_actions\":[{\"action_type\":\"video_view\",\"value\":\"400\"}],\"video_avg_time_watched_actions\":[{\"action_type\":\"video_view\",\"value\":\"2.5\"}]}," +
                        "{\"ad_id\":\"P1\",\"adset_id\":\"E1\",\"date_start\":\"2026-12-08\",\"spend\":\"4.00\",\"impressions\":\"300\",\"actions\":[{\"action_type\":\"offsite_conversion.fb_pixel_custom\",\"value\":\"5\"}]}]}")
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("meta_ads", Live(h), false, CancellationToken.None)).GetProperty("etat").GetString());
            var url = h.Appels.Single(u => u.Contains("/insights?"));
            Assert.Contains("conversions", url);
            Assert.Contains("video_thruplay_watched_actions", url);
            await using (var db = fab())
            {
                var hier = await db.ReseauRelevesJour.SingleAsync(l => l.Jour == Jour.AddDays(-1));
                Assert.Equal(12.10m, hier.Depense);              // la veille est FERMÉE par le direct (9 € du relevé de la nuit remplacés)
                Assert.Equal(3, hier.EssaisMeta);                // conversions → essais
                Assert.Equal(400, hier.Vues);
                Assert.Equal(2500, hier.DureeMoyenneVueMs);
                Assert.Equal(Midi, hier.ReleveLe);
                var auj = await db.ReseauRelevesJour.SingleAsync(l => l.Jour == Jour);
                Assert.Equal(4.00m, auj.Depense);
                Assert.Null(auj.EssaisMeta);                     // fb_pixel_custom n'est PAS un essai
            }
        }

        /// <summary>
        /// Période de l'écran avec des jours jamais fermés (aucun clic ces jours-là, plus de relevé programmé) : UNE requête
        /// depuis le 1er jour ouvert ; sinon J-6 → J seulement ; une période plus ancienne passe outre le cache.
        /// </summary>
        [Fact]
        public async Task Meta_periode_de_l_ecran_les_jours_jamais_fermes_sont_relus_en_une_requete()
        {
            var fab = await MetaDuMatin();      // seule ligne : J-1 ; J-10…J-7 jamais relus
            var h = new FauxHttp
            {
                // la ligne du 28/11 n'arrive que si la requête part du 28/11
                Reponse = u => u.Contains("/act_1/insights?") ? (HttpStatusCode.OK, Uri.UnescapeDataString(u).Contains("\"since\":\"2026-11-28\"")
                        ? "{\"data\":[{\"ad_id\":\"P1\",\"date_start\":\"2026-11-28\",\"spend\":\"1.00\",\"impressions\":\"10\"}]}" : "{\"data\":[]}")
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            var t = Midi;
            var live = Live(h, () => t);
            string Plage(string du, string au) => Uri.EscapeDataString($"{{\"since\":\"{du}\",\"until\":\"{au}\"}}");

            // période de 4 jours : entièrement dans la fenêtre J-6 → J, toujours relue
            await using (var db = fab()) await Controleur(db).Live("meta_ads", live, false, CancellationToken.None, du: Jour.AddDays(-4));
            Assert.Contains(Plage("2026-12-02", "2026-12-08"), h.Appels.Last(u => u.Contains("/insights?")));

            t = Midi.AddSeconds(20); // dans le cache de 90 s, mais période plus ancienne : relue
            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("meta_ads", live, false, CancellationToken.None, du: Jour.AddDays(-10))).GetProperty("etat").GetString());
            Assert.Contains(Plage("2026-11-28", "2026-12-08"), h.Appels.Last(u => u.Contains("/insights?")));
            Assert.Equal(2, h.Appels.Count(u => u.Contains("/insights?")));
            await using (var db = fab()) Assert.Equal(1.00m, (await db.ReseauRelevesJour.SingleAsync(l => l.Jour == Jour.AddDays(-10))).Depense);

            t = Midi.AddSeconds(40); // même période : cache
            await using (var db = fab())
                Assert.Equal("cache", Json(await Controleur(db).Live("meta_ads", live, false, CancellationToken.None, du: Jour.AddDays(-10))).GetProperty("etat").GetString());
            Assert.Equal(2, h.Appels.Count(u => u.Contains("/insights?")));
        }

        /// <summary>
        /// Omar (10/12) : un jour n'est plus « fermé » dès le lendemain. Le jour j n'est fermé que s'il a été relu à partir
        /// de j+6 (dernier passage du relevé programmé qui le couvrait, attribution des essais jusqu'à 7 jours).
        /// </summary>
        [Theory]
        [InlineData(1, "2026-11-30")]   // J-8 relu le lendemain (J-7) : PAS fermé → relu depuis J-8
        [InlineData(5, "2026-11-30")]   // relu à j+5 : pas encore fermé
        [InlineData(6, "2026-12-01")]   // relu à j+6 (minuit Paris passé) : fermé → on repart du jour suivant (J-7, sans ligne)
        public async Task Meta_un_jour_n_est_ferme_qu_apres_la_fenetre_d_attribution(int relaJoursApres, string sinceAttendu)
        {
            var fab = ContexteEnMemoire.Fabrique();
            var j = Jour.AddDays(-8);
            await using (var db = fab())
            {
                await new ReseauxReleves(db).EnregistrerAsync(new CorpsReleves
                {
                    Version = 1, Reseau = "meta_ads", Compte = new CompteEntrant { IdExterne = "act_1", Nom = "mimia" },
                    Elements = [new ElementEntrant { Type = "pub", IdExterne = "P1", Nom = "Pub 1", Statut = "ACTIVE" }],
                    Releves = [new ReleveEntrant { IdExterne = "P1", Jour = j, Depense = 3m }],
                }, ReseauxController.DebutDuJourParisUtc(j.AddDays(relaJoursApres)).AddMinutes(5), CancellationToken.None);
            }
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?") || u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, "{\"data\":[]}") : (HttpStatusCode.NotFound, "{}"),
            };
            await using (var db = fab()) await Controleur(db).Live("meta_ads", Live(h), false, CancellationToken.None, du: j);
            var url = Uri.UnescapeDataString(h.Appels.Single(u => u.Contains("/insights?")));
            Assert.Contains($"\"since\":\"{sinceAttendu}\"", url);
        }

        /// <summary>
        /// PREUVE DEMANDÉE PAR OMAR (10/12) : sans relevé programmé, UN clic J-6 → J suffit pour que l'écran Pubs Meta juge
        /// juste — `Recents` (essais Meta d'hier + aujourd'hui, jeu A/B), `Depense24h` (aujourd'hui + part d'hier à l'heure du
        /// clic) et donc la pastille d'Othman ; un essai attribué tard à J-5 est repris. Et le clic n'écrit RIEN hors des
        /// tables Réseaux (comptage de toutes les tables du modèle avant/après).
        /// </summary>
        [Fact]
        public async Task Meta_un_clic_sans_cron_pastilles_recents_depense24h_justes_et_aucune_ecriture_hors_reseaux()
        {
            var fab = await MetaDuMatin();     // P1 : J-1 = 9 € (relevé de la nuit)
            await using (var db = fab())
            {
                db.ReseauRelevesJour.Add(new SchoolWebApp.Dal.Entities.ReseauReleveJour
                {
                    ElementId = (await db.ReseauElements.SingleAsync(e => e.IdExterne == "P1")).Id, Jour = Jour.AddDays(-5), Depense = 2m, EssaisMeta = 0,
                    ReleveLe = Midi.AddDays(-5),
                });
                await db.SaveChangesAsync();
            }
            static string L(string jour, string depense, int essais) =>
                $"{{\"ad_id\":\"P1\",\"adset_id\":\"E1\",\"date_start\":\"{jour}\",\"spend\":\"{depense}\",\"impressions\":\"100\",\"conversions\":[{{\"action_type\":\"start_trial_total\",\"value\":\"{essais}\"}}]}}";
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?") ? (HttpStatusCode.OK, "{\"data\":[" + string.Join(',',
                        L("2026-12-03", "2.00", 1),    // J-5 : essai attribué tard (fenêtre 7 jours)
                        L("2026-12-06", "3.00", 5),    // J-2 : hors « Recents »
                        L("2026-12-07", "10.00", 2),   // J-1
                        L("2026-12-08", "4.00", 1)) + "]}")   // J
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };

            Dictionary<string, int> Comptes(SchoolWebAppDatabaseContext db)
            {
                var res = new Dictionary<string, int>();
                foreach (var t in db.Model.GetEntityTypes().Where(t => !t.IsOwned() && t.FindPrimaryKey() is not null && t.ClrType != typeof(Dictionary<string, object>)))
                {
                    var set = typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(t.ClrType).Invoke(db, null)!;
                    res[t.ClrType.Name] = ((IQueryable<object>)set).Count();
                }
                return res;
            }
            Dictionary<string, int> avant;
            await using (var db = fab()) avant = Comptes(db);

            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("meta_ads", Live(h), false, CancellationToken.None)).GetProperty("etat").GetString());

            await using (var db = fab())
            {
                var apres = Comptes(db);
                var changees = apres.Where(kv => avant.GetValueOrDefault(kv.Key) != kv.Value).Select(kv => kv.Key).ToList();
                Assert.All(changees, n => Assert.StartsWith("Reseau", n));   // seules des tables Réseaux bougent
                Assert.Contains("ReseauReleveJour", changees);
                Assert.True(apres.Count > 20, $"{apres.Count} tables comptées");
            }

            await using (var db = fab())
            {
                var r = Json(await Controleur(db).PubsMeta(null, null, CancellationToken.None));
                var idCampagne = (await db.ReseauElements.SingleAsync(e => e.IdExterne == "C1")).Id.ToString();
                Assert.Equal(3, r.GetProperty("suiviDetail").GetProperty(idCampagne).GetProperty("essaisMeta").GetInt32()); // Recents = J-1 (2) + J (1)
                var pub = r.GetProperty("pubs")[0];
                var j5 = pub.GetProperty("jours").EnumerateArray().Single(j => j.GetProperty("jour").GetString() == "2026-12-03");
                Assert.Equal(1, j5.GetProperty("EssaisMeta").GetInt32());   // l'essai attribué tard à J-5 est repris
                // pastille : mêmes entrées qu'avec le cron — total 19 €, 9 essais, Depense24h = 4 + 10 × (24 − 12) / 24 = 9 €
                var attendu = SeuilsOthman.Juger(new PubAJuger("ACTIVE", "Campagne", 19m, 400, 0, 9, 0, 9m), SeuilsOthman.SuiviFiable(9, 3, 0));
                Assert.Equal(9m, SeuilsOthman.Depense24h(new Dictionary<DateOnly, decimal> { [Jour] = 4m, [Jour.AddDays(-1)] = 10m }, Jour, 12));
                Assert.Equal(attendu.Code, pub.GetProperty("pastille").GetProperty("Code").GetString());
                Assert.Equal(attendu.Raison, pub.GetProperty("pastille").GetProperty("Raison").GetString());
            }
        }

        /// <summary>Correspondance avec le collecteur (Omar, 10/12) : vignette de la créa, date de création des pubs, début de campagne.</summary>
        [Fact]
        public async Task Meta_direct_vignette_et_dates_comme_le_collecteur()
        {
            var fab = await MetaDuMatin();
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/act_1/insights?") ? (HttpStatusCode.OK, "{\"data\":[]}")
                    : u.Contains("/act_1/ads?") ? (HttpStatusCode.OK, "{\"data\":[{\"id\":\"P1\",\"name\":\"Pub 1\",\"effective_status\":\"ACTIVE\",\"created_time\":\"2026-12-01T10:00:00+0100\"," +
                        "\"creative\":{\"thumbnail_url\":\"https://exemple.invalid/p1.jpg\",\"id\":\"CR1\"},\"adset\":{\"id\":\"E1\",\"name\":\"Ensemble\",\"effective_status\":\"ACTIVE\"," +
                        "\"campaign\":{\"id\":\"C1\",\"name\":\"Campagne\",\"effective_status\":\"ACTIVE\",\"start_time\":\"2026-11-30T08:00:00+0100\"}}}]}")
                    : (HttpStatusCode.NotFound, "{}"),
            };
            await using (var db = fab()) await Controleur(db).Live("meta_ads", Live(h), false, CancellationToken.None);
            Assert.Contains("created_time", h.Appels.Single(u => u.Contains("/ads?")));
            await using (var db = fab())
            {
                var p1 = await db.ReseauElements.SingleAsync(e => e.IdExterne == "P1");
                Assert.Equal("https://exemple.invalid/p1.jpg", p1.VignetteUrl);
                Assert.Equal(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), p1.PublieLe);
                Assert.Equal(new DateTime(2026, 11, 30, 7, 0, 0, DateTimeKind.Utc), (await db.ReseauElements.SingleAsync(e => e.IdExterne == "C1")).PublieLe);
            }
        }

        [Fact]
        public void Youtube_statut_et_nom_instagram_comme_le_collecteur()
        {
            JsonElement V(string status) => JsonDocument.Parse($"{{\"status\":{status}}}").RootElement;
            Assert.Equal("PROGRAMME", ReseauxLive.StatutYt(V("{\"privacyStatus\":\"private\",\"publishAt\":\"2026-12-12T17:00:00Z\"}")));
            Assert.Equal("PRIVE", ReseauxLive.StatutYt(V("{\"privacyStatus\":\"private\"}")));
            Assert.Equal("NON_REPERTORIE", ReseauxLive.StatutYt(V("{\"privacyStatus\":\"unlisted\"}")));
            Assert.Equal("PUBLIE", ReseauxLive.StatutYt(V("{\"privacyStatus\":\"public\"}")));
            Assert.Equal("reel du 2026-12-08", ReseauxLive.NomIg(null, "reel", "2026-12-08T05:00:00+0000"));
            Assert.Equal("Bonjour à tous", ReseauxLive.NomIg("Bonjour\n  à tous ", "post", null));
        }

        [Fact]
        public void DebutMeta_borne_a_90_jours()
        {
            Assert.Equal(Jour.AddDays(-6), ReseauxLive.DebutMeta(Jour, null));
            Assert.Equal(Jour.AddDays(-6), ReseauxLive.DebutMeta(Jour, Jour));
            Assert.Equal(Jour.AddDays(-6), ReseauxLive.DebutMeta(Jour, Jour.AddDays(-3)));
            Assert.Equal(Jour.AddDays(-10), ReseauxLive.DebutMeta(Jour, Jour.AddDays(-10)));
            Assert.Equal(Jour.AddDays(-ReseauxLive.JoursMetaMax), ReseauxLive.DebutMeta(Jour, Jour.AddDays(-400)));
        }

        private static readonly Dictionary<string, string?> ConfOauth = new()
        {
            ["Reseaux:Live:Youtube:ClientId"] = "client", ["Reseaux:Live:Youtube:ClientSecret"] = "secret-factice", ["Reseaux:Live:Youtube:RefreshToken"] = "refresh-factice",
            ["Reseaux:Live:Youtube:HoteJeton"] = "https://jeton.invalid/token", ["Reseaux:Live:Youtube:HoteAnalytics"] = "https://yta.invalid/v2/reports",
            ["Reseaux:Live:DelaiSecondes"] = "2",
        };

        private static (HttpStatusCode, string) YoutubeBase(string u) =>
            u.StartsWith("https://jeton.invalid") ? (HttpStatusCode.OK, "{\"access_token\":\"acces-factice\",\"expires_in\":3600}")
            : u.Contains("/channels?") ? (HttpStatusCode.OK, "{\"items\":[{\"id\":\"UC1\",\"snippet\":{\"title\":\"Mimia\"},\"statistics\":{\"subscriberCount\":\"3\",\"videoCount\":\"1\",\"viewCount\":\"130\"},\"contentDetails\":{\"relatedPlaylists\":{\"uploads\":\"UU1\"}}}]}")
            : u.Contains("/playlistItems?") ? (HttpStatusCode.OK, "{\"items\":[{\"contentDetails\":{\"videoId\":\"V1\"}}]}")
            : u.Contains("/videos?") ? (HttpStatusCode.OK, "{\"items\":[{\"id\":\"V1\",\"snippet\":{\"title\":\"Vidéo\",\"publishedAt\":\"2026-12-06T09:00:00Z\"},\"contentDetails\":{\"duration\":\"PT2M\"},\"statistics\":{\"viewCount\":\"50\"}}]}")
            : (HttpStatusCode.NotFound, "{}");

        private static async Task<Func<SchoolWebAppDatabaseContext>> YoutubeConnu()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using var db = fab();
            await new ReseauxReleves(db).EnregistrerAsync(new CorpsReleves
            {
                Version = 1, Reseau = "youtube", Compte = new CompteEntrant { IdExterne = "UC1", Nom = "Mimia" },
                Elements = [new ElementEntrant { Type = "video", IdExterne = "V1", Nom = "Vidéo", Statut = "PUBLIE", Cumule = true }],
            }, Midi.AddHours(-3), CancellationToken.None);
            return fab;
        }

        /// <summary>
        /// ROTATION (Omar, 10/12) : un média coupé par le budget de 12 s passe EN TÊTE au clic suivant (sinon un gros compte
        /// relirait toujours les mêmes premiers médias). Une lecture complète vide la liste des coupés.
        /// </summary>
        [Fact]
        public async Task Instagram_les_medias_coupes_par_le_budget_passent_en_tete_au_clic_suivant()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab()) await ReleveDuMatin(db);
            var lent = true;
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/insights?") ? (HttpStatusCode.OK, "{\"data\":[{\"name\":\"reach\",\"values\":[{\"value\":5}]}]}")
                    : u.Contains("/IG1/stories?") ? (HttpStatusCode.OK, "{\"data\":[]}") : Instagram(u),
                AttenteUrl = u => lent && u.Contains("/M1/insights?") ? TimeSpan.FromSeconds(20) : null,
            };
            var t = Midi;
            var conf = new Dictionary<string, string?>
            {
                ["Reseaux:Live:Instagram:IdCompte"] = "IG1", ["Reseaux:Live:Meta:Jeton"] = "jeton-factice",
                ["Reseaux:Live:DelaiSecondes"] = "1", ["Reseaux:Live:DelaiCompletSecondes"] = "2",
            };
            var live = Live(h, () => t, conf);
            Assert.Equal(["M2", "M1"], live.CoupesDAbord("instagram", new[] { "M2", "M1" }, x => x));

            await using (var db = fab()) await Controleur(db).Live("instagram", live, false, CancellationToken.None);
            Assert.Equal(["M1", "M2"], live.CoupesDAbord("instagram", new[] { "M2", "M1" }, x => x)); // M1 coupé → en tête

            lent = false;
            t = Midi.AddMinutes(5);
            var avant = h.Appels.Count;
            await using (var db = fab()) await Controleur(db).Live("instagram", live, false, CancellationToken.None);
            Assert.Contains("/M1/insights?", h.Appels.Skip(avant).First(u => u.Contains("/insights?")));    // relu en premier
            Assert.Equal(["M2", "M1"], live.CoupesDAbord("instagram", new[] { "M2", "M1" }, x => x)); // lecture complète : plus de coupé
        }

        /// <summary>
        /// SHORTS SANS LE JOURNAL DU VPS (Omar, 10/12) : youtube.com/shorts/ID répond 200 → Short (lien /shorts/), 303 → vidéo ;
        /// pas de réponse claire (404) → règle de repli (≤ 3 min ET « #Shorts »). Une vidéo tranchée n'est plus redemandée.
        /// </summary>
        [Fact]
        public async Task Youtube_short_tranche_par_youtube_com_shorts_sans_journal()
        {
            var fab = await YoutubeConnu();
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("/playlistItems?") ? (HttpStatusCode.OK, "{\"items\":[{\"contentDetails\":{\"videoId\":\"V1\"}},{\"contentDetails\":{\"videoId\":\"V2\"}},{\"contentDetails\":{\"videoId\":\"V3\"}}]}")
                    : u.Contains("/videos?") ? (HttpStatusCode.OK, "{\"items\":[" +
                        "{\"id\":\"V1\",\"snippet\":{\"title\":\"Vidéo\",\"publishedAt\":\"2026-12-06T09:00:00Z\"},\"contentDetails\":{\"duration\":\"PT2M\"},\"statistics\":{\"viewCount\":\"50\"}}," +
                        "{\"id\":\"V2\",\"snippet\":{\"title\":\"Astuce sans hashtag\",\"publishedAt\":\"2026-12-07T09:00:00Z\"},\"contentDetails\":{\"duration\":\"PT40S\"},\"statistics\":{\"viewCount\":\"9\"}}," +
                        "{\"id\":\"V3\",\"snippet\":{\"title\":\"Cours #shorts\",\"publishedAt\":\"2026-12-07T10:00:00Z\"},\"contentDetails\":{\"duration\":\"PT50S\"},\"statistics\":{\"viewCount\":\"7\"}}]}")
                    : u.Contains("youtube.com/shorts/V1") ? (HttpStatusCode.SeeOther, "")
                    : u.Contains("youtube.com/shorts/V2") ? (HttpStatusCode.OK, "")
                    : YoutubeBase(u),   // V3 : 404 → repli
            };
            var t = Midi;
            var live = Live(h, () => t);
            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).Live("youtube", live, false, CancellationToken.None)).GetProperty("etat").GetString());
            await using (var db = fab())
            {
                var el = await db.ReseauElements.Where(e => e.Reseau == "youtube").ToDictionaryAsync(e => e.IdExterne);
                Assert.Equal("video", el["V1"].Type);
                Assert.Equal("short", el["V2"].Type);                                  // la règle de repli aurait dit « video »
                Assert.Equal("https://www.youtube.com/shorts/V2", el["V2"].Lien);
                Assert.Equal("short", el["V3"].Type);                                  // repli : ≤ 3 min ET #shorts
            }
            Assert.Contains(h.Entetes, e => e.Contains("SOCS=CAI"));
            var heads = h.Appels.Count(u => u.Contains("youtube.com/shorts/"));
            Assert.Equal(3, heads);

            t = Midi.AddMinutes(5);
            await using (var db = fab()) await Controleur(db).Live("youtube", live, false, CancellationToken.None);
            Assert.Equal(heads + 1, h.Appels.Count(u => u.Contains("youtube.com/shorts/"))); // V1/V2 tranchées : seule V3 est redemandée
        }

        /// <summary>YouTube niveau 2 en direct : Analytics (même jeton OAuth) → tables analytiques vidéo et chaîne, sources nommées.</summary>
        [Fact]
        public async Task Youtube_direct_lit_youtube_analytics_avec_le_meme_jeton()
        {
            var fab = await YoutubeConnu();
            var h = new FauxHttp
            {
                Reponse = u => u.Contains("yta.invalid") && u.Contains("insightTrafficSourceType")
                    ? (HttpStatusCode.OK, "{\"columnHeaders\":[{\"name\":\"day\"},{\"name\":\"insightTrafficSourceType\"},{\"name\":\"views\"},{\"name\":\"estimatedMinutesWatched\"}],\"rows\":[[\"2026-12-07\",\"SHORTS\",30,5],[\"2026-12-07\",\"YT_SEARCH\",4,1]]}")
                    : u.Contains("yta.invalid") && u.Contains("filters=video")
                    ? (HttpStatusCode.OK, "{\"columnHeaders\":[{\"name\":\"day\"},{\"name\":\"views\"},{\"name\":\"estimatedMinutesWatched\"},{\"name\":\"averageViewDuration\"},{\"name\":\"averageViewPercentage\"},{\"name\":\"subscribersGained\"},{\"name\":\"subscribersLost\"},{\"name\":\"likes\"},{\"name\":\"comments\"},{\"name\":\"shares\"}],\"rows\":[[\"2026-12-07\",34,6,41,62.5,2,0,3,1,0]]}")
                    : u.Contains("yta.invalid")
                    ? (HttpStatusCode.OK, "{\"columnHeaders\":[{\"name\":\"day\"},{\"name\":\"views\"},{\"name\":\"estimatedMinutesWatched\"},{\"name\":\"averageViewDuration\"},{\"name\":\"subscribersGained\"},{\"name\":\"subscribersLost\"}],\"rows\":[[\"2026-12-06\",10,2,30,1,0],[\"2026-12-07\",40,7,40,2,1]]}")
                    : YoutubeBase(u),
            };
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("youtube", Live(h, conf: ConfOauth), false, CancellationToken.None));
                Assert.Equal("direct", r.GetProperty("etat").GetString());
                Assert.Equal(JsonValueKind.Null, r.GetProperty("raison").ValueKind);
            }
            await using (var db = fab())
            {
                var a = await db.ReseauAnalytiquesJour.SingleAsync();
                Assert.Equal(new DateOnly(2026, 12, 7), a.Jour);
                Assert.Equal(34, a.Vues);
                Assert.Equal(62.5m, a.PourcentageMoyenVu);
                Assert.Equal(2, a.AbonnesGagnes);
                using (var s = JsonDocument.Parse(a.Sources!))
                {
                    Assert.Equal(30, s.RootElement.GetProperty("fil_shorts").GetInt32());
                    Assert.Equal(4, s.RootElement.GetProperty("recherche").GetInt32());
                }
                var chaine = await db.ReseauComptesAnalytiqueJour.OrderBy(c => c.Jour).ToListAsync();
                Assert.Equal(3, chaine.Count);                          // 06/12, 07/12 (Analytics) + 08/12 (vues totales du niveau 1)
                Assert.Equal(40, chaine[1].Vues);
                Assert.Equal(1, chaine[1].AbonnesPerdus);
                Assert.Equal(130, chaine[2].VuesTotales);
            }
            var yta = h.Appels.Where(u => u.Contains("yta.invalid")).ToList();
            Assert.Equal(3, yta.Count);                                   // chaîne + 2 par vidéo
            Assert.All(yta, u => Assert.Contains("endDate=2026-12-08", u));
            Assert.Contains("startDate=2026-12-06", yta.Single(u => u.Contains("filters=video") && !u.Contains("insightTrafficSourceType"))); // depuis la publication
            Assert.All(h.Appels, u => Assert.DoesNotContain("acces-factice", u));
        }

        /// <summary>Analytics refusé (403, API non activée) : message clair, les chiffres de base sont écrits.</summary>
        [Theory]
        [InlineData("{\"error\":{\"code\":403,\"message\":\"YouTube Analytics API has not been used in project 1 before or it is disabled.\",\"errors\":[{\"reason\":\"accessNotConfigured\"}]}}", "pas encore activée")]
        [InlineData("{\"error\":{\"code\":403,\"message\":\"Forbidden\",\"errors\":[{\"reason\":\"forbidden\"}]}}", "pas encore autorisées")]
        public async Task Youtube_analytics_refuse_message_clair_et_base_ecrite(string erreur, string attendu)
        {
            var fab = await YoutubeConnu();
            var h = new FauxHttp { Reponse = u => u.Contains("yta.invalid") ? (HttpStatusCode.Forbidden, erreur) : YoutubeBase(u) };
            await using (var db = fab())
            {
                var r = Json(await Controleur(db).Live("youtube", Live(h, conf: ConfOauth), false, CancellationToken.None));
                Assert.Equal("direct", r.GetProperty("etat").GetString());
                Assert.Contains(attendu, r.GetProperty("raison").GetString());
            }
            await using (var db = fab())
            {
                Assert.Equal(50, (await db.ReseauRelevesJour.SingleAsync()).Vues);
                Assert.Empty(await db.ReseauAnalytiquesJour.ToListAsync());
            }
            Assert.Single(h.Appels, u => u.Contains("yta.invalid"));    // pas d'appel par vidéo après le refus
        }

        /// <summary>Clé d'API seule (pas d'OAuth) : aucun appel Analytics, l'écran dit pourquoi.</summary>
        [Fact]
        public async Task Youtube_cle_api_seule_pas_d_analytics_et_raison_dite()
        {
            var fab = await YoutubeConnu();
            var h = new FauxHttp { Reponse = YoutubeBase };
            await using (var db = fab())
                Assert.Contains("OAuth", Json(await Controleur(db).Live("youtube", Live(h), false, CancellationToken.None)).GetProperty("raison").GetString());
            Assert.DoesNotContain(h.Appels, u => u.Contains("youtubeanalytics"));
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
