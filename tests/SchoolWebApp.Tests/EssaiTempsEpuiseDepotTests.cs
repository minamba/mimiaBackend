using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LA FIN D'ESSAI « TEMPS ÉPUISÉ », CÔTÉ BASE (base de test du contrôle ; échoue comme les autres tests SQL sans base) :
    /// à qui elle peut partir, et l'exclusion croisée avec « Période d’essai » (FIN_ESSAI). Les offres sont celles de la base.
    /// </summary>
    public class EssaiTempsEpuiseDepotTests : BaseDeTest
    {
        private async Task<int> EssaiAsync(int parentId, bool payant = false)
        {
            var offre = await Contexte.Offres.AsNoTracking().Where(o => o.EstEssai != payant).OrderBy(o => o.Id).Select(o => o.Id).FirstAsync();
            var maintenant = DateTime.UtcNow;
            var a = new Abonnement
            {
                ParentId = parentId, OffreId = offre, DateDebut = maintenant.AddDays(-2), PeriodeDebut = maintenant.AddDays(-2),
                PeriodeFin = maintenant.AddDays(28), DateCreation = maintenant, Statut = StatutAbonnement.Actif,
                DateFin = payant ? null : maintenant.AddDays(1).Date.AddHours(12),
            };
            Contexte.Abonnements.Add(a);
            await Contexte.SaveChangesAsync();
            return a.Id;
        }

        private async Task JournalAsync(int parentId, string code, string statut, string cle)
        {
            Contexte.EnvoisAutomatiques.Add(new EnvoiAutomatique
            {
                CodeModele = code, ParentId = parentId, Cle = cle, Occurrence = DateTime.UtcNow, DateEnvoi = DateTime.UtcNow, Statut = statut,
            });
            await Contexte.SaveChangesAsync();
        }

        [Fact]
        public async Task Essai_seul_le_parent_est_concerne()
        {
            var p = await CreerParentAsync();
            var essai = await EssaiAsync(p.Id);

            var d = await Envois.GetEssaiTempsEpuiseAsync(p.Id);
            Assert.NotNull(d);
            Assert.Equal(essai, d!.AbonnementId);
        }

        [Fact]
        public async Task Sans_essai_ou_avec_formule_payante_personne()
        {
            var nu = await CreerParentAsync();
            Assert.Null(await Envois.GetEssaiTempsEpuiseAsync(nu.Id));

            var abonne = await CreerParentAsync();
            await EssaiAsync(abonne.Id);
            await EssaiAsync(abonne.Id, payant: true);
            Assert.Null(await Envois.GetEssaiTempsEpuiseAsync(abonne.Id));
        }

        [Theory]
        [InlineData(CodeModeleMail.EssaiTempsEpuise, StatutEnvoiAutomatique.Envoye, false)]
        [InlineData(CodeModeleMail.EssaiTempsEpuise, StatutEnvoiAutomatique.Reserve, false)]
        [InlineData(CodeModeleMail.EssaiTempsEpuise, StatutEnvoiAutomatique.Echec, true)]
        [InlineData(CodeModeleMail.FinEssai, StatutEnvoiAutomatique.Envoye, false)]
        [InlineData(CodeModeleMail.AvisEssai, StatutEnvoiAutomatique.Envoye, true)]
        public async Task Un_seul_courriel_de_fin_d_essai(string code, string statut, bool concerne)
        {
            var p = await CreerParentAsync();
            var essai = await EssaiAsync(p.Id);
            await JournalAsync(p.Id, code, statut, code == CodeModeleMail.FinEssai ? $"abonnement:{essai}" : $"parent:{p.Id}");

            Assert.Equal(concerne, await Envois.GetEssaiTempsEpuiseAsync(p.Id) is not null);
        }

        [Fact]
        public async Task V2_echec_la_cle_est_rendue_a_l_index_unique()
        {
            // L'INDEX UNIQUE (code, clé) est celui de SQL Server : une clé prise refuse ; rendue après un échec, elle repasse.
            var p = await CreerParentAsync();
            await EssaiAsync(p.Id);
            var cle = $"parent:{p.Id}";

            var premiere = await Envois.ReserverAsync(CodeModeleMail.EssaiTempsEpuise, p.Id, cle, DateTime.UtcNow);
            Assert.NotNull(premiere);
            Assert.Null(await Envois.ReserverAsync(CodeModeleMail.EssaiTempsEpuise, p.Id, cle, DateTime.UtcNow));

            await Envois.LibererApresEchecAsync(premiere!.Value);
            Assert.NotNull(await Envois.GetEssaiTempsEpuiseAsync(p.Id));
            Assert.NotNull(await Envois.ReserverAsync(CodeModeleMail.EssaiTempsEpuise, p.Id, cle, DateTime.UtcNow));
        }

        [Fact]
        public async Task Periode_d_essai_ne_repart_pas_apres_temps_epuise()
        {
            var p = await CreerParentAsync();
            var essai = await EssaiAsync(p.Id);
            var debut = DateTime.UtcNow.AddDays(-1);
            var fin = DateTime.UtcNow.AddDays(3);

            Assert.Contains(await Envois.GetEssaisExpirantAsync(debut, fin, DateTime.UtcNow, 1000), d => d.AbonnementId == essai);

            await JournalAsync(p.Id, CodeModeleMail.EssaiTempsEpuise, StatutEnvoiAutomatique.Envoye, $"parent:{p.Id}");
            Assert.DoesNotContain(await Envois.GetEssaisExpirantAsync(debut, fin, DateTime.UtcNow, 1000), d => d.AbonnementId == essai);
        }
    }
}
