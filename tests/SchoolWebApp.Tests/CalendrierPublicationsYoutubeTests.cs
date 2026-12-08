using System.Security.Claims;
using System.Text;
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
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// PLANNING DES RÉSEAUX + YOUTUBE (08/12/2026) : « youtube » et le format « short » acceptés par le calendrier
    /// (écran, collecteur, import), sans rien changer pour Instagram. Base en mémoire.
    /// </summary>
    public class CalendrierPublicationsYoutubeTests
    {
        private const string Cle = "cle-de-test-reseaux";

        private static ReseauxController Controleur(SchoolWebAppDatabaseContext db, string? cleRecue = null)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync([]);
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection([new KeyValuePair<string, string?>(ReseauxController.CleConfiguration, Cle)]).Build();
            var c = new ReseauxController(db, admin.Object, new Mock<ICurrentUserAccessor>().Object, config, NullLogger<ReseauxController>.Instance);
            var http = new DefaultHttpContext();
            if (cleRecue is not null) http.Request.Headers[ReseauxController.EnTeteCle] = cleRecue;
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid") };
            if (cleRecue is null) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));
            http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
            c.ControllerContext = new ControllerContext { HttpContext = http };
            return c;
        }

        private static int Statut(IActionResult r) => r switch { ObjectResult o => o.StatusCode ?? 200, StatusCodeResult s => s.StatusCode, _ => -1 };

        private static string CsvYoutube() => Encoding.UTF8.GetString(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "CalendrierReseaux", "import-youtube-shorts.csv")));

        [Theory]
        [InlineData("youtube")]
        [InlineData("YouTube")]
        [InlineData("yt")]
        [InlineData(" YT ")]
        [InlineData("You Tube")]
        [InlineData("youtube shorts")]
        public void Csv_ReseauYoutube_Normalise(string brut) => Assert.Equal("youtube", CalendrierPublications.Reseau(brut));

        [Theory]
        [InlineData("instagram", "instagram")]
        [InlineData("", "instagram")]
        [InlineData(null, "instagram")]
        [InlineData("Facebook", "facebook")]
        [InlineData("twitter", "x")]
        [InlineData("TikTok", "tiktok")]
        [InlineData("yty", "instagram")]   // pas « yt » exact, pas « youtu… » : défaut inchangé
        public void Csv_AutresReseaux_Inchanges(string? brut, string attendu) => Assert.Equal(attendu, CalendrierPublications.Reseau(brut));

        [Theory]
        [InlineData("short", "short")]
        [InlineData("Short", "short")]
        [InlineData("Shorts", "short")]
        [InlineData("Reel", "reel")]
        [InlineData("vidéo", "video")]
        [InlineData("", "post")]
        public void Csv_Format(string brut, string attendu) => Assert.Equal(attendu, CalendrierPublications.Format(brut));

        [Theory]
        [InlineData("YouTube", "Short", "youtube", "short")]
        [InlineData("yt", "shorts", "youtube", "short")]
        [InlineData("youtube", "short", "youtube", "short")]
        [InlineData("Instagram", "Reel", "instagram", "reel")]
        [InlineData("instagram", "reel", "instagram", "reel")]
        public void Json_Normalise_PuisAccepte(string reseau, string format, string reseauAttendu, string formatAttendu)
        {
            var e = new EntreePublication { Titre = "t", PrevuLe = new DateTime(2026, 12, 8, 12, 30, 0), Reseau = reseau, Format = format };
            Assert.Null(CalendrierPublications.Verifier(e, ajout: true));
            Assert.Equal(reseauAttendu, e.Reseau);
            Assert.Equal(formatAttendu, e.Format);
        }

        [Theory]
        [InlineData("myspace", null, "Réseau inconnu.")]
        [InlineData("you", null, "Réseau inconnu.")]
        [InlineData(null, "shortcut", "Format inconnu.")]
        public void Json_Inconnu_ToujoursRefuse(string? reseau, string? format, string message)
        {
            var e = new EntreePublication { Titre = "t", PrevuLe = DateTime.Now, Reseau = reseau, Format = format };
            Assert.Equal(message, CalendrierPublications.Verifier(e, ajout: true));
        }

        [Fact]
        public async Task Collecteur_ShortYoutube_Ajoute_PuisPublieAvecLienShorts()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var c = Controleur(db, cleRecue: Cle);
                Assert.Equal(201, Statut(await c.CollecteurPublication(new EntreePublication
                {
                    Code = "YT-01", Reseau = "YouTube", Format = "Short", Titre = "Il apprend ses dates… #Shorts",
                    PrevuLe = new DateTime(2026, 12, 8, 12, 30, 0), Statut = "pret",
                }, default)));
                var r = await c.CollecteurPublie(new EntreePublie { Code = "YT-01", Lien = "https://youtube.com/shorts/AbCdEf12345", IdExterne = "AbCdEf12345" }, default);
                Assert.Equal(200, Statut(r));
                Assert.Equal(400, Statut(await c.CollecteurPublie(new EntreePublie { Code = "YT-01", Lien = "youtube.com/shorts/AbCdEf12345" }, default)));
            }
            await using (var db = nouveau())
            {
                var p = db.PublicationsPrevues.Single();
                Assert.Equal("youtube", p.Reseau);
                Assert.Equal("short", p.Format);
                Assert.Equal("publie", p.Statut);
                Assert.Equal("https://youtube.com/shorts/AbCdEf12345", p.Lien);
                Assert.Equal("AbCdEf12345", p.IdExterne);
            }
        }

        [Fact]
        public async Task Ecran_ModifierEnYoutube_EtReseauInconnu400()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var c = Controleur(db);
            Assert.Equal(201, Statut(await c.AjouterPublication(new EntreePublication { Titre = "t", PrevuLe = new DateTime(2026, 12, 10, 18, 30, 0) }, default)));
            var id = db.PublicationsPrevues.Single().Id;
            Assert.Equal(200, Statut(await c.ModifierPublication(id, new EntreePublication { Reseau = "yt", Format = "Short" }, default)));
            Assert.Equal(400, Statut(await c.ModifierPublication(id, new EntreePublication { Reseau = "myspace" }, default)));
            var p = db.PublicationsPrevues.Single();
            Assert.Equal(("youtube", "short"), (p.Reseau, p.Format));
        }

        /// <summary>
        /// Le fichier qui sera envoyé à `calendrier/collecteur/import` après la MEP (revues/planning-youtube/import-youtube.json) :
        /// 8 Shorts importés, YT-R1 (remplaçant) écarté, aucune collision avec les IG-xx déjà en base.
        /// </summary>
        [Fact]
        public async Task Import_FichierShorts_8Youtube_YTR1Ecarte_IGIntact()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                db.PublicationsPrevues.Add(new PublicationPrevue
                {
                    Code = "IG-01", Reseau = "instagram", Format = "reel", Titre = "Reel IG", Statut = "prevu",
                    PrevuLe = new DateTime(2026, 12, 8, 12, 30, 0), CreeLe = DateTime.UtcNow, MajLe = DateTime.UtcNow,
                });
                await db.SaveChangesAsync();
            }
            await using (var db = nouveau())
            {
                var r = await Controleur(db, cleRecue: Cle).CollecteurImport(new EntreeImport { Csv = CsvYoutube() }, default);
                Assert.Equal(200, Statut(r));
                var res = (ResultatImport)((ObjectResult)r).Value!;
                Assert.Equal(8, res.Ajoutees);
                Assert.Equal(0, res.MisesAJour);
                Assert.Equal(1, res.Ignorees);
                Assert.Single(res.Remarques, x => x.Contains("YT-R1") && x.Contains("remplaçant"));
            }
            await using (var db = nouveau())
            {
                var ig = db.PublicationsPrevues.Single(p => p.Code == "IG-01");
                Assert.Equal(("instagram", "reel", "Reel IG"), (ig.Reseau, ig.Format, ig.Titre));

                var yt = db.PublicationsPrevues.Where(p => p.Reseau == "youtube").OrderBy(p => p.PrevuLe).ToList();
                Assert.Equal(["YT-01", "YT-06", "YT-09", "YT-13", "YT-15", "YT-19", "YT-21", "YT-24"], yt.Select(p => p.Code));
                Assert.All(yt, p => Assert.Equal("short", p.Format));
                Assert.All(yt, p => Assert.Equal("pret", p.Statut));
                Assert.All(yt, p => Assert.EndsWith("#Shorts", p.Titre));
                Assert.All(yt, p => Assert.StartsWith("livraisons/", p.LienVisuel));
                Assert.All(yt, p => Assert.StartsWith("Même fichier que le Reel IG", p.Notes));
                Assert.All(yt, p => Assert.DoesNotContain("livraisons/", p.Notes));

                var yt01 = yt[0];
                Assert.Equal(new DateTime(2026, 12, 8, 12, 30, 0), yt01.PrevuLe);
                Assert.Equal("Il apprend ses dates par cœur… et tout s'efface au contrôle ? #Shorts", yt01.Titre);
                Assert.Equal("livraisons/2026-12-07_calendrier-instagram/a-produire/reel_fil-rouge_accroche.mp4", yt01.LienVisuel);
                Assert.Contains("CONDITIONNEL : suit IG-13", yt.Single(p => p.Code == "YT-13").Notes);
            }
            await using (var db = nouveau())   // rejoué : idempotent
            {
                var res = (ResultatImport)((ObjectResult)await Controleur(db, cleRecue: Cle).CollecteurImport(new EntreeImport { Csv = CsvYoutube() }, default)).Value!;
                Assert.Equal((0, 8), (res.Ajoutees, res.MisesAJour));
            }
            await using (var db = nouveau()) Assert.Equal(9, db.PublicationsPrevues.Count());
        }
    }
}
