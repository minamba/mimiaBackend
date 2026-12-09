using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Auth;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Models;
using Parent = SchoolWebApp.Domain.Models.Parent;
using SchoolWebApp.Domain.Repositories;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// « Voir comme le parent » — retour d'Omar (09/12/2026) : la lecture seule doit tenir AU NIVEAU DE LA BASE,
    /// même quand un GET veut écrire (ex. : le code de parrainage créé à la première lecture).
    /// </summary>
    public class VueParentAdminGardeEfTests
    {
        private static IHttpContextAccessor Requete(bool vueAdmin)
        {
            var claims = new List<Claim> { new("sub", "sub-parent-42") };
            if (vueAdmin) claims.Add(new Claim(VueParentAdmin.ClaimAdmin, "sub-admin"));
            var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) };
            // Pas le vrai HttpContextAccessor : son contexte est partagé (AsyncLocal) entre toutes ses instances.
            return Mock.Of<IHttpContextAccessor>(a => a.HttpContext == http);
        }

        private static IHttpContextAccessor SansRequete() => Mock.Of<IHttpContextAccessor>();

        private static SchoolWebAppDatabaseContext Base(IHttpContextAccessor http, string nom) =>
            new(new DbContextOptionsBuilder<SchoolWebAppDatabaseContext>()
                .UseInMemoryDatabase(nom)
                .AddInterceptors(new VueParentAdminGardeEf(http))
                .Options);

        [Fact]
        public async Task En_vue_admin_toute_sauvegarde_est_refusee_et_rien_n_est_ecrit()
        {
            var nom = "garde-" + Guid.NewGuid();
            await using (var ctx = Base(Requete(vueAdmin: true), nom))
            {
                ctx.CodesParrainage.Add(new CodeParrainage { ParentId = 42, Code = "CLAIRE-AB12", DateCreation = DateTime.UtcNow });
                await Assert.ThrowsAsync<VueAdminLectureSeuleException>(() => ctx.SaveChangesAsync());
                Assert.Throws<VueAdminLectureSeuleException>(() => ctx.SaveChanges());
            }

            await using var verif = Base(Requete(vueAdmin: false), nom);
            Assert.Equal(0, await verif.CodesParrainage.CountAsync());
        }

        [Fact]
        public async Task Hors_vue_admin_la_sauvegarde_passe()
        {
            var nom = "garde-" + Guid.NewGuid();
            await using var ctx = Base(Requete(vueAdmin: false), nom);
            ctx.CodesParrainage.Add(new CodeParrainage { ParentId = 42, Code = "CLAIRE-AB12", DateCreation = DateTime.UtcNow });
            Assert.Equal(1, await ctx.SaveChangesAsync());
        }

        [Fact]
        public async Task Hors_requete_http_tache_de_fond_la_sauvegarde_passe()
        {
            await using var ctx = Base(SansRequete(), "garde-" + Guid.NewGuid());
            ctx.CodesParrainage.Add(new CodeParrainage { ParentId = 42, Code = "CLAIRE-AB12", DateCreation = DateTime.UtcNow });
            Assert.Equal(1, await ctx.SaveChangesAsync());
        }

        [Fact]
        public async Task Le_middleware_traduit_le_refus_de_la_base_en_403_lecture_seule()
        {
            var protection = new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
            var parents = new Mock<SchoolWebApp.Domain.Services.IParentService>();
            parents.Setup(p => p.GetParentByIdAsync(42)).ReturnsAsync(new Parent { Id = 42, IdentityUserId = "sub-parent-42" });

            var mw = new VueParentAdminMiddleware(_ => throw new VueAdminLectureSeuleException(),
                NullLogger<VueParentAdminMiddleware>.Instance);
            var contexte = new DefaultHttpContext();
            contexte.Request.Method = "GET";
            contexte.Request.Path = "/abonnements/parrainage";
            contexte.Response.Body = new MemoryStream();
            contexte.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim("sub", "sub-admin"), new Claim("role", "Admin"),
            }, "Bearer"));
            contexte.Request.Headers[VueParentAdmin.EnTete] =
                VueParentAdmin.Emettre(protection, "sub-admin", 42, DateTimeOffset.UtcNow.AddHours(1));

            await mw.InvokeAsync(contexte, protection, parents.Object);

            Assert.Equal(403, contexte.Response.StatusCode);
            var corps = System.Text.Encoding.UTF8.GetString(((MemoryStream)contexte.Response.Body).ToArray());
            Assert.Contains(VueParentAdmin.CodeLectureSeule, corps);
        }

        // ---- GET /abonnements/parrainage, de bout en bout (contrôleur + service + dépôt + base en mémoire) ----

        private static async Task<(IActionResult Reponse, int Lignes)> GetParrainage(bool vueAdmin, string? codeExistant)
        {
            var http = Requete(vueAdmin);
            var nom = "parrainage-" + Guid.NewGuid();
            if (codeExistant is not null)
            {
                await using var amorce = Base(SansRequete(), nom);
                amorce.CodesParrainage.Add(new CodeParrainage { ParentId = 42, Code = codeExistant, DateCreation = DateTime.UtcNow });
                await amorce.SaveChangesAsync();
            }

            await using var ctx = Base(http, nom);
            var reglages = new Mock<IReglageRepository>();
            reglages.Setup(r => r.LireAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("10");
            var service = new CodesPromoService(
                new CodesPromoRepository(ctx), reglages.Object, Mock.Of<IAbonnementRepository>(), Mock.Of<IParentRepository>(),
                Options.Create(new OptionsStripe()), NullLogger<CodesPromoService>.Instance);

            var resolver = new Mock<IChatContexteResolver>();
            resolver.Setup(r => r.ResoudreParentAsync()).ReturnsAsync(new Parent { Id = 42, Prenom = "Claire" });
            var controleur = new AbonnementsController(
                Mock.Of<IAbonnementRepository>(), resolver.Object, Options.Create(new ExemptionFacturation()),
                NullLogger<AbonnementsController>.Instance);

            var reponse = await controleur.Parrainage(service, new CurrentUserAccessor(http), CancellationToken.None);

            await using var verif = Base(SansRequete(), nom);
            return (reponse, await verif.CodesParrainage.CountAsync(c => c.ParentId == 42));
        }

        [Fact]
        public async Task Vue_admin_parent_sans_code_le_get_parrainage_ne_cree_aucune_ligne()
        {
            var (reponse, lignes) = await GetParrainage(vueAdmin: true, codeExistant: null);

            var etat = Assert.IsType<EtatParrainage>(Assert.IsType<OkObjectResult>(reponse).Value);
            Assert.True(etat.Actif);
            Assert.Null(etat.Code);                // « pas encore de code »
            Assert.Equal(0, lignes);               // 0 ligne CodeParrainage créée
        }

        [Fact]
        public async Task Vue_admin_parent_avec_code_le_get_parrainage_le_montre()
        {
            var (reponse, lignes) = await GetParrainage(vueAdmin: true, codeExistant: "CLAIRE-AB12");

            var etat = Assert.IsType<EtatParrainage>(Assert.IsType<OkObjectResult>(reponse).Value);
            Assert.Equal("CLAIRE-AB12", etat.Code);
            Assert.Equal(1, lignes);
        }

        [Fact]
        public async Task Vrai_parent_sans_code_le_get_parrainage_cree_toujours_son_code()
        {
            var (reponse, lignes) = await GetParrainage(vueAdmin: false, codeExistant: null);

            var etat = Assert.IsType<EtatParrainage>(Assert.IsType<OkObjectResult>(reponse).Value);
            Assert.StartsWith("CLAIRE-", etat.Code);
            Assert.Equal(1, lignes);
        }
    }
}
