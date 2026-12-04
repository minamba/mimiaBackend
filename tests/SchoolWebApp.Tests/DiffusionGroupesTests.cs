using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LES GROUPES DE PARENTS D'UNE DIFFUSION DE MASSE (Camara, 04/12/2026) : aucun groupe = tous les parents ; plusieurs
    /// groupes = l'union ; la case « Promotion » restreint par-dessus aux consentants ; une faute de frappe est refusée.
    /// </summary>
    public class DiffusionGroupesTests : BaseDeTest
    {
        [Fact]
        public void Les_groupes_sont_normalises_et_un_groupe_inconnu_est_refuse()
        {
            Assert.Null(ModelesMailController.VerifierSegments(" essai , formule:solo,essai ", out var groupes));
            Assert.Equal(["essai", "formule:SOLO"], groupes);

            Assert.Null(ModelesMailController.VerifierSegments(null, out var aucun));
            Assert.Empty(aucun);

            Assert.NotNull(ModelesMailController.VerifierSegments("essai,abonnes-fantomes", out _));
        }

        [Fact]
        public async Task Un_parent_sans_enfant_est_dans_son_groupe_et_pas_dans_les_autres()
        {
            var parent = await CreerParentAsync();
            var maintenant = DateTime.UtcNow;

            var sansEnfant = await Envois.GetDestinatairesAsync(ModeDiffusion.Information, [SegmentDiffusion.SansEnfant], maintenant);
            Assert.Contains(parent.Id, sansEnfant.Select(d => d.ParentId));

            foreach (var autre in new[] { SegmentDiffusion.PaiementRefuse, SegmentDiffusion.Inactifs, SegmentDiffusion.Essai, "formule:SOLO" })
            {
                var liste = await Envois.GetDestinatairesAsync(ModeDiffusion.Information, [autre], maintenant);
                Assert.DoesNotContain(parent.Id, liste.Select(d => d.ParentId));
            }

            // L'UNION : coché avec un groupe où il n'est pas, il reste destinataire.
            var union = await Envois.GetDestinatairesAsync(
                ModeDiffusion.Information, [SegmentDiffusion.PaiementRefuse, SegmentDiffusion.SansEnfant], maintenant);
            Assert.Contains(parent.Id, union.Select(d => d.ParentId));

            // Jamais commencé : aucune seconde consommée, aucune formule.
            var nonCommence = await Envois.GetDestinatairesAsync(ModeDiffusion.Information, [SegmentDiffusion.EssaiNonCommence], maintenant);
            Assert.Contains(parent.Id, nonCommence.Select(d => d.ParentId));
        }

        [Fact]
        public async Task La_promotion_ne_garde_que_les_consentants_du_groupe()
        {
            var consentant = await CreerParentAsync(consenti: true);
            var nonConsentant = await CreerParentAsync();

            var liste = (await Envois.GetDestinatairesAsync(ModeDiffusion.Offres, [SegmentDiffusion.SansEnfant], DateTime.UtcNow))
                .Select(d => d.ParentId).ToList();

            Assert.Contains(consentant.Id, liste);
            Assert.DoesNotContain(nonConsentant.Id, liste);
        }

        [Fact]
        public async Task Aucun_groupe_revient_a_tous_les_parents()
        {
            await CreerParentAsync();

            var tous = (await Envois.GetDestinatairesAsync(ModeDiffusion.Information)).Count;
            var sansGroupe = (await Envois.GetDestinatairesAsync(ModeDiffusion.Information, [], DateTime.UtcNow)).Count;

            Assert.Equal(tous, sansGroupe);
        }

        [Fact]
        public async Task Les_groupes_de_l_ecran_comptent_comme_l_envoi()
        {
            await CreerParentAsync();
            var maintenant = DateTime.UtcNow;

            var groupes = await Envois.GetGroupesDiffusionAsync(ModeDiffusion.Information, maintenant);

            Assert.Contains(groupes, g => g.Code == SegmentDiffusion.SansEnfant);
            var sansEnfant = groupes.Single(g => g.Code == SegmentDiffusion.SansEnfant);
            Assert.Equal(
                (await Envois.GetDestinatairesAsync(ModeDiffusion.Information, [SegmentDiffusion.SansEnfant], maintenant)).Count,
                sansEnfant.Nombre);
        }
    }
}

namespace SchoolWebApp.Tests
{
    /// <summary>Un courriel relié à une règle dit à qui il part, et se restreint aux groupes (Camara, 04/12/2026).</summary>
    public class ReglesRestreintesTests : BaseDeTest
    {
        [Fact]
        public void Les_courriels_codes_ont_leur_regle_en_clair_et_se_restreignent()
        {
            foreach (var code in new[] { CodeModeleMail.Bilans, CodeModeleMail.FinEssai, CodeModeleMail.AvisEssai, CodeModeleMail.AvisGeneral })
            {
                Assert.False(string.IsNullOrWhiteSpace(CodeModeleMail.DestinatairesFixes(code)));
                Assert.True(CodeModeleMail.SeRestreintParGroupes(code));
            }

            Assert.Null(CodeModeleMail.DestinatairesFixes(CodeModeleMail.Relance));
            Assert.False(CodeModeleMail.SeRestreintParGroupes(null));
        }

        [Fact]
        public async Task Les_cibles_programmees_paiement_refuse_et_sans_enfant()
        {
            // Camara, le 04/12/2026 : les deux cibles manquaient dans la liste « Destinataires ».
            Assert.True(CibleEnvoi.EstConnue(CibleEnvoi.PaiementRefuse));
            Assert.True(CibleEnvoi.EstConnue(CibleEnvoi.SansEnfant));

            var parent = await CreerParentAsync();
            var sansEnfant = await Envois.GetDestinatairesCibleAsync(CibleEnvoi.SansEnfant, null, DateTime.UtcNow);
            var refuse = await Envois.GetDestinatairesCibleAsync(CibleEnvoi.PaiementRefuse, null, DateTime.UtcNow);

            Assert.Contains(parent.Id, sansEnfant.Select(d => d.ParentId));
            Assert.DoesNotContain(parent.Id, refuse.Select(d => d.ParentId));
        }

        [Fact]
        public async Task Les_parents_des_groupes_sont_l_union_des_groupes()
        {
            var parent = await CreerParentAsync();

            var ids = await Envois.GetParentsDesGroupesAsync(
                [SegmentDiffusion.PaiementRefuse, SegmentDiffusion.SansEnfant], DateTime.UtcNow);
            Assert.Contains(parent.Id, ids);

            var aucun = await Envois.GetParentsDesGroupesAsync([SegmentDiffusion.PaiementRefuse], DateTime.UtcNow);
            Assert.DoesNotContain(parent.Id, aucun);
        }
    }
}

namespace SchoolWebApp.Tests
{
    /// <summary>Le courriel « Paiement refusé », modifiable dans les templates (Camara, 04/12/2026).</summary>
    public class PaiementRefuseTemplateTests
    {
        [Fact]
        public void Il_part_sur_un_evenement_sans_programmation_ni_groupes()
        {
            Assert.True(CodeModeleMail.SurEvenement(CodeModeleMail.PrelevementRefuse));
            Assert.True(CodeModeleMail.EstRelieAUnEnvoi(CodeModeleMail.PrelevementRefuse));
            Assert.False(CodeModeleMail.EnvoiGenerique(CodeModeleMail.PrelevementRefuse));
            Assert.False(CodeModeleMail.EnvoiParCible(CodeModeleMail.PrelevementRefuse));
            Assert.False(CodeModeleMail.SeRestreintParGroupes(CodeModeleMail.PrelevementRefuse));
            Assert.Null(CodeModeleMail.Categorie(CodeModeleMail.PrelevementRefuse));
            Assert.False(string.IsNullOrWhiteSpace(CodeModeleMail.DestinatairesFixes(CodeModeleMail.PrelevementRefuse)));
        }

        [Fact]
        public void Le_bouton_prend_l_adresse_de_sa_variable_et_disparait_sans_elle()
        {
            var diffusion = new SchoolWebApp.Api.Services.Notifications.DiffusionService(
                Moq.Mock.Of<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>(),
                Moq.Mock.Of<SchoolWebApp.Api.Services.Notifications.IJetonDesabonnement>(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<SchoolWebApp.Api.Services.Notifications.DiffusionService>.Instance);
            const string texte = "Bonjour\n\n[[Régler maintenant]]({{lienReglement}})";

            var avec = diffusion.ComposerCorps(texte, 0, new Dictionary<string, SchoolWebApp.Api.Services.Notifications.ValeurVariable>
            {
                ["lienReglement"] = new("régler", "https://invoice.stripe.com/i/abc"),
            });
            Assert.Contains("href=\"https://invoice.stripe.com/i/abc\"", avec);
            Assert.Contains("gler maintenant", avec);

            var sans = diffusion.ComposerCorps(texte, 0, new Dictionary<string, SchoolWebApp.Api.Services.Notifications.ValeurVariable>());
            Assert.DoesNotContain("gler maintenant", sans);
            Assert.DoesNotContain("{{lienReglement}}", sans);
        }
    }
}
