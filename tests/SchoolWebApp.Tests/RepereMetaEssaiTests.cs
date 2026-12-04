using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services.Publicite;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// AUCUN STARTTRIAL CHEZ META (04/12/2026) : deux causes côté serveur.
    /// 1. À la première connexion, le repère publicitaire et l'espace parent partent en même temps ; les deux créent la fiche,
    ///    l'index unique en refuse une → erreur 500, repère perdu (le front ne l'envoie qu'une fois).
    /// 2. L'essai s'ouvre avec la fiche (ParentService), souvent AVANT l'arrivée du repère, et ce chemin ne prévenait pas Meta.
    /// </summary>
    public class RepereMetaEssaiTests : BaseDeTest
    {
        private const string Fbp = "fb.1.1796092107402.932240978936900168";

        // ------------------------------------------------------------------ 1. la course à la création de la fiche

        [Fact]
        public async Task Deux_creations_simultanees_donnent_une_seule_fiche_et_aucune_erreur()
        {
            var identifiant = $"test-course-{Guid.NewGuid():N}";
            await using var c1 = NouveauContexte();
            await using var c2 = NouveauContexte();
            var r1 = new ParentRepository(c1);
            var r2 = new ParentRepository(c2);

            // Les deux requêtes ont lu « pas de fiche » ; elles écrivent en même temps.
            var resultats = await Task.WhenAll(
                r1.AjouterSiAbsentAsync(new Parent { IdentityUserId = identifiant, DateCreation = DateTime.UtcNow }),
                r2.AjouterSiAbsentAsync(new Parent { IdentityUserId = identifiant, DateCreation = DateTime.UtcNow }));

            try
            {
                Assert.Single(resultats, r => r.Cree);
                Assert.Equal(resultats[0].Parent.Id, resultats[1].Parent.Id);
                Assert.Equal(1, await Contexte.Parents.CountAsync(p => p.IdentityUserId == identifiant));

                // Le contexte perdant reste utilisable : la suite de SA requête (ex. enregistrer le repère) peut sauvegarder
                // sans retenter l'insertion refusée. (La base de test locale n'a pas la table du repère : on écrit la fiche.)
                var perdant = resultats[0].Cree ? c2 : c1;
                Assert.NotNull(await new ParentRepository(perdant).UpdateParentAsync(new Parent { Id = resultats[0].Parent.Id, Prenom = "Relu" }));
                await using var lecture = NouveauContexte();
                Assert.Equal("Relu", (await lecture.Parents.SingleAsync(p => p.IdentityUserId == identifiant)).Prenom);
            }
            finally
            {
                await using var nettoyage = NouveauContexte();
                await nettoyage.Parents.Where(p => p.IdentityUserId == identifiant).ExecuteDeleteAsync();
            }
        }

        [Fact]
        public async Task La_fiche_deja_creee_par_une_autre_requete_est_relue_sans_rouvrir_d_essai()
        {
            var identifiant = $"test-course-{Guid.NewGuid():N}";
            await using var c1 = NouveauContexte();
            await using var c2 = NouveauContexte();
            try
            {
                var (gagnante, cree1) = await new ParentRepository(c1).AjouterSiAbsentAsync(new Parent { IdentityUserId = identifiant });
                var (relue, cree2) = await new ParentRepository(c2).AjouterSiAbsentAsync(new Parent { IdentityUserId = identifiant });

                Assert.True(cree1);
                Assert.False(cree2);
                Assert.Equal(gagnante.Id, relue.Id);
            }
            finally
            {
                await using var nettoyage = NouveauContexte();
                await nettoyage.Parents.Where(p => p.IdentityUserId == identifiant).ExecuteDeleteAsync();
            }
        }

        [Fact]
        public async Task Le_perdant_detache_tout_ce_que_sa_sauvegarde_ratee_devait_inserer()
        {
            // Contrôle d'Ismail (04/12/2026) : pas seulement la fiche. Tout ce qui partait dans la même sauvegarde est
            // retiré du contexte, sinon la suite de la requête le réinsérerait (fuite, ou 2e essai).
            var identifiant = $"test-course-{Guid.NewGuid():N}";
            var accroche = $"test-course-{Guid.NewGuid():N}";
            await using var c1 = NouveauContexte();
            await using var c2 = NouveauContexte();
            try
            {
                await new ParentRepository(c1).AjouterSiAbsentAsync(new Parent { IdentityUserId = identifiant });

                // Une autre entité en attente dans le contexte perdant, partie dans la même sauvegarde ratée.
                c2.Parents.Add(new SchoolWebApp.Dal.Entities.Parent { IdentityUserId = accroche, DateCreation = DateTime.UtcNow });
                var (_, cree) = await new ParentRepository(c2).AjouterSiAbsentAsync(new Parent { IdentityUserId = identifiant });

                Assert.False(cree);
                Assert.Empty(c2.ChangeTracker.Entries().Where(e => e.State == EntityState.Added));
                Assert.Equal(0, await c2.SaveChangesAsync());
                await using var lecture = NouveauContexte();
                Assert.Equal(1, await lecture.Parents.CountAsync(p => p.IdentityUserId == identifiant));
                Assert.Equal(0, await lecture.Parents.CountAsync(p => p.IdentityUserId == accroche));
            }
            finally
            {
                await using var nettoyage = NouveauContexte();
                await nettoyage.Parents.Where(p => p.IdentityUserId == identifiant || p.IdentityUserId == accroche).ExecuteDeleteAsync();
            }
        }

        // ------------------------------------------------------------------ 2. le repère qui arrive après l'essai

        private static (RepereMetaController Controleur, Mock<IConversionsMetaService> Conversions, Mock<IAbonnementRepository> Abonnements)
            Controleur(EtatQuota? etat, Mock<IRepereMetaRepository>? reperes = null, params (string Type, string Valeur)[] claims)
        {
            reperes ??= new Mock<IRepereMetaRepository>();
            var resolver = new Mock<IChatContexteResolver>();
            resolver.Setup(r => r.ResoudreParentAsync()).ReturnsAsync(new Parent { Id = 4242, IdentityUserId = "x" });
            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.GetEtatQuotaAsync(4242, It.IsAny<CancellationToken>())).ReturnsAsync(etat);
            var conversions = new Mock<IConversionsMetaService>();
            var controleur = new RepereMetaController(reperes.Object, resolver.Object, NullLogger<RepereMetaController>.Instance)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
                    {
                        User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                            claims.Select(c => new System.Security.Claims.Claim(c.Type, c.Valeur)), "jeton")),
                    },
                },
            };
            return (controleur, conversions, abonnements);
        }

        private static RepereMetaController.RepereRequest Requete() => new(Fbp, null, "Mozilla/5.0 test");

        [Fact]
        public async Task Essai_ouvert_il_y_a_deux_minutes_le_repere_declenche_le_StartTrial()
        {
            var (c, conversions, abonnements) = Controleur(new EtatQuota { EstEssai = true, PeriodeDebut = DateTime.UtcNow.AddMinutes(-2) });

            var ok = Assert.IsType<OkObjectResult>(await c.Enregistrer(Requete(), abonnements.Object, conversions.Object, default));
            Assert.Contains("essai-4242", System.Text.Json.JsonSerializer.Serialize(ok.Value));
            conversions.Verify(s => s.EssaiOuvertAsync(4242, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Essai_ancien_ou_abonnement_paye_aucun_StartTrial()
        {
            foreach (var etat in new EtatQuota?[]
            {
                new() { EstEssai = true, PeriodeDebut = DateTime.UtcNow.AddDays(-3) },
                new() { EstEssai = false, PeriodeDebut = DateTime.UtcNow.AddMinutes(-1) },
                null,
            })
            {
                var (c, conversions, abonnements) = Controleur(etat);
                Assert.IsType<NoContentResult>(await c.Enregistrer(Requete(), abonnements.Object, conversions.Object, default));
                conversions.Verify(s => s.EssaiOuvertAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            }
        }

        [Fact]
        public async Task Etat_illisible_le_repere_reste_enregistre_sans_erreur()
        {
            var (c, conversions, abonnements) = Controleur(null);
            abonnements.Setup(a => a.GetEtatQuotaAsync(4242, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("base"));

            Assert.IsType<NoContentResult>(await c.Enregistrer(Requete(), abonnements.Object, conversions.Object, default));
            conversions.Verify(s => s.EssaiOuvertAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // ------------------------------------------------------------------ 3. confirmation dans un AUTRE navigateur (04/12/2026, 14h)

        private const string FbpInscription = "fb.1.1796092100000.111111111111111111";
        private const string FbcInscription = "fb.1.1796092100000.IwAR_pub-123";

        private static readonly (string, string)[] ClaimsInscription =
        {
            (ConversionsMeta.ClaimFbp, FbpInscription),
            (ConversionsMeta.ClaimFbc, FbcInscription),
            (ConversionsMeta.ClaimNavigateur, "Mozilla/5.0 (iPhone) FBAN/FBIOS"),
        };

        [Fact]
        public async Task Sans_repere_du_navigateur_le_repere_releve_a_l_inscription_sert_et_declenche_le_StartTrial()
        {
            var reperes = new Mock<IRepereMetaRepository>();
            var (c, conversions, abonnements) = Controleur(
                new EtatQuota { EstEssai = true, PeriodeDebut = DateTime.UtcNow.AddMinutes(-1) }, reperes, ClaimsInscription);

            var ok = Assert.IsType<OkObjectResult>(await c.Enregistrer(new(null, null, null), abonnements.Object, conversions.Object, default));
            Assert.Contains("essai-4242", System.Text.Json.JsonSerializer.Serialize(ok.Value));
            reperes.Verify(r => r.EnregistrerAsync(4242, FbpInscription, FbcInscription, "Mozilla/5.0 (iPhone) FBAN/FBIOS", It.IsAny<CancellationToken>()), Times.Once);
            conversions.Verify(s => s.EssaiOuvertAsync(4242, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Le_repere_du_navigateur_passe_avant_celui_de_l_inscription()
        {
            var reperes = new Mock<IRepereMetaRepository>();
            var (c, conversions, abonnements) = Controleur(null, reperes, ClaimsInscription);

            Assert.IsType<NoContentResult>(await c.Enregistrer(Requete(), abonnements.Object, conversions.Object, default));
            // Le _fbp et le navigateur sont ceux du navigateur ; il n'a pas de _fbc → celui de l'inscription (voir plus bas).
            reperes.Verify(r => r.EnregistrerAsync(4242, Fbp, FbcInscription, "Mozilla/5.0 test", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Navigateur_avec_fbp_sans_fbc_le_fbc_de_l_inscription_est_repris_sinon_le_sien_gagne()
        {
            // Retour d'Ismail (04/12/2026) : sans cela, le clic de la pub (fbc) est perdu dès que le 2e navigateur a son _fbp.
            var reperes = new Mock<IRepereMetaRepository>();
            var (c, conversions, abonnements) = Controleur(null, reperes, ClaimsInscription);
            await c.Enregistrer(Requete(), abonnements.Object, conversions.Object, default);
            reperes.Verify(r => r.EnregistrerAsync(4242, Fbp, FbcInscription, "Mozilla/5.0 test", It.IsAny<CancellationToken>()), Times.Once);

            // Le navigateur a son propre _fbc : il passe avant celui du jeton.
            const string FbcNavigateur = "fb.1.1796092107402.IwAR_nav-456";
            var reperes2 = new Mock<IRepereMetaRepository>();
            var (c2, conv2, abo2) = Controleur(null, reperes2, ClaimsInscription);
            await c2.Enregistrer(new(Fbp, FbcNavigateur, "Mozilla/5.0 test"), abo2.Object, conv2.Object, default);
            reperes2.Verify(r => r.EnregistrerAsync(4242, Fbp, FbcNavigateur, "Mozilla/5.0 test", It.IsAny<CancellationToken>()), Times.Once);

            // Pas de claims (compte d'avant la MEP) ou fbc du jeton mal formé : aucun fbc, rien d'inventé.
            foreach (var claims in new[]
            {
                Array.Empty<(string, string)>(),
                new[] { (ConversionsMeta.ClaimFbp, FbpInscription), (ConversionsMeta.ClaimFbc, "fb.1.1.<script>"), (ConversionsMeta.ClaimNavigateur, "Mozilla") },
            })
            {
                var reperes3 = new Mock<IRepereMetaRepository>();
                var (c3, conv3, abo3) = Controleur(null, reperes3, claims);
                await c3.Enregistrer(Requete(), abo3.Object, conv3.Object, default);
                reperes3.Verify(r => r.EnregistrerAsync(4242, Fbp, null, "Mozilla/5.0 test", It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        [Fact]
        public async Task Ni_navigateur_ni_inscription_ou_repere_du_jeton_mal_forme_rien_n_est_garde_ni_envoye()
        {
            foreach (var claims in new[]
            {
                Array.Empty<(string, string)>(),
                new[] { (ConversionsMeta.ClaimFbp, "fb.1.abc.<script>"), (ConversionsMeta.ClaimNavigateur, "Mozilla") },
                new[] { (ConversionsMeta.ClaimFbp, FbpInscription) }, // sans navigateur : Meta l'exige
            })
            {
                var reperes = new Mock<IRepereMetaRepository>();
                var (c, conversions, abonnements) = Controleur(
                    new EtatQuota { EstEssai = true, PeriodeDebut = DateTime.UtcNow.AddMinutes(-1) }, reperes, claims);

                Assert.IsType<NoContentResult>(await c.Enregistrer(new(null, null, null), abonnements.Object, conversions.Object, default));
                reperes.Verify(r => r.EnregistrerAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
                conversions.Verify(s => s.EssaiOuvertAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            }
        }

        [Fact]
        public void A_l_inscription_seuls_fbp_fbc_navigateur_et_la_date_sont_gardes_et_seulement_avec_un_fbp()
        {
            var maintenant = new DateTime(2026, 12, 4, 11, 7, 0, DateTimeKind.Utc);
            var claims = ConversionsMeta.ClaimsInscription(FbpInscription, FbcInscription, "Mozilla/5.0", maintenant);
            Assert.Equal(
                new[] { ConversionsMeta.ClaimFbp, ConversionsMeta.ClaimNavigateur, ConversionsMeta.ClaimReleveLe, ConversionsMeta.ClaimFbc },
                claims.Select(c => c.Key));

            Assert.Empty(ConversionsMeta.ClaimsInscription(null, FbcInscription, "Mozilla/5.0", maintenant)); // pas de oui à la publicité
            Assert.Empty(ConversionsMeta.ClaimsInscription(FbpInscription, "fb.1.1.<x>", "Mozilla/5.0", maintenant));
            Assert.Empty(ConversionsMeta.ClaimsInscription(FbpInscription, null, "  ", maintenant));
            Assert.Equal(3, ConversionsMeta.ClaimsInscription(FbpInscription, null, "Mozilla/5.0", maintenant).Count);
        }

        [Fact]
        public void Le_repere_de_l_inscription_ne_voyage_dans_les_jetons_que_7_jours()
        {
            var maintenant = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
            Assert.True(ConversionsMeta.RepereInscriptionEnCours(maintenant.AddMinutes(-3).ToString("O"), maintenant));
            Assert.True(ConversionsMeta.RepereInscriptionEnCours(maintenant.AddDays(-6).ToString("O"), maintenant));
            Assert.False(ConversionsMeta.RepereInscriptionEnCours(maintenant.AddDays(-8).ToString("O"), maintenant));
            Assert.False(ConversionsMeta.RepereInscriptionEnCours(null, maintenant));
            Assert.False(ConversionsMeta.RepereInscriptionEnCours("pas une date", maintenant));
        }
    }
}
