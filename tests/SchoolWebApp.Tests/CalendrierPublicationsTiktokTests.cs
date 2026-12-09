using System.Security.Claims;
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
    /// PLANNING DES RÉSEAUX + TIKTOK (09/12/2026, Min's 5964) : « tiktok » (format « video ») accepté par le calendrier
    /// (écran, collecteur, collecteur/publie avec un code TT-xx), sans rien changer pour les autres réseaux. Base en mémoire.
    /// </summary>
    public class CalendrierPublicationsTiktokTests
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

        [Theory]
        [InlineData("tiktok")]
        [InlineData("TikTok")]
        [InlineData("Tik Tok")]
        [InlineData("tik-tok")]
        [InlineData("tt")]
        [InlineData(" TT ")]
        public void Csv_ReseauTiktok_Normalise(string brut) => Assert.Equal("tiktok", CalendrierPublications.Reseau(brut));

        [Theory]
        [InlineData("TikTok", "Vidéo", "tiktok", "video")]
        [InlineData("tt", "video", "tiktok", "video")]
        [InlineData("Tik Tok", "video", "tiktok", "video")]
        [InlineData("tik-tok", "video", "tiktok", "video")]
        [InlineData("YouTube", "Short", "youtube", "short")]
        [InlineData("Instagram", "Reel", "instagram", "reel")]
        public void Json_Normalise_PuisAccepte(string reseau, string format, string reseauAttendu, string formatAttendu)
        {
            var e = new EntreePublication { Titre = "t", PrevuLe = new DateTime(2026, 12, 9, 13, 42, 0), Reseau = reseau, Format = format };
            Assert.Null(CalendrierPublications.Verifier(e, ajout: true));
            Assert.Equal(reseauAttendu, e.Reseau);
            Assert.Equal(formatAttendu, e.Format);
        }

        [Theory]
        [InlineData("ttk")]
        [InlineData("tok")]
        public void Json_Inconnu_ToujoursRefuse(string reseau)
        {
            var e = new EntreePublication { Titre = "t", PrevuLe = DateTime.Now, Reseau = reseau };
            Assert.Equal("Réseau inconnu.", CalendrierPublications.Verifier(e, ajout: true));
        }

        /// <summary>
        /// Le cas réel du 09/12 (« En direct », 13h42) : le collecteur crée TT-01 (prêt), puis le passe en publié avec le lien
        /// et l'identifiant TikTok. Un lien sans https:// reste refusé ; un code inconnu → 404.
        /// </summary>
        [Fact]
        public async Task Collecteur_Tiktok_Ajoute_PuisPublieAvecLien()
        {
            const string lien = "https://www.tiktok.com/@mimia.fr/video/7717283780020473110";
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var c = Controleur(db, cleRecue: Cle);
                Assert.Equal(201, Statut(await c.CollecteurPublication(new EntreePublication
                {
                    Code = "TT-01", Reseau = "TikTok", Format = "video", Titre = "En direct",
                    PrevuLe = new DateTime(2026, 12, 9, 13, 42, 0), Statut = "pret",
                }, default)));
                Assert.Equal(200, Statut(await c.CollecteurPublie(new EntreePublie { Code = "TT-01", Lien = lien, IdExterne = "7717283780020473110" }, default)));
                Assert.Equal(400, Statut(await c.CollecteurPublie(new EntreePublie { Code = "TT-01", Lien = "tiktok.com/@mimia.fr/video/1" }, default)));
                Assert.Equal(404, Statut(await c.CollecteurPublie(new EntreePublie { Code = "TT-99", Lien = lien }, default)));
                Assert.Equal(401, Statut(await Controleur(db, cleRecue: "mauvaise").CollecteurPublie(new EntreePublie { Code = "TT-01", Lien = lien }, default)));
            }
            await using (var db = nouveau())
            {
                var p = db.PublicationsPrevues.Single();
                Assert.Equal(("tiktok", "video", "publie"), (p.Reseau, p.Format, p.Statut));
                Assert.Equal(lien, p.Lien);
                Assert.Equal("7717283780020473110", p.IdExterne);
                Assert.NotNull(p.PublieLe);
            }
        }

        /// <summary>Ajout direct « publié » en un seul appel (commande de reprise après MEP) : accepté avec le lien.</summary>
        [Fact]
        public async Task Collecteur_Tiktok_PublieEnUnAppel()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var c = Controleur(db, cleRecue: Cle);
            Assert.Equal(400, Statut(await c.CollecteurPublication(new EntreePublication
            {
                Code = "TT-02", Reseau = "tiktok", Format = "video", Titre = "x", PrevuLe = new DateTime(2026, 12, 9, 13, 42, 0), Statut = "publie",
            }, default)));
            Assert.Equal(201, Statut(await c.CollecteurPublication(new EntreePublication
            {
                Code = "TT-02", Reseau = "tiktok", Format = "video", Titre = "x", PrevuLe = new DateTime(2026, 12, 9, 13, 42, 0), Statut = "publie",
                Lien = "https://www.tiktok.com/@mimia.fr/video/1", IdExterne = "1",
            }, default)));
        }

        [Fact]
        public async Task Ecran_ModifierEnTiktok()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var c = Controleur(db);
            Assert.Equal(201, Statut(await c.AjouterPublication(new EntreePublication { Titre = "t", PrevuLe = new DateTime(2026, 12, 10, 18, 30, 0) }, default)));
            var id = db.PublicationsPrevues.Single().Id;
            Assert.Equal(200, Statut(await c.ModifierPublication(id, new EntreePublication { Reseau = "TikTok", Format = "video" }, default)));
            Assert.Equal(("tiktok", "video"), (db.PublicationsPrevues.Single().Reseau, db.PublicationsPrevues.Single().Format));
        }
    }
}
