using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Stripe;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>Codes promo et parrainage — Camara, le 05/12/2026.</summary>
    public class CodesPromoTests
    {
        private static CodePromoInfo Code(Action<CodePromoInfo>? reglage = null)
        {
            var code = new CodePromoInfo { Id = 7, Code = "BIENVENUE10", Pourcentage = 10, Actif = true };
            reglage?.Invoke(code);
            return code;
        }

        [Fact]
        public void Le_code_se_tape_sans_casse_ni_espaces() =>
            Assert.Equal("BIENVENUE10", CodesPromoRepository.Normaliser("  bienvenue 10 "));

        [Theory]
        [InlineData("Élodie", "ELODIE")]
        [InlineData("Jean-Pierre", "JEANPIER")]
        [InlineData("", "MIMIA")]
        [InlineData("李", "MIMIA")]
        public void La_racine_du_code_de_parrainage_vient_du_prenom(string prenom, string attendu) =>
            Assert.Equal(attendu, CodesPromoRepository.RacineDuCode(prenom));

        [Fact]
        public void Un_code_valable_passe() =>
            Assert.Null(CodesPromoService.RefusPromo(Code(), 1, "SOLO", DateTime.UtcNow));

        [Fact]
        public void Un_code_expire_est_refuse() =>
            Assert.Equal("Ce code a expiré.",
                CodesPromoService.RefusPromo(Code(c => c.ExpireLe = DateTime.UtcNow.AddDays(-1)), 1, "SOLO", DateTime.UtcNow));

        [Fact]
        public void Un_code_eteint_est_refuse() =>
            Assert.Equal("Ce code n’est plus valable.",
                CodesPromoService.RefusPromo(Code(c => c.Actif = false), 1, "SOLO", DateTime.UtcNow));

        [Fact]
        public void Un_code_reserve_a_un_parent_refuse_les_autres()
        {
            var code = Code(c => { c.Portee = PorteeCodePromo.Parent; c.ParentId = 42; });
            Assert.Null(CodesPromoService.RefusPromo(code, 42, "SOLO", DateTime.UtcNow));
            Assert.Equal("Ce code n’est pas valable pour votre compte.",
                CodesPromoService.RefusPromo(code, 43, "SOLO", DateTime.UtcNow));
        }

        [Fact]
        public void Un_code_reserve_a_des_formules_refuse_les_autres()
        {
            var code = Code(c => { c.Portee = PorteeCodePromo.Formules; c.Formules = ["SOLO", "FAMILLE"]; });
            Assert.Null(CodesPromoService.RefusPromo(code, 1, "famille", DateTime.UtcNow));
            Assert.Equal("Ce code n’est pas valable pour cette formule.",
                CodesPromoService.RefusPromo(code, 1, "DUO", DateTime.UtcNow));
            // Formule pas encore choisie (champ en haut des tarifs) : vérifiée plus tard, à la souscription.
            Assert.Null(CodesPromoService.RefusPromo(code, 1, null, DateTime.UtcNow));
        }

        [Theory]
        [InlineData(0, 10, 10, 10)]
        [InlineData(10, 10, 20, 10)]   // deux filleuls à 10 % : -20 % sur la prochaine facture
        [InlineData(90, 30, 100, 10)]  // plafond : 20 points attendent la facture suivante
        [InlineData(100, 10, 100, 0)]
        [InlineData(0, 0, 0, 0)]
        public void Les_reductions_du_parrain_s_additionnent_jusqu_a_100(int pose, int attente, int total, int pris)
        {
            var (t, p) = CodesPromoService.Cumuler(pose, attente);
            Assert.Equal(total, t);
            Assert.Equal(pris, p);
        }

        [Fact]
        public void Le_coupon_dit_ce_qu_il_fait()
        {
            var promo = new CodeAccepte(CodeAccepte.TypePromo, "BIENVENUE10", 10, DureeCodePromo.PlusieursMois, 3, 7, null, 0);
            Assert.Equal("mimia-promo-7-10-repeating-3", CodesPromoService.IdentifiantCoupon(promo).Id);

            var filleul = new CodeAccepte(CodeAccepte.TypeParrainage, "CAMILLE-7K2M", 20, DureeCodePromo.UneFois, null, null, 5, 10);
            Assert.Equal("mimia-filleul-20", CodesPromoService.IdentifiantCoupon(filleul).Id);
            Assert.Equal("mimia-parrain-30", CodesPromoService.IdentifiantCouponParrain(30));
        }

        [Fact]
        public void Le_coupon_du_parrain_se_relit_sur_l_abonnement()
        {
            var abonnement = new Subscription
            {
                Discounts =
                [
                    new Discount { Id = "di_1", Source = new DiscountSource { CouponId = "mimia-promo-7-10-forever" } },
                    new Discount { Id = "di_2", Source = new DiscountSource { CouponId = "mimia-parrain-30" } },
                ],
            };
            Assert.Equal(30, CodesPromoService.PourcentageParrainPose(abonnement));
            Assert.Equal(0, CodesPromoService.PourcentageParrainPose(new Subscription()));
        }

        [Theory]
        [InlineData(DureeCodePromo.UneFois, null, "-10 % sur une facture")]
        [InlineData(DureeCodePromo.PlusieursMois, 3, "-10 % pendant 3 mois")]
        [InlineData(DureeCodePromo.Toujours, null, "-10 % sur chaque facture")]
        public void Le_parent_lit_ce_que_le_code_lui_donne(string duree, int? mois, string attendu) =>
            Assert.Equal(attendu, new CodeAccepte(CodeAccepte.TypePromo, "X", 10, duree, mois, 1, null, 0).Libelle);

        [Theory]
        [InlineData("ab", 10, "once", null, "tous", "Le code fait de 3 à 40")]
        [InlineData("BIEN VENUE", 10, "once", null, "tous", null)]
        [InlineData("BIENVENUE10", 0, "once", null, "tous", "Le pourcentage va de 1 à 100.")]
        [InlineData("BIENVENUE10", 10, "repeating", null, "tous", "Indiquez un nombre de mois entre 1 et 36.")]
        [InlineData("BIENVENUE10", 10, "once", null, "formules", "Choisissez au moins une formule.")]
        [InlineData("BIENVENUE10", 10, "once", null, "parent", "Choisissez le parent.")]
        [InlineData("ÉTÉ2027", 10, "once", null, "tous", "Le code fait de 3 à 40")]
        public void L_admin_ne_peut_pas_enregistrer_un_code_bancal(
            string texte, int pct, string duree, int? mois, string portee, string? attendu)
        {
            var erreur = CodesPromoAdminController.Verifier(new CodePromoInfo
            {
                Code = texte, Pourcentage = pct, Duree = duree, DureeMois = mois, Portee = portee,
            });

            if (attendu is null) Assert.Null(erreur);
            else Assert.StartsWith(attendu, erreur);
        }

        // ---- Le service, avec des dépôts simulés ------------------------

        private static (CodesPromoService Service, Mock<ICodesPromoRepository> Codes, Mock<IAbonnementRepository> Abonnements)
            Service(int pctFilleul = 20, int pctParrain = 10)
        {
            var codes = new Mock<ICodesPromoRepository>();
            var reglages = new Mock<IReglageRepository>();
            reglages.Setup(r => r.LireAsync(CodesPromoService.CleReglageFilleul, It.IsAny<CancellationToken>()))
                .ReturnsAsync(pctFilleul.ToString());
            reglages.Setup(r => r.LireAsync(CodesPromoService.CleReglageParrain, It.IsAny<CancellationToken>()))
                .ReturnsAsync(pctParrain.ToString());
            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.AbonnementsStripeAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<string>());
            var parents = new Mock<IParentRepository>();

            var service = new CodesPromoService(
                codes.Object, reglages.Object, abonnements.Object, parents.Object,
                Options.Create(new OptionsStripe()), NullLogger<CodesPromoService>.Instance);

            return (service, codes, abonnements);
        }

        [Fact]
        public async Task Un_code_promo_deja_utilise_est_refuse()
        {
            var (service, codes, _) = Service();
            codes.Setup(c => c.TrouverAsync("BIENVENUE10", It.IsAny<CancellationToken>())).ReturnsAsync(Code());
            codes.Setup(c => c.DejaUtiliseAsync(7, 1, It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var resultat = await service.VerifierAsync(1, "bienvenue10", "SOLO", enCours: false);

            Assert.Null(resultat.Accepte);
            Assert.Equal("Vous avez déjà utilisé ce code.", resultat.Erreur);
        }

        [Theory]
        [InlineData(true, null)]
        [InlineData(false, "Ce code est réservé aux parents en période d’essai.")]
        public async Task Un_code_d_essai_ne_vaut_que_pour_un_parent_en_essai(bool enEssai, string? attendu)
        {
            var (service, codes, _) = Service();
            codes.Setup(c => c.TrouverAsync("ESSAI10", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Code(c => { c.Code = "ESSAI10"; c.Portee = PorteeCodePromo.Essai; }));
            codes.Setup(c => c.EstEnEssaiAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(enEssai);

            var resultat = await service.VerifierAsync(1, "essai10", null, enCours: false);

            Assert.Equal(attendu, resultat.Erreur);
            Assert.Equal(enEssai, resultat.Accepte is not null);
        }

        [Fact]
        public void La_portee_essai_est_acceptee_par_l_admin() =>
            Assert.Null(CodesPromoAdminController.Verifier(new CodePromoInfo
            {
                Code = "ESSAI10", Pourcentage = 10, Duree = DureeCodePromo.UneFois, Portee = PorteeCodePromo.Essai,
            }));

        [Fact]
        public async Task Un_code_de_parrainage_donne_la_remise_du_filleul()
        {
            var (service, codes, _) = Service(pctFilleul: 20, pctParrain: 10);
            codes.Setup(c => c.ParrainDuCodeAsync("CAMILLE-7K2M", It.IsAny<CancellationToken>())).ReturnsAsync(5);

            var resultat = await service.VerifierAsync(1, "camille-7k2m", "SOLO", enCours: false);

            Assert.NotNull(resultat.Accepte);
            Assert.Equal(CodeAccepte.TypeParrainage, resultat.Accepte!.Type);
            Assert.Equal(20, resultat.Accepte.Pourcentage);
            Assert.Equal(10, resultat.Accepte.PourcentageParrain);
            Assert.Equal(5, resultat.Accepte.ParrainId);
        }

        [Theory]
        [InlineData(5, false, false, 0, "Vous ne pouvez pas utiliser votre propre code de parrainage.")]
        [InlineData(9, true, false, 0, "Un code de parrainage se saisit lors d’un premier abonnement.")]
        [InlineData(9, false, true, 0, "Vous avez déjà été parrainé.")]
        [InlineData(9, false, false, 1, "Le parrainage est réservé à un premier abonnement.")]
        public async Task Le_parrainage_a_ses_gardes(
            int parrainId, bool enCours, bool dejaParraine, int anciensAbonnements, string attendu)
        {
            var (service, codes, abonnements) = Service();
            codes.Setup(c => c.ParrainDuCodeAsync("CODE-AAAA", It.IsAny<CancellationToken>())).ReturnsAsync(parrainId);
            codes.Setup(c => c.EstDejaParraineAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(dejaParraine);
            abonnements.Setup(a => a.AbonnementsStripeAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Enumerable.Repeat("sub_x", anciensAbonnements).ToList());

            var resultat = await service.VerifierAsync(5, "CODE-AAAA", "SOLO", enCours);

            Assert.Equal(attendu, resultat.Erreur);
        }

        [Fact]
        public async Task Le_parrainage_eteint_refuse_les_codes()
        {
            var (service, codes, _) = Service(pctFilleul: 0, pctParrain: 0);
            codes.Setup(c => c.ParrainDuCodeAsync("CODE-AAAA", It.IsAny<CancellationToken>())).ReturnsAsync(9);

            var resultat = await service.VerifierAsync(5, "CODE-AAAA", "SOLO", enCours: false);

            Assert.Equal("Le parrainage n’est pas ouvert en ce moment.", resultat.Erreur);
        }

        [Fact]
        public async Task Un_code_inconnu_est_refuse()
        {
            var (service, _, _) = Service();
            var resultat = await service.VerifierAsync(5, "NIMPORTEQUOI", "SOLO", enCours: false);
            Assert.Equal("Ce code n’existe pas. Vérifiez l’orthographe.", resultat.Erreur);
        }

        private static Invoice Facture(long paye, Dictionary<string, string> etiquettes) => new()
        {
            Id = "in_1",
            AmountPaid = paye,
            Parent = new InvoiceParent
            {
                SubscriptionDetails = new InvoiceParentSubscriptionDetails { Metadata = etiquettes },
            },
        };

        [Fact]
        public async Task La_facture_payee_du_filleul_recompense_le_parrain()
        {
            var (service, codes, _) = Service();
            codes.Setup(c => c.CreerParrainageAsync(9, 5, 20, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ParrainageInfo(1, 9, 5, 20, 10, 10, DateTime.UtcNow));
            codes.Setup(c => c.ReductionsEnAttenteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<ParrainageInfo>());

            await service.ApresFacturePayeeAsync(Facture(3990, new()
            {
                ["parent_id"] = "5",
                [CodesPromoService.EtiquetteParrain] = "9",
                [CodesPromoService.EtiquettePourcentageFilleul] = "20",
                [CodesPromoService.EtiquettePourcentageParrain] = "10",
            }));

            codes.Verify(c => c.CreerParrainageAsync(9, 5, 20, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Une_facture_a_zero_ne_recompense_pas_encore_le_parrain()
        {
            var (service, codes, _) = Service();
            codes.Setup(c => c.ReductionsEnAttenteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<ParrainageInfo>());

            await service.ApresFacturePayeeAsync(Facture(0, new()
            {
                ["parent_id"] = "5",
                [CodesPromoService.EtiquetteParrain] = "9",
                [CodesPromoService.EtiquettePourcentageFilleul] = "100",
                [CodesPromoService.EtiquettePourcentageParrain] = "10",
            }));

            codes.Verify(c => c.CreerParrainageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task La_facture_payee_note_le_code_promo_comme_utilise()
        {
            var (service, codes, _) = Service();
            codes.Setup(c => c.ReductionsEnAttenteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<ParrainageInfo>());

            await service.ApresFacturePayeeAsync(Facture(3591, new()
            {
                ["parent_id"] = "5",
                [CodesPromoService.EtiquetteCodePromo] = "7",
            }));

            codes.Verify(c => c.InscrireUtilisationAsync(7, 5, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
