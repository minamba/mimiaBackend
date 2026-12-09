using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Auth;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// « Voir comme le parent » (09/12/2026) : le middleware qui remplace l'identité de l'admin par celle du parent,
    /// en lecture seule.
    /// </summary>
    public class VueParentAdminTests
    {
        private const string SubAdmin = "sub-admin";
        private const string SubParent = "sub-parent-42";

        private readonly IDataProtectionProvider _protection = new EphemeralDataProtectionProvider();

        private static Parent LeParent() => new()
        {
            Id = 42,
            IdentityUserId = SubParent,
            Prenom = "Claire",
            Nom = "Martin",
            Mail = "claire.martin@exemple.test",
        };

        private static ClaimsPrincipal Admin(string sub = SubAdmin) => new(new ClaimsIdentity(new[]
        {
            new Claim("sub", sub),
            new Claim("role", "Admin"),
            new Claim("email", "admin@exemple.test"),
        }, "Bearer"));

        private static ClaimsPrincipal ParentOrdinaire() => new(new ClaimsIdentity(new[]
        {
            new Claim("sub", SubAdmin),
            new Claim("email", "x@exemple.test"),
        }, "Bearer"));

        private static ClaimsPrincipal Enfant() => new(new ClaimsIdentity(new[]
        {
            new Claim("sub", SubAdmin),
            new Claim(AuthentificationEleve.ClaimEleve, "7"),
        }, AuthentificationEleve.Schema));

        private string Billet(string adminSub = SubAdmin, int parentId = 42, TimeSpan? duree = null) =>
            VueParentAdmin.Emettre(_protection, adminSub, parentId, DateTimeOffset.UtcNow.Add(duree ?? TimeSpan.FromHours(1)));

        private record Resultat(bool Suivant, int Statut, string Corps, ClaimsPrincipal? Utilisateur);

        private async Task<Resultat> Passer(ClaimsPrincipal? qui, string? billet, string methode = "GET", Parent? parent = null)
        {
            var parents = new Mock<IParentService>();
            parents.Setup(p => p.GetParentByIdAsync(It.IsAny<int>()))
                   .ReturnsAsync((int id) => id == 42 ? (parent ?? LeParent()) : null);

            ClaimsPrincipal? vu = null;
            var suivant = false;
            var mw = new VueParentAdminMiddleware(ctx =>
            {
                suivant = true;
                vu = ctx.User;
                return Task.CompletedTask;
            }, NullLogger<VueParentAdminMiddleware>.Instance);

            var contexte = new DefaultHttpContext();
            contexte.Request.Method = methode;
            contexte.Request.Path = "/eleves";
            contexte.Response.Body = new MemoryStream();
            if (qui is not null) contexte.User = qui;
            if (billet is not null) contexte.Request.Headers[VueParentAdmin.EnTete] = billet;

            await mw.InvokeAsync(contexte, _protection, parents.Object);

            contexte.Response.Body.Position = 0;
            var corps = Encoding.UTF8.GetString(((MemoryStream)contexte.Response.Body).ToArray());
            return new Resultat(suivant, contexte.Response.StatusCode, corps, vu);
        }

        [Fact]
        public async Task Sans_en_tete_rien_ne_change()
        {
            var admin = Admin();
            var r = await Passer(admin, null, "POST");
            Assert.True(r.Suivant);
            Assert.Same(admin, r.Utilisateur);
        }

        [Fact]
        public async Task Admin_avec_billet_voit_le_compte_du_parent_sans_role_Admin()
        {
            var r = await Passer(Admin(), Billet());

            Assert.True(r.Suivant);
            Assert.Equal(SubParent, VueParentAdmin.Sub(r.Utilisateur));
            Assert.Equal("claire.martin@exemple.test", r.Utilisateur!.FindFirst("email")?.Value);
            Assert.True(r.Utilisateur.Identity!.IsAuthenticated);
            Assert.False(VueParentAdmin.EstAdmin(r.Utilisateur));                    // les écrans d'admin restent fermés
            Assert.Equal(SubAdmin, r.Utilisateur.FindFirst(VueParentAdmin.ClaimAdmin)?.Value);
        }

        [Fact]
        public async Task La_venue_du_parent_n_est_pas_notee_en_vue_admin()
        {
            var r = await Passer(Admin(), Billet());
            var accesseur = new CurrentUserAccessor(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = r.Utilisateur! } });

            Assert.True(accesseur.VueAdmin);
            Assert.False(((ICurrentUserAccessor)accesseur).NoteLaVenue);
            Assert.Equal(SubParent, accesseur.IdentityUserId);
            Assert.Null(accesseur.EleveId);
        }

        [Fact]
        public void Un_vrai_parent_note_toujours_sa_venue_et_un_enfant_jamais()
        {
            // HttpContextAccessor range le contexte dans un AsyncLocal STATIQUE : un accesseur à la fois.
            ICurrentUserAccessor parent = new CurrentUserAccessor(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = ParentOrdinaire() } });
            Assert.True(parent.NoteLaVenue);
            Assert.False(parent.VueAdmin);

            ICurrentUserAccessor enfant = new CurrentUserAccessor(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = Enfant() } });
            Assert.False(enfant.NoteLaVenue);
        }

        [Theory]
        [InlineData("POST")]
        [InlineData("PUT")]
        [InlineData("PATCH")]
        [InlineData("DELETE")]
        public async Task Toute_ecriture_est_refusee(string methode)
        {
            var r = await Passer(Admin(), Billet(), methode);
            Assert.False(r.Suivant);
            Assert.Equal(403, r.Statut);
            Assert.Contains(VueParentAdmin.CodeLectureSeule, r.Corps);
        }

        [Fact]
        public async Task Non_admin_avec_billet_vole_est_refuse()
        {
            var r = await Passer(ParentOrdinaire(), Billet());
            Assert.False(r.Suivant);
            Assert.Equal(403, r.Statut);
            Assert.Contains(VueParentAdmin.CodeBilletInvalide, r.Corps);
        }

        [Fact]
        public async Task Session_enfant_avec_billet_est_refusee()
        {
            var r = await Passer(Enfant(), Billet());
            Assert.False(r.Suivant);
            Assert.Equal(403, r.Statut);
        }

        [Fact]
        public async Task Anonyme_avec_billet_est_refuse()
        {
            var r = await Passer(null, Billet());
            Assert.False(r.Suivant);
            Assert.Equal(403, r.Statut);
        }

        [Fact]
        public async Task Billet_d_un_autre_admin_est_refuse()
        {
            var r = await Passer(Admin("autre-admin"), Billet());
            Assert.False(r.Suivant);
            Assert.Equal(403, r.Statut);
        }

        [Fact]
        public async Task Billet_perime_ou_trafique_est_refuse()
        {
            var perime = await Passer(Admin(), Billet(duree: TimeSpan.FromSeconds(-5)));
            Assert.Equal(403, perime.Statut);

            var trafique = await Passer(Admin(), Billet() + "x");
            Assert.Equal(403, trafique.Statut);

            var autreCle = VueParentAdmin.Emettre(new EphemeralDataProtectionProvider(), SubAdmin, 42, DateTimeOffset.UtcNow.AddHours(1));
            var r = await Passer(Admin(), autreCle);
            Assert.Equal(403, r.Statut);
        }

        [Fact]
        public async Task Parent_inexistant_est_refuse()
        {
            var r = await Passer(Admin(), Billet(parentId: 999));
            Assert.False(r.Suivant);
            Assert.Equal(403, r.Statut);
        }

        [Fact]
        public async Task Preflight_CORS_passe()
        {
            var r = await Passer(null, Billet(), "OPTIONS");
            Assert.True(r.Suivant);
        }

        [Theory]
        [InlineData("claire.martin@exemple.test", "cl…n@exemple.test")]
        [InlineData("ab@x.fr", "a…@x.fr")]
        [InlineData("abc@x.fr", "ab…@x.fr")]
        [InlineData(null, null)]
        public void Mail_masque(string? mail, string? attendu) =>
            Assert.Equal(attendu, VueParentAdmin.MasquerMail(mail));
    }
}
