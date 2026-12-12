using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LE THÈME DES TEMPLATES ET DES POPUPS (Min's, 12/12/2026) : enregistré, gardé quand l'écran ne l'envoie pas,
    /// effacé quand il est vide (→ « Autres »), refusé au-delà de 60 caractères. Base en mémoire, aucun envoi.
    /// </summary>
    public class ThemesModelesTests
    {
        private static PopupsAdminController Admin(SchoolWebAppDatabaseContext db)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync([]);
            var utilisateur = new Mock<ICurrentUserAccessor>();
            utilisateur.Setup(u => u.Mail).Returns("admin@exemple.invalid");
            var c = new PopupsAdminController(db, admin.Object, utilisateur.Object, NullLogger<PopupsAdminController>.Instance);
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid"), new(ClaimTypes.Role, "SuperAdmin") };
            c.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) },
            };
            return c;
        }

        [Fact]
        public async Task Popup_theme_cree_garde_si_absent_efface_si_vide_refuse_si_trop_long()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            var admin = Admin(db);

            Assert.IsType<OkObjectResult>(await admin.CreerModele(new("M", "Titre", "texte", null, null, "  Parrainage "), default));
            var m = await db.PopupModeles.AsNoTracking().SingleAsync();
            Assert.Equal("Parrainage", m.Theme);

            // Écran qui n'envoie pas le thème : inchangé.
            await admin.ModifierModele(m.Id, new("M2", "Titre", "texte", null, null), default);
            Assert.Equal("Parrainage", (await db.PopupModeles.AsNoTracking().SingleAsync()).Theme);

            // Vide : « Autres ».
            await admin.ModifierModele(m.Id, new("M2", "Titre", "texte", null, null, ""), default);
            Assert.Null((await db.PopupModeles.AsNoTracking().SingleAsync()).Theme);

            var refus = await admin.ModifierModele(m.Id, new("M2", "Titre", "texte", null, null, new string('x', 61)), default);
            Assert.IsType<BadRequestObjectResult>(refus);
        }

        [Fact]
        public async Task Template_mail_theme_cree_garde_si_absent_efface_si_vide()
        {
            var fabrique = ContexteEnMemoire.Fabrique();
            int id;
            await using (var c = fabrique())
            {
                var depot = new ModeleMailRepository(c);
                var d = await depot.CreerAsync(NatureModeleMail.Diffusion, "Nom", null, "Objet", "Titre", "Texte",
                    [], [], default, null, " Avis ");
                id = d.Id;
                Assert.Equal("Avis", d.Theme);
            }

            await using (var c = fabrique())
            {
                var depot = new ModeleMailRepository(c);
                await depot.ModifierContenuAsync(id, null, null, "Objet", "Titre", "Texte", default, null, null);
                Assert.Equal("Avis", (await depot.GetDetailAsync(id))!.Theme);

                await depot.ModifierContenuAsync(id, null, null, "Objet", "Titre", "Texte", default, null, "Paiement");
                Assert.Equal("Paiement", (await depot.GetResumesAsync(NatureModeleMail.Diffusion)).Single().Theme);

                await depot.ModifierContenuAsync(id, null, null, "Objet", "Titre", "Texte", default, null, "");
                Assert.Null((await depot.GetDetailAsync(id))!.Theme);
            }
        }
    }
}
