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
    /// PLANNING DES RÉSEAUX + X (10/12/2026, Min's 6083) : « x » (codes X-01…, formats post / vidéo / image) accepté par le
    /// calendrier comme « tiktok » (écran, collecteur, collecteur/publie). Base en mémoire.
    /// </summary>
    public class CalendrierPublicationsXTests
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
        [InlineData("x")]
        [InlineData(" X ")]
        [InlineData("Twitter")]
        public void Csv_ReseauX_Normalise(string brut) => Assert.Equal("x", CalendrierPublications.Reseau(brut));

        [Theory]
        [InlineData("X", "post", "x", "post")]
        [InlineData("X", "Vidéo", "x", "video")]
        [InlineData("X", "image", "x", "post")]
        [InlineData("x", "Photo", "x", "post")]
        [InlineData("twitter", "tweet", "x", "tweet")]
        [InlineData("Instagram", "Image", "instagram", "post")]
        public void Json_Normalise_PuisAccepte(string reseau, string format, string reseauAttendu, string formatAttendu)
        {
            var e = new EntreePublication { Titre = "t", PrevuLe = new DateTime(2026, 12, 10, 9, 0, 0), Reseau = reseau, Format = format };
            Assert.Null(CalendrierPublications.Verifier(e, ajout: true));
            Assert.Equal(reseauAttendu, e.Reseau);
            Assert.Equal(formatAttendu, e.Format);
        }

        [Fact]
        public void Json_FormatInconnu_ToujoursRefuse()
        {
            var e = new EntreePublication { Titre = "t", PrevuLe = DateTime.Now, Reseau = "x", Format = "gif" };
            Assert.Equal("Format inconnu.", CalendrierPublications.Verifier(e, ajout: true));
        }

        [Fact]
        public async Task Collecteur_X_Ajoute_PuisPublieAvecLien()
        {
            const string lien = "https://x.com/mimia_fr/status/1866000000000000001";
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var c = Controleur(db, cleRecue: Cle);
                Assert.Equal(201, Statut(await c.CollecteurPublication(new EntreePublication
                {
                    Code = "X-01", Reseau = "X", Format = "image", Titre = "Devoirs du soir",
                    PrevuLe = new DateTime(2026, 12, 10, 18, 0, 0), Statut = "pret",
                }, default)));
                Assert.Equal(200, Statut(await c.CollecteurPublie(new EntreePublie { Code = "X-01", Lien = lien, IdExterne = "1866000000000000001" }, default)));
                Assert.Equal(404, Statut(await c.CollecteurPublie(new EntreePublie { Code = "X-99", Lien = lien }, default)));
            }
            await using (var db = nouveau())
            {
                var p = db.PublicationsPrevues.Single();
                Assert.Equal(("X-01", "x", "post", "publie"), (p.Code, p.Reseau, p.Format, p.Statut));
                Assert.Equal(lien, p.Lien);
                Assert.NotNull(p.PublieLe);
            }
        }

        [Fact]
        public async Task Ecran_ModifierEnX()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var c = Controleur(db);
            Assert.Equal(201, Statut(await c.AjouterPublication(new EntreePublication { Titre = "t", PrevuLe = new DateTime(2026, 12, 10, 18, 30, 0) }, default)));
            var id = db.PublicationsPrevues.Single().Id;
            Assert.Equal(200, Statut(await c.ModifierPublication(id, new EntreePublication { Reseau = "X", Format = "video" }, default)));
            Assert.Equal(("x", "video"), (db.PublicationsPrevues.Single().Reseau, db.PublicationsPrevues.Single().Format));
        }
    }
}
