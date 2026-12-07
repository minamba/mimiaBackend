using System.Security.Claims;
using System.Text.Json;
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

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// RÉSEAUX SOCIAUX lot 3 (07/12/2026) : calendrier des publications (droits, clé du collecteur, ajout / modification /
    /// publié, import du CSV SANS les remplaçants) + les 2 remarques d'Omar sur les pastilles. Base en mémoire.
    /// </summary>
    public class CalendrierPublicationsTests
    {
        private const string Cle = "cle-de-test-reseaux";

        private static ReseauxController Controleur(SchoolWebAppDatabaseContext db, string? cleRecue = null, bool superAdmin = true, string[]? onglets = null)
        {
            var admin = new Mock<IAdminRepository>();
            admin.Setup(a => a.GetOngletsAdminParMailAsync(It.IsAny<string?>())).ReturnsAsync(onglets ?? []);
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection([new KeyValuePair<string, string?>(ReseauxController.CleConfiguration, Cle)]).Build();
            var c = new ReseauxController(db, admin.Object, new Mock<ICurrentUserAccessor>().Object, config, NullLogger<ReseauxController>.Instance);
            var http = new DefaultHttpContext();
            if (cleRecue is not null) http.Request.Headers[ReseauxController.EnTeteCle] = cleRecue;
            var claims = new List<Claim> { new(ClaimTypes.Name, "admin@exemple.invalid") };
            if (superAdmin) claims.Add(new Claim(ClaimTypes.Role, "SuperAdmin"));
            http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
            c.ControllerContext = new ControllerContext { HttpContext = http };
            return c;
        }

        private static int Statut(IActionResult r) => r switch { ObjectResult o => o.StatusCode ?? 200, StatusCodeResult s => s.StatusCode, _ => -1 };

        private static JsonElement Json(IActionResult r) => JsonSerializer.SerializeToElement(((ObjectResult)r).Value);

        // Le format du calendrier existant (livraisons/2026-12-07_calendrier-instagram/calendrier.csv) : en-têtes souples.
        private const string Csv =
            "id;date;heure;format;titre;statut;legende\n" +
            "IG-01;2026-12-08;18:00;Reel;La dictée sans larmes;prévu;\"Texte ; avec point-virgule\"\n" +
            "IG-02;09/12/2026;12h30;Carrousel;3 astuces maths;prêt;\n" +
            "IG-R1;10/12/2026;18:00;Post;Publication de secours;remplaçant;\n" +
            "IG-03;11/12;;Story;Coulisses;idée;\n";

        [Fact]
        public void Statuts_RemplacantEcarte_LesAutresTraduits()
        {
            Assert.Null(CalendrierPublications.Statut("remplaçant"));
            Assert.Null(CalendrierPublications.Statut("Remplacant"));
            Assert.Equal("idee", CalendrierPublications.Statut("Idée"));
            Assert.Equal("pret", CalendrierPublications.Statut("prêt"));
            Assert.Equal("publie", CalendrierPublications.Statut("Publié"));
            Assert.Equal("annule", CalendrierPublications.Statut("annulé"));
            Assert.Equal("prevu", CalendrierPublications.Statut(""));
        }

        [Fact]
        public async Task Import_Csv_SansLeRemplacant_EtIdempotent()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var r = await Controleur(db).ImporterCalendrier(new EntreeImport { Csv = Csv }, default);
                Assert.Equal(200, Statut(r));
                var res = (ResultatImport)((ObjectResult)r).Value!;
                Assert.Equal(3, res.Ajoutees);
                Assert.Equal(1, res.Ignorees);
            }
            await using (var db = nouveau())
            {
                Assert.DoesNotContain(db.PublicationsPrevues, p => p.Code == "IG-R1");
                var ig1 = db.PublicationsPrevues.Single(p => p.Code == "IG-01");
                Assert.Equal(new DateTime(2026, 12, 8, 18, 0, 0), ig1.PrevuLe);
                Assert.Equal("reel", ig1.Format);
                Assert.Equal("prevu", ig1.Statut);
                Assert.Equal("Texte ; avec point-virgule", ig1.Legende);
                Assert.Null(ig1.Notes);
                var ig2 = db.PublicationsPrevues.Single(p => p.Code == "IG-02");
                Assert.Equal(new DateTime(2026, 12, 9, 12, 30, 0), ig2.PrevuLe);
                Assert.Equal("carrousel", ig2.Format);
                Assert.Equal("pret", ig2.Statut);
                Assert.Equal("idee", db.PublicationsPrevues.Single(p => p.Code == "IG-03").Statut);
            }
            await using (var db = nouveau())
            {
                var res = (ResultatImport)((ObjectResult)await Controleur(db).ImporterCalendrier(new EntreeImport { Csv = Csv }, default)).Value!;
                Assert.Equal(0, res.Ajoutees);
                Assert.Equal(3, res.MisesAJour);
            }
            await using (var db = nouveau()) Assert.Equal(3, db.PublicationsPrevues.Count());
        }

        [Fact]
        public async Task Droits_SansDroitReseaux_403_EtCleNOuvrePasLEcran()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            Assert.Equal(403, Statut(await Controleur(db, superAdmin: false, onglets: ["mails"]).Calendrier(null, null, default)));
            Assert.Equal(403, Statut(await Controleur(db, cleRecue: Cle, superAdmin: false).AjouterPublication(
                new EntreePublication { Titre = "x", PrevuLe = DateTime.Now }, default)));
            Assert.Equal(200, Statut(await Controleur(db, superAdmin: false, onglets: ["reseaux"]).Calendrier(null, null, default)));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("mauvaise")]
        public async Task Collecteur_MauvaiseCle_401_RienEcrit(string? cle)
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using var db = nouveau();
            var c = Controleur(db, cleRecue: cle, superAdmin: false);
            Assert.Equal(401, Statut(await c.CollecteurPublication(new EntreePublication { Code = "IG-9", Titre = "t", PrevuLe = DateTime.Now }, default)));
            Assert.Equal(401, Statut(await c.CollecteurPublie(new EntreePublie { Code = "IG-9", Lien = "https://instagram.com/p/x" }, default)));
            Assert.Equal(401, Statut(await c.CollecteurImport(new EntreeImport { Csv = Csv }, default)));
            Assert.Empty(db.PublicationsPrevues);
        }

        [Fact]
        public async Task Collecteur_Ajoute_MetAJour_PuisPublie()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var c = Controleur(db, cleRecue: Cle, superAdmin: false);
                Assert.Equal(201, Statut(await c.CollecteurPublication(new EntreePublication { Code = "IG-05", Titre = "Avant", PrevuLe = new DateTime(2026, 12, 12, 18, 0, 0), Format = "reel" }, default)));
                Assert.Equal(200, Statut(await c.CollecteurPublication(new EntreePublication { Code = "IG-05", Titre = "Après" }, default)));
                Assert.Equal(400, Statut(await c.CollecteurPublie(new EntreePublie { Code = "IG-05", Lien = "javascript:alert(1)" }, default)));
                Assert.Equal(404, Statut(await c.CollecteurPublie(new EntreePublie { Code = "IG-99", Lien = "https://www.instagram.com/p/abc/" }, default)));
                var r = await c.CollecteurPublie(new EntreePublie { Code = "IG-05", Lien = "https://www.instagram.com/p/abc/", IdExterne = "17900000000000001" }, default);
                Assert.Equal(200, Statut(r));
            }
            await using (var db = nouveau())
            {
                var p = db.PublicationsPrevues.Single();
                Assert.Equal("Après", p.Titre);
                Assert.Equal("reel", p.Format);
                Assert.Equal("publie", p.Statut);
                Assert.Equal("https://www.instagram.com/p/abc/", p.Lien);
                Assert.Equal("17900000000000001", p.IdExterne);
                Assert.NotNull(p.PublieLe);
            }
        }

        [Fact]
        public async Task Ecran_Ajout_Modification_Statut_EtPeriode()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var c = Controleur(db);
                Assert.Equal(400, Statut(await c.AjouterPublication(new EntreePublication { PrevuLe = DateTime.Now }, default)));               // sans titre
                Assert.Equal(400, Statut(await c.AjouterPublication(new EntreePublication { Titre = "t", PrevuLe = DateTime.Now, Statut = "x" }, default)));
                var r = await c.AjouterPublication(new EntreePublication { Titre = "Décembre", PrevuLe = new DateTime(2026, 12, 31, 23, 30, 0) }, default);
                Assert.Equal(201, Statut(r));
                await c.AjouterPublication(new EntreePublication { Titre = "Janvier", PrevuLe = new DateTime(2027, 1, 1, 0, 15, 0) }, default);
                var id = Json(r).GetProperty("Id").GetInt32();
                Assert.Equal(200, Statut(await c.ModifierPublication(id, new EntreePublication { Statut = "annule" }, default)));
                Assert.Equal(400, Statut(await c.ModifierPublication(id, new EntreePublication { Titre = " " }, default)));
                Assert.Equal(404, Statut(await c.ModifierPublication(999, new EntreePublication { Statut = "pret" }, default)));
            }
            await using (var db = nouveau())
            {
                var dec = Json(await Controleur(db).Calendrier(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), default)).GetProperty("publications");
                Assert.Equal(1, dec.GetArrayLength());
                Assert.Equal("annule", dec[0].GetProperty("Statut").GetString());
                Assert.Equal("2026-12-31T23:30", dec[0].GetProperty("prevuLe").GetString());
            }
        }

        // ---------------------------------------------------------------- corrections Omar (v2, 07/12/2026)

        private static string VraiCsv() =>
            System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "CalendrierReseaux", "calendrier-reseaux-lot3.csv")));

        [Fact]
        public async Task Import_VraiCalendrier_26Importees_IGR1Ecartee()
        {
            var csv = VraiCsv();
            Assert.StartsWith("\uFEFFid,reseau,date", csv);   // BOM gardé (octets bruts) + vrais en-têtes
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var res = (ResultatImport)((ObjectResult)await Controleur(db).ImporterCalendrier(new EntreeImport { Csv = csv }, default)).Value!;
                Assert.Equal(26, res.Ajoutees);
                Assert.Equal(1, res.Ignorees);
                Assert.Single(res.Remarques, r => r.Contains("IG-R1") && r.Contains("remplaçant"));
            }
            await using (var db = nouveau())
            {
                var toutes = db.PublicationsPrevues.ToList();
                Assert.Equal(26, toutes.Count);
                Assert.DoesNotContain(toutes, p => p.Code == "IG-R1");
                Assert.All(toutes, p => Assert.False(string.IsNullOrWhiteSpace(p.Titre)));
                // Aucun chemin de fichier dans les notes (legende_fichier, source, repli_fichier ne sont pas repris).
                Assert.All(toutes, p => Assert.DoesNotContain("livraisons/", p.Notes ?? ""));
                Assert.All(toutes, p => Assert.Contains("Objectif : ", p.Notes));

                var ig01 = toutes.Single(p => p.Code == "IG-01");   // accroche_legende remplie
                Assert.Equal("Il apprend ses dates par cœur… et tout s'efface au contrôle ?", ig01.Titre);
                Assert.Equal(ig01.Titre, ig01.Legende);
                Assert.Equal("livraisons/2026-12-07_calendrier-instagram/a-produire/reel_fil-rouge_accroche.mp4", ig01.LienVisuel);
                Assert.StartsWith("Condition : Planche 1re image", ig01.Notes);
                Assert.Equal(new DateTime(2026, 12, 8, 12, 30, 0), ig01.PrevuLe);
                Assert.Equal("reel", ig01.Format);
                Assert.Equal("prevu", ig01.Statut);

                var ig02 = toutes.Single(p => p.Code == "IG-02");   // accroche_legende vide → accroche_1re_image
                Assert.Equal("Il apprend ses dates par cœur… et tout s'efface au contrôle ?", ig02.Titre);
                Assert.Null(ig02.Legende);
                Assert.Equal("story", ig02.Format);

                var ig03 = toutes.Single(p => p.Code == "IG-03");   // les deux accroches vides → objectif
                Assert.StartsWith("Rappel de l'offre", ig03.Titre);

                var ig22 = toutes.Single(p => p.Code == "IG-22");   // accroche_1re_image « (accroche déjà dans la vidéo) » → objectif
                Assert.DoesNotContain("(", ig22.Titre[..1]);
                Assert.StartsWith("Renvoyer vers le Ree", ig22.Titre);
            }
        }

        [Fact]
        public void Import_TitreDeRepli_AucuneEtParenthese_EtFormatId()
        {
            const string csv =
                "\uFEFFid,date,type,accroche_1re_image,objectif,accroche_legende,legende_fichier,contenu,condition,statut\n" +
                "A-1,2026-12-08,reel,aucune à ajouter : déjà à l'écran,,,l/x.txt,,,prévu\n" +
                "A-2,2026-12-09,story,(accroche déjà dans la vidéo),,,,,,prévu\n" +
                "A-3,2026-12-10,photo,,,,,,,idée\n" +
                "A-4,2026-12-11,reel,,,,,,,publié\n";
            var remarques = new List<string>();
            var l = CalendrierPublications.LireCsv(csv, 2026, out var ignorees, remarques);
            Assert.Equal(0, ignorees);
            Assert.Equal(["Reel A-1", "Story A-2", "Photo A-3", "Reel A-4"], l.Select(x => x.Entree.Titre));
            Assert.All(l, x => Assert.Null(x.Entree.Notes));
            Assert.All(l, x => Assert.Null(x.Entree.Legende));   // legende_fichier (un chemin) n'est PAS la légende
            Assert.Equal("pret", l[3].Entree.Statut);           // « publié » sans lien → prêt (cas figé 16)
            Assert.Contains(remarques, r => r.Contains("A-4") && r.Contains("sans lien"));
        }

        [Fact]
        public async Task CasFige16_PublieExigeUnLien_AjoutEtModification()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            await using (var db = nouveau())
            {
                var c = Controleur(db);
                var sansLien = await c.AjouterPublication(new EntreePublication { Titre = "t", PrevuLe = new DateTime(2026, 12, 8, 12, 0, 0), Statut = "publie" }, default);
                Assert.Equal(400, Statut(sansLien));
                Assert.Equal(CalendrierPublications.MessagePublieSansLien, Json(sansLien).GetProperty("message").GetString());
                Assert.Equal(400, Statut(await c.AjouterPublication(new EntreePublication { Titre = "t", PrevuLe = new DateTime(2026, 12, 8, 12, 0, 0), Statut = "publie", Lien = "  " }, default)));
                Assert.Empty(db.PublicationsPrevues);

                var id = Json(await c.AjouterPublication(new EntreePublication { Titre = "t", PrevuLe = new DateTime(2026, 12, 8, 12, 0, 0) }, default)).GetProperty("Id").GetInt32();
                Assert.Equal(400, Statut(await c.ModifierPublication(id, new EntreePublication { Statut = "publie" }, default)));
                Assert.Equal(200, Statut(await c.ModifierPublication(id, new EntreePublication { Statut = "publie", Lien = "https://www.instagram.com/p/abc/" }, default)));
                // Déjà publiée : effacer le lien est refusé, changer un autre champ reste possible.
                Assert.Equal(400, Statut(await c.ModifierPublication(id, new EntreePublication { Lien = "" }, default)));
                Assert.Equal(200, Statut(await c.ModifierPublication(id, new EntreePublication { Titre = "t2" }, default)));
                // Repasser en « prêt » sans lien : permis.
                Assert.Equal(200, Statut(await c.ModifierPublication(id, new EntreePublication { Statut = "pret", Lien = "" }, default)));

                // Collecteur du VPS : même règle.
                var vps = Controleur(db, cleRecue: Cle, superAdmin: false);
                Assert.Equal(400, Statut(await vps.CollecteurPublication(new EntreePublication { Code = "IG-77", Titre = "t", PrevuLe = new DateTime(2026, 12, 9, 12, 0, 0), Statut = "publie" }, default)));
            }
        }

        [Fact]
        public async Task Fiche_Legende_LienVisuel_Responsable_EnregistresEtRendus()
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            int id;
            await using (var db = nouveau())
            {
                var c = Controleur(db);
                var r = await c.AjouterPublication(new EntreePublication
                {
                    Titre = "t", PrevuLe = new DateTime(2026, 12, 8, 12, 0, 0),
                    Legende = "Ma légende", LienVisuel = "livraisons/x/y.mp4", Responsable = "Slimane",
                }, default);
                Assert.Equal(201, Statut(r));
                id = Json(r).GetProperty("Id").GetInt32();
                Assert.Equal(200, Statut(await c.ModifierPublication(id, new EntreePublication { Responsable = "Zakariya" }, default)));
                Assert.Equal(400, Statut(await c.ModifierPublication(id, new EntreePublication { Responsable = new string('x', 101) }, default)));
            }
            await using (var db = nouveau())
            {
                var p = Json(await Controleur(db).Calendrier(null, null, default)).GetProperty("publications")[0];
                Assert.Equal("Ma légende", p.GetProperty("Legende").GetString());
                Assert.Equal("livraisons/x/y.mp4", p.GetProperty("LienVisuel").GetString());
                Assert.Equal("Zakariya", p.GetProperty("Responsable").GetString());
            }
        }

        // ---------------------------------------------------------------- les 2 remarques d'Omar (lot 2)

        [Fact]
        public void Omar_JeuA_PlusDe8EurosParEssaiAvant16Euros_MessageCoherent()
        {
            var p = SeuilsOthman.Juger(new PubAJuger("ACTIVE", "CBO", 15.99m, 5000, 100, 1, 0, 5m), true);
            Assert.Equal("jaune", p.Code);
            Assert.DoesNotContain("entre 4 et 8", p.Raison);
            Assert.Contains("15,99 € par essai (> 8 €)", p.Raison);
            Assert.Contains("16 €", p.Raison);
            var q = SeuilsOthman.Juger(new PubAJuger("ACTIVE", "CBO", 20m, 5000, 100, 4, 0, 5m), true);
            Assert.Contains("5,00 € par essai (entre 4 et 8 €)", q.Raison);
        }

        [Fact]
        public void Omar_CtrAuFormatFrancais()
        {
            var ancienne = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture; // comme le serveur
                var p = SeuilsOthman.Juger(new PubAJuger("ACTIVE", "CBO", 10m, 1000, 10, 0, 0, 5m), false);
                Assert.Contains("CTR lien 1,00 %", p.Raison);
                Assert.DoesNotContain("1.00", p.Raison);
            }
            finally { Thread.CurrentThread.CurrentCulture = ancienne; }
        }
    }
}
