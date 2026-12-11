using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// L'ONGLET ADMIN « POPUPS » (Min's, 11/12/2026) — cas figés B1 à B12 du compte rendu, base en mémoire, aucun envoi
    /// réel (parents et enfants fictifs).
    /// </summary>
    public class PopupsTests
    {
        private const string SubA = "sub-parent-a";
        private const string SubB = "sub-parent-b";

        // ------------------------------------------------------------------ fabrique

        private static async Task Peupler(SchoolWebAppDatabaseContext db)
        {
            db.Parents.AddRange(
                new Dal.Entities.Parent { Id = 1, IdentityUserId = SubA, Prenom = "Alice", Nom = "Test" },
                new Dal.Entities.Parent { Id = 2, IdentityUserId = SubB, Prenom = "Bruno", Nom = "Essai" });
            db.Eleves.AddRange(
                new Dal.Entities.Eleve { Id = 11, ParentId = 1, Prenom = "Léa" },
                new Dal.Entities.Eleve { Id = 12, ParentId = 1, Prenom = "Tom" },
                new Dal.Entities.Eleve { Id = 21, ParentId = 2, Prenom = "Zoé" });
            await db.SaveChangesAsync();
        }

        private static PopupsAdminController Admin(SchoolWebAppDatabaseContext db, bool superAdmin = true, string[]? onglets = null)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync(onglets ?? []);
            var utilisateur = new Mock<ICurrentUserAccessor>();
            utilisateur.Setup(u => u.Mail).Returns("admin@exemple.invalid");
            var c = new PopupsAdminController(db, admin.Object, utilisateur.Object, NullLogger<PopupsAdminController>.Instance);
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid") };
            if (superAdmin) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));
            c.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) },
            };
            return c;
        }

        private static PopupsController Utilisateur(SchoolWebAppDatabaseContext db, string sub, int? eleveId = null, bool vueAdmin = false)
        {
            var u = new Mock<ICurrentUserAccessor>();
            u.Setup(x => x.IdentityUserId).Returns(sub);
            u.Setup(x => x.EleveId).Returns(eleveId);
            u.Setup(x => x.VueAdmin).Returns(vueAdmin);
            return new PopupsController(db, u.Object);
        }

        private static int Statut(IActionResult r) => r switch
        {
            ObjectResult o => o.StatusCode ?? 200,
            StatusCodeResult s => s.StatusCode,
            _ => -1,
        };

        private static JsonElement Json(IActionResult r) =>
            JsonSerializer.SerializeToElement(((ObjectResult)r).Value);

        private static async Task<int> Modele(SchoolWebAppDatabaseContext db, string titre = "Nouveau",
            string texte = "Bonjour {{prenom}}, {{prenomEnfant}} a du nouveau.", string? libelle = null, string? lien = null)
        {
            var r = await Admin(db).CreerModele(new("Modèle", titre, texte, libelle, lien), default);
            Assert.Equal(200, Statut(r));
            return Json(r).GetProperty("Id").GetInt32();
        }

        private static async Task<int> Envoyer(SchoolWebAppDatabaseContext db, int modeleId, string cible, int? parentId = null,
            List<int>? eleves = null, DateTime? finLe = null)
        {
            var r = await Admin(db).Envoyer(new(modeleId, cible, parentId, eleves, finLe), default);
            Assert.Equal(200, Statut(r));
            return Json(r).GetProperty("Id").GetInt32();
        }

        private static async Task<List<JsonElement>> AAfficher(SchoolWebAppDatabaseContext db, string sub, int? eleveId = null, bool vueAdmin = false)
        {
            var r = await Utilisateur(db, sub, eleveId, vueAdmin).AAfficher(default);
            return Json(r).EnumerateArray().ToList();
        }

        // ------------------------------------------------------------------ B1 modèles + lien interne

        [Theory]
        [InlineData("/tarifs", true)]
        [InlineData("/eleves?onglet=1", true)]
        [InlineData("https://ailleurs.example", false)]
        [InlineData("//ailleurs.example", false)]
        [InlineData("javascript:alert(1)", false)]
        [InlineData("/\\ailleurs", false)]
        [InlineData("tarifs", false)]
        [InlineData("/a b", false)]
        public void B1_LienInterneSeulement(string lien, bool attendu) =>
            Assert.Equal(attendu, PopupsRegles.LienInterneValide(lien));

        [Fact]
        public async Task B1_Modele_Creer_Modifier_Supprimer_EtRefus()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            var admin = Admin(db);

            Assert.Equal(400, Statut(await admin.CreerModele(new("M", "", "texte", null, null), default)));
            Assert.Equal(400, Statut(await admin.CreerModele(new("M", "T", "texte", "Voir", null), default)));
            Assert.Equal(400, Statut(await admin.CreerModele(new("M", "T", "texte", "Voir", "https://x.example"), default)));
            Assert.Equal(400, Statut(await admin.CreerModele(new("", "T", "texte", null, null), default)));

            var id = await Modele(db, libelle: "Voir les tarifs", lien: "/tarifs");
            Assert.Equal(200, Statut(await admin.ModifierModele(id, new("M2", "T2", "x", null, null), default)));
            var liste = Json(await admin.ListerModeles(default)).EnumerateArray().ToList();
            Assert.Single(liste);
            Assert.Equal("T2", liste[0].GetProperty("Titre").GetString());
            Assert.Equal(JsonValueKind.Null, liste[0].GetProperty("BoutonLien").ValueKind);

            Assert.Equal(204, Statut(await admin.SupprimerModele(id, default)));
            Assert.Empty(db.PopupModeles);
        }

        // ------------------------------------------------------------------ B2 / B3 envois

        [Fact]
        public async Task B2_EnvoiParent_ParentEtEnfantsCoches_EtRefus()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            var m = await Modele(db);

            // un enfant d'un AUTRE parent → refus, rien n'est créé
            Assert.Equal(400, Statut(await Admin(db).Envoyer(new(m, "parent", 1, [11, 21], null), default)));
            Assert.Equal(400, Statut(await Admin(db).Envoyer(new(m, "parent", 999, [], null), default)));
            Assert.Equal(400, Statut(await Admin(db).Envoyer(new(m, "parent", null, null, null), default)));
            Assert.Equal(400, Statut(await Admin(db).Envoyer(new(m, "autre", 1, null, null), default)));
            Assert.Equal(400, Statut(await Admin(db).Envoyer(new(m, "parent", 1, null, DateTime.UtcNow.AddMinutes(-1)), default)));
            Assert.Empty(db.PopupEnvois);

            var enfants = Json(await Admin(db).EnfantsDuParent(1, default)).EnumerateArray().ToList();
            Assert.Equal(["Léa", "Tom"], enfants.Select(x => x.GetProperty("Prenom").GetString()));

            var e = await Envoyer(db, m, "parent", 1, [11]);
            var dest = db.PopupDestinataires.Where(d => d.EnvoiId == e).ToList();
            Assert.Equal(2, dest.Count);
            Assert.Contains(dest, d => d.ParentId == 1 && d.EleveId == null);
            Assert.Contains(dest, d => d.ParentId == 1 && d.EleveId == 11);
        }

        [Fact]
        public async Task B3_EnvoiTous_TousLesParentsEtTousLesEnfants()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            var e = await Envoyer(db, await Modele(db), "tous");
            var dest = db.PopupDestinataires.Where(d => d.EnvoiId == e).ToList();
            Assert.Equal(5, dest.Count); // 2 parents + 3 enfants
            Assert.Equal(2, dest.Count(d => d.EleveId == null));
            Assert.Contains(dest, d => d.ParentId == 2 && d.EleveId == 21);
        }

        [Fact]
        public async Task B13_EnvoiParents_TousLesParentsAucunEnfant_VueEtSuiviParentsSeulement()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            var e = await Envoyer(db, await Modele(db), "parents");

            // destinataires : les 2 parents existants à l'envoi, AUCUNE ligne enfant
            var dest = db.PopupDestinataires.Where(d => d.EnvoiId == e).ToList();
            Assert.Equal(2, dest.Count);
            Assert.All(dest, d => Assert.Null(d.EleveId));
            Assert.Equal("parents", db.PopupEnvois.Single(x => x.Id == e).Cible);

            // chaque parent la voit ; aucun élève (connexion enfant ou vue élève : même filtre EleveId)
            Assert.Single(await AAfficher(db, SubA));
            Assert.Single(await AAfficher(db, SubB));
            foreach (var (sub, eleve) in new[] { (SubA, 11), (SubA, 12), (SubB, 21) })
                Assert.Empty(await AAfficher(db, sub, eleveId: eleve));
            // un élève ne peut pas non plus la marquer « vue » (la ligne du parent n'est pas la sienne)
            Assert.Equal(404, Statut(await Utilisateur(db, SubA, 11).MarquerVue(dest[0].Id, default)));

            // une seule fois : vue par le parent A → plus affichée, compteurs du suivi = parents seulement
            var ligneA = (await AAfficher(db, SubA))[0].GetProperty("Id").GetInt32();
            Assert.Equal(204, Statut(await Utilisateur(db, SubA).MarquerVue(ligneA, default)));
            Assert.Empty(await AAfficher(db, SubA));
            var suivi = Json(await Admin(db).ListerEnvois(default)).EnumerateArray().Single();
            Assert.Equal("parents", suivi.GetProperty("Cible").GetString());
            Assert.Equal(2, suivi.GetProperty("total").GetInt32());
            Assert.Equal(1, suivi.GetProperty("vues").GetInt32());

            // un parent créé APRÈS l'envoi ne la reçoit pas (même règle que « tous »)
            db.Parents.Add(new Dal.Entities.Parent { Id = 3, IdentityUserId = "sub-parent-c", Prenom = "Chloé", Nom = "Après" });
            await db.SaveChangesAsync();
            Assert.Empty(await AAfficher(db, "sub-parent-c"));
        }

        // ------------------------------------------------------------------ B4 / B5 / B9 affichage

        [Fact]
        public async Task B4_ChacunLaSienne_ParentEnfantAutreParent()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            await Envoyer(db, await Modele(db), "parent", 1, [11]);

            Assert.Single(await AAfficher(db, SubA));               // le parent
            Assert.Single(await AAfficher(db, SubA, eleveId: 11));  // l'enfant coché
            Assert.Empty(await AAfficher(db, SubA, eleveId: 12));   // l'enfant NON coché
            Assert.Empty(await AAfficher(db, SubB));                // un autre parent
            Assert.Empty(await AAfficher(db, SubB, eleveId: 21));
        }

        [Fact]
        public async Task B5_PlusieursEnAttente_LaPlusAncienneDAbord()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            await Envoyer(db, await Modele(db, titre: "Première"), "parent", 1);
            await Envoyer(db, await Modele(db, titre: "Seconde"), "tous");
            // la 1re est vieillie pour que l'ordre ne dépende pas de l'horloge
            db.PopupEnvois.Single(e => e.Titre == "Première").EnvoyeLe = DateTime.UtcNow.AddHours(-2);
            await db.SaveChangesAsync();

            var liste = await AAfficher(db, SubA);
            Assert.Equal(["Première", "Seconde"], liste.Select(l => l.GetProperty("titre").GetString()));
        }

        [Fact]
        public async Task B9_Variables_PrenomParent_EtPrenomEnfant()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            await Envoyer(db, await Modele(db), "parent", 1, [11, 12]);

            Assert.Equal("Bonjour Alice, Léa et Tom a du nouveau.", (await AAfficher(db, SubA))[0].GetProperty("texte").GetString());
            Assert.Equal("Bonjour Alice, Tom a du nouveau.", (await AAfficher(db, SubA, 12))[0].GetProperty("texte").GetString());
            Assert.Equal("votre enfant", PopupsRegles.Remplir("{{prenomEnfant}}", "A", []));
        }

        // ------------------------------------------------------------------ B6 vue

        [Fact]
        public async Task B6_Vue_UneSeuleFois_EtSeulementLaSienne()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            await Envoyer(db, await Modele(db), "parent", 1, [11]);
            var idParent = (await AAfficher(db, SubA))[0].GetProperty("Id").GetInt32();
            var idEnfant = (await AAfficher(db, SubA, 11))[0].GetProperty("Id").GetInt32();

            // l'autre parent, ou l'enfant sur la ligne du parent : 404, rien n'est noté
            Assert.Equal(404, Statut(await Utilisateur(db, SubB).MarquerVue(idParent, default)));
            Assert.Equal(404, Statut(await Utilisateur(db, SubA, 11).MarquerVue(idParent, default)));
            Assert.Null(db.PopupDestinataires.Single(d => d.Id == idParent).VueLe);

            Assert.Equal(204, Statut(await Utilisateur(db, SubA).MarquerVue(idParent, default)));
            Assert.Empty(await AAfficher(db, SubA));
            Assert.Single(await AAfficher(db, SubA, 11)); // l'enfant, lui, ne l'a pas encore vue
            Assert.NotNull(db.PopupDestinataires.Single(d => d.Id == idParent).VueLe);
            Assert.Null(db.PopupDestinataires.Single(d => d.Id == idEnfant).VueLe);
        }

        // ------------------------------------------------------------------ B7 fin / retrait

        [Fact]
        public async Task B7_DateDeFinPassee_OuRetiree_PlusAffichee()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            var e1 = await Envoyer(db, await Modele(db, titre: "Fin"), "parent", 1, finLe: DateTime.UtcNow.AddDays(1));
            var e2 = await Envoyer(db, await Modele(db, titre: "Retrait"), "parent", 1);
            Assert.Equal(2, (await AAfficher(db, SubA)).Count);

            db.PopupEnvois.Single(e => e.Id == e1).FinLe = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
            Assert.Equal(204, Statut(await Admin(db).Retirer(e2, default)));

            Assert.Empty(await AAfficher(db, SubA));
            var envois = Json(await Admin(db).ListerEnvois(default)).EnumerateArray().ToList();
            Assert.Contains(envois, x => x.GetProperty("Id").GetInt32() == e1 && x.GetProperty("statut").GetString() == "terminee");
            Assert.Contains(envois, x => x.GetProperty("Id").GetInt32() == e2 && x.GetProperty("statut").GetString() == "retiree");
        }

        // ------------------------------------------------------------------ B8 vue parent admin

        [Fact]
        public async Task B8_VueParentAdmin_RienAAfficher_RienDeNote()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            await Envoyer(db, await Modele(db), "parent", 1);
            var id = db.PopupDestinataires.Single(d => d.EleveId == null).Id;

            Assert.Empty(await AAfficher(db, SubA, vueAdmin: true));
            Assert.Equal(204, Statut(await Utilisateur(db, SubA, vueAdmin: true).MarquerVue(id, default)));
            Assert.Null(db.PopupDestinataires.Single(d => d.Id == id).VueLe);
            Assert.Single(await AAfficher(db, SubA)); // le vrai parent la verra
        }

        // ------------------------------------------------------------------ B10 droits

        [Fact]
        public async Task B10_DroitPopups_ExigePourUnAdminSimple()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            Assert.Contains("popups", OngletsAdmin.Toutes);
            Assert.Equal(403, Statut(await Admin(db, superAdmin: false, onglets: ["mails"]).ListerModeles(default)));
            Assert.Equal(403, Statut(await Admin(db, superAdmin: false, onglets: ["mails"]).Envoyer(new(1, "tous", null, null, null), default)));
            Assert.Equal(200, Statut(await Admin(db, superAdmin: false, onglets: ["popups"]).ListerModeles(default)));
        }

        // ------------------------------------------------------------------ B11 / B12 suivi et copie

        [Fact]
        public async Task B11_Suivi_VueOuPasEncore_EtB12_EnvoiFigeMalgreModeleModifie()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            await Peupler(db);
            var m = await Modele(db, titre: "Avant");
            var e = await Envoyer(db, m, "parent", 1, [11, 12]);
            var idParent = (await AAfficher(db, SubA))[0].GetProperty("Id").GetInt32();
            await Utilisateur(db, SubA).MarquerVue(idParent, default);

            var ligne = Json(await Admin(db).ListerEnvois(default)).EnumerateArray().Single();
            Assert.Equal(3, ligne.GetProperty("total").GetInt32());
            Assert.Equal(1, ligne.GetProperty("vues").GetInt32());
            Assert.Equal("Alice Test", ligne.GetProperty("parent").GetString());

            var detail = Json(await Admin(db).DetailEnvoi(e, default));
            var dest = detail.GetProperty("destinataires").EnumerateArray().ToList();
            Assert.Equal(3, dest.Count);
            Assert.Equal(1, dest.Count(d => d.GetProperty("vueLe").ValueKind != JsonValueKind.Null));
            Assert.Contains(dest, d => d.GetProperty("enfant").GetString() == "Tom");

            // B12 : le modèle retouché puis supprimé ne change pas ce qui est parti
            await Admin(db).ModifierModele(m, new("M", "Après", "autre", null, null), default);
            await Admin(db).SupprimerModele(m, default);
            Assert.Equal("Avant", (await AAfficher(db, SubA, 11))[0].GetProperty("titre").GetString());
        }

        // ------------------------------------------------------------------ B13 « Chercher un parent » (Min's 6763)

        private static async Task<List<string?>> Mails(PopupsAdminController c, string? q) =>
            Json(await c.ChercherParents(q, default)).EnumerateArray()
                .Select(e => e.GetProperty("mail").GetString()).ToList();

        [Fact]
        public async Task B13_ChercherParent_MailNomPrenom_SansMajusculesNiAccents_Max10_LectureSeule()
        {
            await using var db = ContexteEnMemoire.Fabrique()();
            db.Parents.AddRange(
                new Dal.Entities.Parent { Id = 1, IdentityUserId = "a", Prenom = "Élodie", Nom = "Rayan", Mail = "elo@exemple.invalid" },
                new Dal.Entities.Parent { Id = 2, IdentityUserId = "b", Prenom = "Bruno", Nom = "Essai", Mail = "Raymond.b@exemple.invalid" },
                new Dal.Entities.Parent { Id = 3, IdentityUserId = "c", Prenom = "Chloé", Nom = "Test", Mail = "chloe@exemple.invalid" });
            for (var i = 10; i < 25; i++)
                db.Parents.Add(new Dal.Entities.Parent { Id = i, IdentityUserId = $"s{i}", Prenom = "P", Nom = "N", Mail = $"serie{i}@exemple.invalid" });
            await db.SaveChangesAsync();
            var c = Admin(db);

            // mail (début), nom (milieu) : le mail qui COMMENCE par le terme d'abord
            Assert.Equal(["Raymond.b@exemple.invalid", "elo@exemple.invalid"], await Mails(c, "RAY"));
            // accents et majuscules ignorés, dans les deux sens
            Assert.Equal(["elo@exemple.invalid"], await Mails(c, "elodie"));
            Assert.Equal(["chloe@exemple.invalid"], await Mails(c, "CHLOÉ"));
            // « prénom nom » et « nom prénom »
            Assert.Equal(["elo@exemple.invalid"], await Mails(c, "élodie ray"));
            Assert.Equal(["elo@exemple.invalid"], await Mails(c, "rayan elo"));
            // aucun résultat ; moins de 2 caractères = rien ; au plus 10
            Assert.Empty(await Mails(c, "zzz"));
            Assert.Empty(await Mails(c, " r "));
            Assert.Empty(await Mails(c, null));
            Assert.Equal(10, (await Mails(c, "serie")).Count);
            // les champs rendus : id, prénom, nom, mail — rien d'autre
            var ligne = Json(await c.ChercherParents("chloe", default)).EnumerateArray().Single();
            Assert.Equal(["id", "prenom", "nom", "mail"], ligne.EnumerateObject().Select(p => p.Name).ToArray());
            Assert.Equal(3, ligne.GetProperty("id").GetInt32());

            // droit `popups` exigé ; lecture seule
            Assert.Equal(403, Statut(await Admin(db, superAdmin: false, onglets: ["mails"]).ChercherParents("ray", default)));
            Assert.Equal(200, Statut(await Admin(db, superAdmin: false, onglets: ["popups"]).ChercherParents("ray", default)));
            Assert.False(db.ChangeTracker.HasChanges());
            Assert.Equal("Élodie", db.Parents.Single(p => p.Id == 1).Prenom);
        }
    }
}
