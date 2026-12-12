using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LE DROIT « FICHIER CLIENTS » — Min's, le 12/12/2026 : `GET /admin/parents/repartition` répond 403 à un
    /// administrateur qui n'a pas le droit, 200 à celui qui l'a, et toujours 200 au super-administrateur.
    /// </summary>
    public class DroitFichierClientsTests
    {
        private static (AdminController Controleur, Mock<IAdminService> Service) Monter(string[] droits, bool superAdmin)
        {
            var service = new Mock<IAdminService>();
            service.Setup(s => s.GetOngletsAdminParMailAsync("admin@exemple.test")).ReturnsAsync(droits);
            service.Setup(s => s.GetRepartitionParentsAsync(It.IsAny<IReadOnlyCollection<string>>()))
                .ReturnsAsync(new RepartitionParents { Total = 7 });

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

        [Fact]
        public void Le_droit_existe_et_n_est_accorde_a_personne_par_defaut()
        {
            Assert.Contains(OngletsAdmin.FichierClients, OngletsAdmin.Toutes);
            Assert.Equal("fichier_clients", OngletsAdmin.FichierClients);
            Assert.DoesNotContain(OngletsAdmin.FichierClients, OngletsAdmin.Lire(null));
            Assert.DoesNotContain(OngletsAdmin.FichierClients, OngletsAdmin.Lire("parents,cout,revenu"));
        }

        [Fact]
        public async Task Sans_le_droit_la_route_repond_403_sans_lire_les_chiffres()
        {
            var (c, service) = Monter(["parents", "cout", "revenu"], superAdmin: false);

            var r = await c.GetRepartitionParents(Admin());

            Assert.Equal(403, Assert.IsType<ObjectResult>(r).StatusCode);
            service.Verify(s => s.GetRepartitionParentsAsync(It.IsAny<IReadOnlyCollection<string>>()), Times.Never);
        }

        [Fact]
        public async Task Avec_le_droit_la_route_repond_200()
        {
            var (c, _) = Monter(["parents", OngletsAdmin.FichierClients], superAdmin: false);

            var r = await c.GetRepartitionParents(Admin());

            var ok = Assert.IsType<OkObjectResult>(r);
            Assert.Equal(7, Assert.IsType<RepartitionParents>(ok.Value).Total);
        }

        [Fact]
        public async Task Le_super_administrateur_passe_toujours()
        {
            var (c, service) = Monter([], superAdmin: true);

            var r = await c.GetRepartitionParents(Admin());

            Assert.IsType<OkObjectResult>(r);
            service.Verify(s => s.GetOngletsAdminParMailAsync(It.IsAny<string?>()), Times.Never);
        }
    }
}
