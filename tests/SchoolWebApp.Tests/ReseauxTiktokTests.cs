using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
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
    /// TIKTOK EN DIRECT (09/12/2026, Min's 5943-5954) : TikTok SIMULÉ (faux HttpMessageHandler, aucun appel réel, aucun
    /// vrai jeton), base en mémoire, jeton chiffré dans un dossier temporaire. Échange du code, rotation du jeton,
    /// invalid_grant → reconnecter, sans clé, délai → repli, sommes de période, state refusé.
    /// </summary>
    public class ReseauxTiktokTests : IDisposable
    {
        private sealed class FauxHttp : HttpMessageHandler
        {
            public readonly List<(string Url, string Corps, string Auth)> Appels = [];
            public Func<string, string, (HttpStatusCode, string)> Reponse = (_, _) => (HttpStatusCode.NotFound, "{}");
            public TimeSpan Attente = TimeSpan.Zero;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            {
                var corps = r.Content is null ? "" : await r.Content.ReadAsStringAsync(ct);
                Appels.Add((r.RequestUri!.AbsoluteUri, corps, r.Headers.Authorization?.ToString() ?? ""));
                if (Attente > TimeSpan.Zero) await Task.Delay(Attente, ct);
                var (code, rep) = Reponse(r.RequestUri!.AbsoluteUri, corps);
                return new HttpResponseMessage(code) { Content = new StringContent(rep, Encoding.UTF8, "application/json") };
            }
        }

        private sealed class Fabrique(FauxHttp h) : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => new(h, disposeHandler: false);
        }

        private static readonly DateTime Midi = new(2026, 12, 9, 11, 0, 0, DateTimeKind.Utc); // 12h00 à Paris
        private readonly string _dossier = Path.Combine(Path.GetTempPath(), $"minsu-tiktok-{Guid.NewGuid():N}");
        private readonly IDataProtectionProvider _dp = new EphemeralDataProtectionProvider();
        private string Fichier => Path.Combine(_dossier, "reseaux", "tiktok-jeton.json");

        public void Dispose()
        {
            if (Directory.Exists(_dossier)) Directory.Delete(_dossier, true);
        }

        private JetonsTiktok Jetons() => new(_dp, Fichier);

        private ReseauxTiktok Service(FauxHttp h, Func<DateTime>? maintenant = null, bool cles = true, string? creerCompte = null) =>
            new(new Fabrique(h), new ConfigurationBuilder().AddInMemoryCollection(cles
                ? new Dictionary<string, string?>
                {
                    ["Reseaux:Live:Tiktok:ClientKey"] = "cle-factice", ["Reseaux:Live:Tiktok:ClientSecret"] = "secret-factice",
                    ["Reseaux:Live:DelaiSecondes"] = "1", ["Reseaux:Live:Tiktok:CreerCompte"] = creerCompte,
                }
                : new Dictionary<string, string?>()).Build(), NullLogger<ReseauxTiktok>.Instance, Jetons(), maintenant ?? (() => Midi));

        private static string ReponseJeton(string acces, string refresh, int expire = 7200) =>
            $"{{\"access_token\":\"{acces}\",\"expires_in\":{expire},\"open_id\":\"OPEN1\",\"refresh_token\":\"{refresh}\",\"refresh_expires_in\":15552000,\"scope\":\"user.info.basic,user.info.stats,video.list\",\"token_type\":\"Bearer\"}}";

        private const string Info = "{\"data\":{\"user\":{\"open_id\":\"OPEN1\",\"display_name\":\"mimia\",\"avatar_url\":\"https://exemple.invalid/a.jpg\",\"follower_count\":1200,\"following_count\":3,\"likes_count\":9000,\"video_count\":3}},\"error\":{\"code\":\"ok\",\"message\":\"\"}}";

        private static long Unix(DateTime d) => new DateTimeOffset(d).ToUnixTimeSeconds();

        /// <summary>Deux vidéos dans les 7 derniers jours, une vieille de 40 jours (hors période).</summary>
        private static readonly string Liste = "{\"data\":{\"videos\":["
            + $"{{\"id\":\"V1\",\"create_time\":{Unix(Midi.AddDays(-1))},\"title\":\"Révisions\",\"duration\":30,\"share_url\":\"https://www.tiktok.com/@mimia/video/V1\",\"cover_image_url\":\"https://exemple.invalid/1.jpg\",\"view_count\":1000,\"like_count\":80,\"comment_count\":10,\"share_count\":10}},"
            + $"{{\"id\":\"V2\",\"create_time\":{Unix(Midi.AddDays(-3))},\"title\":\"\",\"video_description\":\"Maths en 30 s\",\"duration\":28,\"view_count\":500,\"like_count\":30,\"comment_count\":5,\"share_count\":5}},"
            + $"{{\"id\":\"V3\",\"create_time\":{Unix(Midi.AddDays(-40))},\"title\":\"Vieille\",\"view_count\":9000,\"like_count\":900,\"comment_count\":90,\"share_count\":90}}"
            + "],\"cursor\":1700000000000,\"has_more\":false},\"error\":{\"code\":\"ok\",\"message\":\"\"}}";

        private static (HttpStatusCode, string) TiktokOk(string url, string corps) =>
            url.Contains("/v2/user/info/") ? (HttpStatusCode.OK, Info)
            : url.Contains("/v2/video/list/") ? (HttpStatusCode.OK, Liste)
            : (HttpStatusCode.NotFound, "{}");

        private static ReseauxController Controleur(SchoolWebAppDatabaseContext db)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync(Array.Empty<string>());
            var c = new ReseauxController(db, admin.Object, new Mock<ICurrentUserAccessor>().Object,
                new ConfigurationBuilder().Build(), NullLogger<ReseauxController>.Instance);
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid"), new(ClaimTypes.Role, "SuperAdmin") };
            c.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } };
            return c;
        }

        private static JsonElement Json(IActionResult r) => JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(r).Value);

        private void JetonValide(DateTime expire, string acces = "acces-1", string refresh = "refresh-1") =>
            Jetons().Ecrire(new JetonTiktok(acces, expire, refresh, Midi.AddDays(100), "OPEN1"));

        [Fact]
        public async Task Echange_du_code_enregistre_le_jeton_chiffre()
        {
            var h = new FauxHttp { Reponse = (url, _) => url.Contains("/v2/oauth/token/") ? (HttpStatusCode.OK, ReponseJeton("acces-A", "refresh-A")) : (HttpStatusCode.NotFound, "{}") };
            var s = Service(h);
            var url = s.UrlAutorisation()!;
            Assert.StartsWith("https://www.tiktok.com/v2/auth/authorize/?client_key=cle-factice", url);
            Assert.Contains("scope=user.info.basic%2Cuser.info.stats%2Cvideo.list", url);
            Assert.Contains("redirect_uri=https%3A%2F%2Fmimia.fr%2Fadmin%2Freseaux%2Ftiktok-retour", url);
            var state = url[(url.IndexOf("state=", StringComparison.Ordinal) + 6)..];

            Assert.True(s.ConsommerState(state));
            await s.ConnecterAsync("CODE1", CancellationToken.None);

            var (_, corps, _) = Assert.Single(h.Appels);
            Assert.Contains("grant_type=authorization_code", corps);
            Assert.Contains("code=CODE1", corps);
            Assert.Contains("redirect_uri=https%3A%2F%2Fmimia.fr%2Fadmin%2Freseaux%2Ftiktok-retour", corps);
            var surDisque = File.ReadAllText(Fichier);
            Assert.DoesNotContain("acces-A", surDisque);     // chiffré
            Assert.DoesNotContain("refresh-A", surDisque);
            var j = Jetons().Lire()!;
            Assert.Equal("acces-A", j.AccessToken);
            Assert.Equal("refresh-A", j.RefreshToken);
            Assert.Equal(Midi.AddHours(2), j.ExpireLe);
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(Fichier)!, "*.tmp")); // fichier temporaire renommé
        }

        [Fact]
        public async Task State_invalide_ou_deja_servi_ou_expire_est_refuse()
        {
            var maintenant = Midi;
            var s = Service(new FauxHttp(), () => maintenant);
            Assert.False(s.ConsommerState("faux"));
            Assert.False(s.ConsommerState(null));
            var url = s.UrlAutorisation()!;
            var state = url[(url.IndexOf("state=", StringComparison.Ordinal) + 6)..];
            Assert.True(s.ConsommerState(state));
            Assert.False(s.ConsommerState(state));            // une seule fois

            url = s.UrlAutorisation()!;
            state = url[(url.IndexOf("state=", StringComparison.Ordinal) + 6)..];
            maintenant = Midi.AddMinutes(11);
            Assert.False(s.ConsommerState(state));            // plus de 10 min

            // par la route : 400, aucun appel à TikTok
            var h = new FauxHttp();
            await using var db = ContexteEnMemoire.Fabrique()();
            var r = await Controleur(db).ConnexionTiktok(new ReseauxController.EntreeConnexionTiktok("CODE", "faux"), Service(h), CancellationToken.None);
            Assert.IsType<BadRequestObjectResult>(r);
            Assert.Empty(h.Appels);
        }

        [Fact]
        public async Task Rafraichissement_fait_tourner_le_jeton_et_enregistre_le_nouveau()
        {
            JetonValide(Midi.AddMinutes(3)); // moins de 5 min restantes
            var h = new FauxHttp
            {
                Reponse = (url, corps) => url.Contains("/v2/oauth/token/") ? (HttpStatusCode.OK, ReponseJeton("acces-2", "refresh-2")) : TiktokOk(url, corps),
            };
            var r = await Service(h).ActualiserAsync(null, false, _ => Task.FromResult(0), CancellationToken.None);

            Assert.Equal("direct", r.Etat);
            var jeton = h.Appels.Single(a => a.Url.Contains("/oauth/token/"));
            Assert.Contains("grant_type=refresh_token", jeton.Corps);
            Assert.Contains("refresh_token=refresh-1", jeton.Corps);
            Assert.All(h.Appels.Where(a => a.Url.Contains("/v2/user/") || a.Url.Contains("/v2/video/")), a => Assert.Equal("Bearer acces-2", a.Auth));
            var j = Jetons().Lire()!;
            Assert.Equal("refresh-2", j.RefreshToken);         // le NOUVEAU jeton de rafraîchissement est gardé
            Assert.Equal("acces-2", j.AccessToken);
        }

        [Fact]
        public async Task Jeton_encore_valide_aucun_rafraichissement()
        {
            JetonValide(Midi.AddHours(1));
            var h = new FauxHttp { Reponse = TiktokOk };
            await Service(h).ActualiserAsync(null, false, _ => Task.FromResult(0), CancellationToken.None);
            Assert.DoesNotContain(h.Appels, a => a.Url.Contains("/oauth/token/"));
        }

        [Fact]
        public async Task Invalid_grant_mene_a_reconnecter()
        {
            JetonValide(Midi.AddMinutes(1));
            var h = new FauxHttp
            {
                Reponse = (url, corps) => url.Contains("/v2/oauth/token/")
                    ? (HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\",\"error_description\":\"Refresh token is invalid or expired.\"}")
                    : TiktokOk(url, corps),
            };
            var r = await Service(h).ActualiserAsync(null, false, _ => Task.FromResult(0), CancellationToken.None);
            Assert.Equal("a_reconnecter", r.Etat);
            Assert.DoesNotContain(h.Appels, a => a.Url.Contains("/v2/user/"));
        }

        [Fact]
        public async Task Sans_jeton_a_reconnecter_et_sans_cle_non_configure()
        {
            var h = new FauxHttp { Reponse = TiktokOk };
            var r = await Service(h).ActualiserAsync(null, false, _ => Task.FromResult(0), CancellationToken.None);
            Assert.Equal("a_reconnecter", r.Etat);
            Assert.Equal("TikTok n’est pas encore connecté.", r.Raison);

            var sans = Service(h, cles: false);
            var r2 = await sans.ActualiserAsync(null, false, _ => Task.FromResult(0), CancellationToken.None);
            Assert.Equal("non_configure", r2.Etat);
            Assert.Null(sans.UrlAutorisation());
            Assert.Empty(h.Appels);                            // aucun appel sans clé ni jeton

            // par la route : 200 « non_configure », rien ne plante
            await using var db = ContexteEnMemoire.Fabrique()();
            var json = Json(await Controleur(db).LiveTiktok(sans, false, null, null, CancellationToken.None));
            Assert.Equal("non_configure", json.GetProperty("etat").GetString());
            Assert.Equal(JsonValueKind.Null, json.GetProperty("compte").ValueKind);
        }

        [Fact]
        public async Task Delai_depasse_mene_au_repli_sur_les_valeurs_en_base()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab())
                await new ReseauxReleves(db).EnregistrerAsync(ReseauxTiktok.Corps(
                    new CompteTiktok("OPEN1", "mimia", null, 1100, 3, 8000, 2),
                    [new VideoTiktok("V1", "Révisions", Midi.AddDays(-1), 30, null, null, 900, 70, 9, 8)], Midi.AddHours(-3)),
                    Midi.AddHours(-3), CancellationToken.None);

            JetonValide(Midi.AddHours(1));
            var h = new FauxHttp { Reponse = TiktokOk, Attente = TimeSpan.FromSeconds(5) }; // délai configuré : 1 s
            await using (var db = fab())
            {
                var json = Json(await Controleur(db).LiveTiktok(Service(h), false, null, null, CancellationToken.None));
                Assert.Equal("repli", json.GetProperty("etat").GetString());
                Assert.Equal("base", json.GetProperty("source").GetString());
                Assert.Contains("n’a pas répondu", json.GetProperty("raison").GetString());
                Assert.Equal(1100, json.GetProperty("compte").GetProperty("Abonnes").GetInt64());
                Assert.Equal(900, json.GetProperty("videos")[0].GetProperty("Vues").GetInt64());
            }
        }

        [Fact]
        public async Task Sommes_de_la_periode_deux_videos_dedans_une_dehors()
        {
            JetonValide(Midi.AddHours(1));
            var h = new FauxHttp { Reponse = TiktokOk };
            var fab = ContexteEnMemoire.Fabrique();
            await using var db = fab();
            var du = new DateOnly(2026, 12, 3);
            var au = new DateOnly(2026, 12, 9);
            var json = Json(await Controleur(db).LiveTiktok(Service(h), false, du, au, CancellationToken.None));

            Assert.Equal("direct", json.GetProperty("etat").GetString());
            var p = json.GetProperty("periode");
            Assert.Equal(2, p.GetProperty("NbVideos").GetInt32());
            Assert.Equal(1500, p.GetProperty("Vues").GetInt64());
            Assert.Equal(110, p.GetProperty("Jaime").GetInt64());
            Assert.Equal(15, p.GetProperty("Commentaires").GetInt64());
            Assert.Equal(15, p.GetProperty("Partages").GetInt64());
            Assert.Equal(0.0933m, p.GetProperty("Engagement").GetDecimal()); // (110 + 15 + 15) / 1500
            var c = json.GetProperty("compte");
            Assert.Equal(1200, c.GetProperty("Abonnes").GetInt64());
            Assert.Equal(9000, c.GetProperty("JaimeTotal").GetInt64());
            var videos = json.GetProperty("videos").EnumerateArray().ToList();
            Assert.Equal(3, videos.Count);
            Assert.Equal("Maths en 30 s", videos[1].GetProperty("Titre").GetString()); // titre vide → description
            Assert.False(videos[2].GetProperty("dansPeriode").GetBoolean());
            Assert.Equal(0.1m, videos[0].GetProperty("engagement").GetDecimal());

            // la lecture s'arrête au début de la période : V3 est plus vieille → une seule page lue
            Assert.Single(h.Appels, a => a.Url.Contains("/v2/video/list/"));
            // pas de ligne de compte « tiktok » en base : rien d'écrit (pas de compte créé par un clic)
            Assert.False(await db.ReseauComptes.AnyAsync());
        }

        [Fact]
        public async Task Compte_existant_le_releve_est_range_en_base_et_le_cache_evite_un_second_appel()
        {
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab())
            {
                db.ReseauComptes.Add(new ReseauCompte { Reseau = "tiktok", IdExterne = "OPEN1", Nom = "mimia", Actif = true, CreeLe = Midi.AddDays(-1) });
                await db.SaveChangesAsync();
            }
            JetonValide(Midi.AddHours(1));
            var h = new FauxHttp { Reponse = TiktokOk };
            var s = Service(h);
            await using (var db = fab()) Json(await Controleur(db).LiveTiktok(s, false, null, null, CancellationToken.None));
            await using (var db = fab())
            {
                var json = Json(await Controleur(db).LiveTiktok(s, false, null, null, CancellationToken.None));
                Assert.Equal("cache", json.GetProperty("etat").GetString());
                Assert.Equal(3, await db.ReseauRelevesJour.CountAsync());
                var jour = await db.ReseauComptesJour.SingleAsync();
                Assert.Equal(1200, jour.Abonnes);
                Assert.Equal(3, jour.Publications);
                var v1 = await db.ReseauRelevesJour.Include(r => r.Element).SingleAsync(r => r.Element!.IdExterne == "V1");
                Assert.Equal(10, v1.Partages);
                Assert.Equal("video", v1.Element!.Type);
            }
            Assert.Single(h.Appels, a => a.Url.Contains("/v2/user/info/")); // 2e clic = cache
        }

        [Fact]
        public async Task Courbe_des_abonnes_historique_studio_puis_releve_du_clic_jours_dans_l_ordre()
        {
            // 09/12 (Min's 5979) : l'historique TikTok Studio arrive par le collecteur (comptes_jour seuls), le clic
            // ajoute le jour courant ; `jours` les rend tous, dans l'ordre, sans les jours sans abonnés.
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab())
            {
                var studio = new CorpsReleves
                {
                    Version = 1, Reseau = "tiktok", Source = "studio", Compte = new CompteEntrant { IdExterne = "OPEN1" },
                    ComptesJour =
                    [
                        new CompteJourEntrant { Jour = new DateOnly(2026, 12, 7), Abonnes = 6 },
                        new CompteJourEntrant { Jour = new DateOnly(2026, 11, 30), Abonnes = 0 },
                        new CompteJourEntrant { Jour = new DateOnly(2026, 12, 3), Abonnes = 2 },
                        new CompteJourEntrant { Jour = new DateOnly(2026, 12, 4), Abonnes = null, Publications = 1 },
                    ],
                };
                Assert.Null(ReseauxReleves.Verifier(studio));
                await new ReseauxReleves(db).EnregistrerAsync(studio, Midi.AddHours(-2), CancellationToken.None);
            }
            JetonValide(Midi.AddHours(1));
            await using (var db = fab())
            {
                var json = Json(await Controleur(db).LiveTiktok(Service(new FauxHttp { Reponse = TiktokOk }), false, null, null, CancellationToken.None));
                var jours = json.GetProperty("jours").EnumerateArray()
                    .Select(j => $"{j.GetProperty("jour").GetString()}={j.GetProperty("abonnes").GetInt64()}").ToList();
                Assert.Equal(["2026-11-30=0", "2026-12-03=2", "2026-12-07=6", "2026-12-09=1200"], jours);
            }
        }

        [Fact]
        public async Task Periode_plus_large_dans_les_15_s_relit_tout_de_suite_et_les_sommes_sont_justes()
        {
            // retour Omar 09/12 : 30 jours lus à l'ouverture, puis « Depuis le lancement » 5 s plus tard
            JetonValide(Midi.AddHours(1));
            var maintenant = Midi;
            var h = new FauxHttp { Reponse = TiktokOk };
            var s = Service(h, () => maintenant);
            var fab = ContexteEnMemoire.Fabrique();
            await using (var db = fab())
            {
                var j30 = Json(await Controleur(db).LiveTiktok(s, false, new DateOnly(2026, 11, 10), null, CancellationToken.None));
                Assert.Equal(2, j30.GetProperty("periode").GetProperty("NbVideos").GetInt32());
            }
            maintenant = Midi.AddSeconds(5);
            await using (var db = fab())
            {
                var tout = Json(await Controleur(db).LiveTiktok(s, false, null, null, CancellationToken.None));
                Assert.Equal("direct", tout.GetProperty("etat").GetString()); // pas le cache tronqué
                Assert.True(tout.GetProperty("complet").GetBoolean());          // pas de faux « lecture limitée »
                var p = tout.GetProperty("periode");
                Assert.Equal(3, p.GetProperty("NbVideos").GetInt32());
                Assert.Equal(10500, p.GetProperty("Vues").GetInt64());
                Assert.Equal(1010, p.GetProperty("Jaime").GetInt64());
            }
            Assert.Equal(2, h.Appels.Count(a => a.Url.Contains("/v2/video/list/"))); // 2e lecture faite tout de suite

            // même période relue dans les 15 s : cache (la garde reste pour les relectures d'une même période)
            maintenant = Midi.AddSeconds(8);
            var r = await s.ActualiserAsync(null, true, _ => Task.FromResult(0), CancellationToken.None);
            Assert.Equal("cache", r.Etat);
            Assert.Equal(2, h.Appels.Count(a => a.Url.Contains("/v2/video/list/")));
        }

        [Fact]
        public async Task Ecriture_du_jeton_refusee_apres_rotation_pas_de_500_jeton_garde_en_memoire()
        {
            JetonValide(Midi.AddMinutes(3)); // rafraîchissement au 1er clic
            var maintenant = Midi;
            var h = new FauxHttp
            {
                Reponse = (url, corps) => url.Contains("/v2/oauth/token/") ? (HttpStatusCode.OK, ReponseJeton("acces-2", "refresh-2")) : TiktokOk(url, corps),
            };
            var s = Service(h, () => maintenant);
            var dossier = Path.GetDirectoryName(Fichier)!;
            // disque qui refuse l'écriture : fichier verrouillé (Windows) ou dossier en lecture seule (Linux)
            FileStream? verrou = null;
            if (OperatingSystem.IsWindows()) verrou = new FileStream(Fichier, FileMode.Open, FileAccess.Read, FileShare.Read);
            else File.SetUnixFileMode(dossier, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            try
            {
                var r = await s.ActualiserAsync(null, false, _ => Task.FromResult(0), CancellationToken.None);
                Assert.Equal("direct", r.Etat);                    // pas d'exception, pas de 500
                Assert.Contains("non enregistré", r.Raison);

                // 2e lecture (« Actualiser », 20 s plus tard) : le jeton NEUF gardé en mémoire sert, aucun nouveau rafraîchissement
                maintenant = Midi.AddSeconds(20);
                var r2 = await s.ActualiserAsync(null, true, _ => Task.FromResult(0), CancellationToken.None);
                Assert.Equal("direct", r2.Etat);
                Assert.Single(h.Appels, a => a.Url.Contains("/oauth/token/"));
                Assert.Equal("Bearer acces-2", h.Appels.Last().Auth);
            }
            finally
            {
                verrou?.Dispose();
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(dossier, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        /// <summary>
        /// CreerCompte (oui de Min's 5977, réserve d'Omar) : true → le 1er clic crée UNE ligne « tiktok » avec l'open_id
        /// renvoyé par TikTok (user/info, pas celui du jeton) et range les relevés ; un 2e clic qui relit vraiment TikTok
        /// (cache dépassé) n'en crée pas d'autre. false (ou absent) → aucune ligne, aucun relevé, l'écran s'affiche quand même.
        /// </summary>
        [Theory]
        [InlineData("true", true)]
        [InlineData("TRUE", true)]
        [InlineData("false", false)]
        [InlineData(null, false)]
        public async Task CreerCompte_premier_clic_cree_une_seule_ligne_tiktok_avec_l_open_id_de_tiktok(string? creer, bool cree)
        {
            var fab = ContexteEnMemoire.Fabrique();
            Jetons().Ecrire(new JetonTiktok("acces-1", Midi.AddHours(3), "refresh-1", Midi.AddDays(100), "OPEN-DU-JETON"));
            var t = Midi;
            var h = new FauxHttp { Reponse = TiktokOk };
            var s = Service(h, () => t, creerCompte: creer);

            await using (var db = fab())
                Assert.Equal("direct", Json(await Controleur(db).LiveTiktok(s, false, null, null, CancellationToken.None)).GetProperty("etat").GetString());
            t = Midi.AddSeconds(s.CacheSecondes + 1); // 2e clic après le cache : vraie relecture, donc 2e appel à « enregistrer »
            await using (var db = fab())
            {
                var json = Json(await Controleur(db).LiveTiktok(s, false, null, null, CancellationToken.None));
                Assert.Equal("direct", json.GetProperty("etat").GetString());
                Assert.Equal(1200, json.GetProperty("compte").GetProperty("Abonnes").GetInt64()); // affiché dans tous les cas
            }
            Assert.Equal(2, h.Appels.Count(a => a.Url.Contains("/v2/user/info/")));

            await using (var db = fab())
            {
                var comptes = await db.ReseauComptes.ToListAsync();
                if (!cree)
                {
                    Assert.Empty(comptes);
                    Assert.Equal(0, await db.ReseauRelevesJour.CountAsync());
                    Assert.Equal(0, await db.ReseauComptesJour.CountAsync());
                    return;
                }
                var c = Assert.Single(comptes);
                Assert.Equal("tiktok", c.Reseau);
                Assert.Equal("OPEN1", c.IdExterne);
                Assert.Equal("mimia", c.Nom);
                Assert.True(c.Actif);
                Assert.Equal(3, await db.ReseauRelevesJour.CountAsync()); // même jour : fusion, pas de doublon
                Assert.Equal(1, await db.ReseauComptesJour.CountAsync());
            }
        }

        [Fact]
        public void Totaux_sans_vue_engagement_nul_et_sans_borne_tout_compte()
        {
            var v = new[] { new VideoTiktok("A", null, Midi, null, null, null, 0, 0, 0, 0), new VideoTiktok("B", null, null, null, null, null, null, 2, null, null) };
            var t = ReseauxTiktok.Totaux(v, null, null);
            Assert.Equal(2, t.NbVideos);
            Assert.Null(t.Engagement);
            Assert.Equal(1, ReseauxTiktok.Totaux(v, new DateOnly(2026, 12, 9), null).NbVideos); // sans date = hors période bornée
        }
    }
}
