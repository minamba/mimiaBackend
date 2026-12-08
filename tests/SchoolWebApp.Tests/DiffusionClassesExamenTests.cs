using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LES PARENTS D'ENFANTS EN CLASSE À EXAMEN (Min's, 08/12/2026, 5777/5782) : un groupe de la diffusion, comme les
    /// autres. Les 5 cas figés de la tâche : 3e → ciblé ; 5e → non ; 4e + terminale → ciblé UNE fois ; désinscrit des
    /// offres avec un enfant en 1re → non ; sans enfant → non. Lecture seule : aucune donnée parent/enfant modifiée.
    /// </summary>
    public class DiffusionClassesExamenTests : BaseDeTest
    {
        private static readonly string[] Examens =
        [
            SegmentDiffusion.ClasseExamen, SegmentDiffusion.ClasseExamen3e,
            SegmentDiffusion.ClasseExamen1re, SegmentDiffusion.ClasseExamenTerminale,
        ];

        private async Task EnfantAsync(int parentId, string niveauCode, bool archive = false)
        {
            var niveau = await Contexte.NiveauxScolaires.Where(n => n.Code == niveauCode).Select(n => n.Id).SingleAsync();
            Contexte.Eleves.Add(new SchoolWebApp.Dal.Entities.Eleve
            {
                ParentId = parentId, NiveauScolaireId = niveau, Prenom = "Test", DateCreation = DateTime.UtcNow,
                ArchiveLe = archive ? DateTime.UtcNow : null,
            });
            await Contexte.SaveChangesAsync();
        }

        private async Task<List<int>> ListeAsync(string mode, params string[] groupes) =>
            (await Envois.GetDestinatairesAsync(mode, groupes, DateTime.UtcNow)).Select(d => d.ParentId).ToList();

        [Fact]
        public void Les_groupes_examen_sont_connus_de_l_ecran_et_acceptes_a_l_envoi()
        {
            foreach (var code in Examens)
            {
                Assert.Contains(SegmentDiffusion.Fixes, g => g.Code == code);
            }

            Assert.Null(ModelesMailController.VerifierSegments(" CLASSE_EXAMEN , classe_examen_3e ", out var groupes));
            Assert.Equal([SegmentDiffusion.ClasseExamen, SegmentDiffusion.ClasseExamen3e], groupes);
        }

        [Fact]
        public async Task Les_cinq_cas_figes()
        {
            var en3e = await CreerParentAsync();
            await EnfantAsync(en3e.Id, "TROISIEME");

            var en5e = await CreerParentAsync();
            await EnfantAsync(en5e.Id, "CINQUIEME");

            var deuxEnfants = await CreerParentAsync();
            await EnfantAsync(deuxEnfants.Id, "QUATRIEME");
            await EnfantAsync(deuxEnfants.Id, "TERMINALE");

            var sansEnfant = await CreerParentAsync();

            // 1, 2, 3, 5 : le groupe « classe à examen ».
            var liste = await ListeAsync(ModeDiffusion.Information, SegmentDiffusion.ClasseExamen);
            Assert.Contains(en3e.Id, liste);
            Assert.DoesNotContain(en5e.Id, liste);
            Assert.Single(liste, id => id == deuxEnfants.Id);
            Assert.DoesNotContain(sansEnfant.Id, liste);

            // 3 bis : les quatre groupes cochés ensemble, le parent à deux enfants reste UNE ligne.
            var tous = await ListeAsync(ModeDiffusion.Information, Examens);
            Assert.Single(tous, id => id == deuxEnfants.Id);
            Assert.Single(tous, id => id == en3e.Id);

            // Détail par classe.
            Assert.Contains(en3e.Id, await ListeAsync(ModeDiffusion.Information, SegmentDiffusion.ClasseExamen3e));
            Assert.DoesNotContain(deuxEnfants.Id, await ListeAsync(ModeDiffusion.Information, SegmentDiffusion.ClasseExamen3e));
            Assert.Contains(deuxEnfants.Id, await ListeAsync(ModeDiffusion.Information, SegmentDiffusion.ClasseExamenTerminale));
            Assert.DoesNotContain(en3e.Id, await ListeAsync(ModeDiffusion.Information, SegmentDiffusion.ClasseExamenTerminale));
        }

        [Fact]
        public async Task Desinscrit_des_offres_avec_un_enfant_en_1re_n_est_pas_cible()
        {
            // 4 : la case « Promotion » (mode offres) garde ses règles : le retrait APRÈS l'accord l'emporte.
            var desinscrit = await CreerParentAsync(consenti: true);
            await EnfantAsync(desinscrit.Id, "PREMIERE");
            Contexte.DesabonnementsMail.Add(new DesabonnementMail
            {
                ParentId = desinscrit.Id, Categorie = CategorieDesabonnement.Diffusion, DateCreation = DateTime.UtcNow,
            });

            var consentant = await CreerParentAsync(consenti: true);
            await EnfantAsync(consentant.Id, "PREMIERE_STMG");
            await Contexte.SaveChangesAsync();

            try
            {
                foreach (var groupe in new[] { SegmentDiffusion.ClasseExamen, SegmentDiffusion.ClasseExamen1re })
                {
                    var liste = await ListeAsync(ModeDiffusion.Offres, groupe);
                    Assert.DoesNotContain(desinscrit.Id, liste);
                    Assert.Contains(consentant.Id, liste);
                }
            }
            finally
            {
                await Contexte.DesabonnementsMail.Where(d => d.ParentId == desinscrit.Id).ExecuteDeleteAsync();
            }
        }

        [Fact]
        public async Task Les_voies_et_la_3e_prepa_comptent_et_un_enfant_archive_ne_compte_pas()
        {
            var prepa = await CreerParentAsync();
            await EnfantAsync(prepa.Id, "TROISIEME_PREPA");
            var pro = await CreerParentAsync();
            await EnfantAsync(pro.Id, "TERMINALE_PRO");
            var archive = await CreerParentAsync();
            await EnfantAsync(archive.Id, "TERMINALE", archive: true);
            var seconde = await CreerParentAsync();
            await EnfantAsync(seconde.Id, "SECONDE");

            var liste = await ListeAsync(ModeDiffusion.Information, SegmentDiffusion.ClasseExamen);
            Assert.Contains(prepa.Id, liste);
            Assert.Contains(pro.Id, liste);
            Assert.DoesNotContain(archive.Id, liste);
            Assert.DoesNotContain(seconde.Id, liste);
        }

        [Fact]
        public async Task Le_nombre_affiche_est_celui_de_l_envoi()
        {
            var parent = await CreerParentAsync();
            await EnfantAsync(parent.Id, "TERMINALE_STMG");
            var maintenant = DateTime.UtcNow;

            var groupes = await Envois.GetGroupesDiffusionAsync(ModeDiffusion.Information, maintenant);
            foreach (var code in Examens)
            {
                Assert.Equal(
                    (await Envois.GetDestinatairesAsync(ModeDiffusion.Information, [code], maintenant)).Count,
                    groupes.Single(g => g.Code == code).Nombre);
            }
        }
    }
}
