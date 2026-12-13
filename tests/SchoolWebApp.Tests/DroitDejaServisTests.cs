using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// `GET /admin/diffusion/deja-servis` (Omar, 13/12/2026) : elle dit quand une adresse a reçu un courriel et lequel →
    /// le droit de l'onglet « Mails » est exigé (403 sans lui, sans rien lire), le super-administrateur passe toujours.
    /// </summary>
    public class DroitDejaServisTests
    {
        private static (AdminController Controleur, Mock<IAdminService> Service) Monter(string[] droits, bool superAdmin)
        {
            var service = new Mock<IAdminService>();
            service.Setup(s => s.GetOngletsAdminParMailAsync("admin@exemple.test")).ReturnsAsync(droits);

            var controleur = new AdminController(
                service.Object, NullLogger<AdminController>.Instance,
                new ComptesProteges(new ConfigurationBuilder().Build()),
                Microsoft.Extensions.Options.Options.Create(new ExemptionFacturation()));

            var claims = new List<Claim> { new("role", "Admin") };
            if (superAdmin) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));
            controleur.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) },
            };
            return (controleur, service);
        }

        private static ICurrentUserAccessor Admin()
        {
            var u = new Mock<ICurrentUserAccessor>();
            u.SetupGet(x => x.Mail).Returns("admin@exemple.test");
            return u.Object;
        }

        private static Mock<IPlafondMarketing> Plafond()
        {
            var p = new Mock<IPlafondMarketing>();
            p.Setup(x => x.AvertissementsAsync(It.IsAny<IReadOnlyList<(int?, string, string?)>>(), It.IsAny<string?>(),
                    It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([]);
            return p;
        }

        [Fact]
        public void L_onglet_mails_est_une_cle_connue()
        {
            Assert.Equal("mails", OngletsAdmin.Mails);
            Assert.Contains(OngletsAdmin.Mails, OngletsAdmin.Toutes);
        }

        [Fact]
        public async Task Sans_l_onglet_mails_403_sans_rien_lire()
        {
            var (c, _) = Monter(["parents", "historique_mails"], superAdmin: false);
            var plafond = Plafond();

            var r = await c.DejaServis(Mock.Of<IEnvoiAutomatiqueRepository>(), plafond.Object, Admin(), CancellationToken.None,
                destinataire: "x@famille.fr");

            Assert.Equal(403, Assert.IsType<ObjectResult>(r).StatusCode);
            plafond.Verify(x => x.AvertissementsAsync(It.IsAny<IReadOnlyList<(int?, string, string?)>>(), It.IsAny<string?>(),
                It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Avec_l_onglet_mails_200()
        {
            var (c, _) = Monter([OngletsAdmin.Mails], superAdmin: false);

            var r = await c.DejaServis(Mock.Of<IEnvoiAutomatiqueRepository>(), Plafond().Object, Admin(), CancellationToken.None,
                destinataire: "x@famille.fr");

            Assert.IsType<OkObjectResult>(r);
        }

        [Fact]
        public async Task Le_super_administrateur_passe_toujours()
        {
            var (c, service) = Monter([], superAdmin: true);

            var r = await c.DejaServis(Mock.Of<IEnvoiAutomatiqueRepository>(), Plafond().Object, Admin(), CancellationToken.None,
                destinataire: "x@famille.fr");

            Assert.IsType<OkObjectResult>(r);
            service.Verify(s => s.GetOngletsAdminParMailAsync(It.IsAny<string?>()), Times.Never);
        }
    }
}
