using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LES COMPTES DE TEST NE REÇOIVENT PAS LE BILAN HEBDOMADAIRE (Camara, 08/12/2026) : une famille dont un enfant
    /// s'appelle « Test… » (les comptes créés par Adam) est écartée en entier ; une famille abonnée ordinaire le reçoit.
    /// Les deux adresses de l'équipe (ceo@, test@) sont dans `BilanRepository.AdressesSansBilan`.
    /// </summary>
    public class BilanComptesDeTestTests : BaseDeTest
    {
        private async Task<int> FamilleAbonneeAsync(params string[] prenoms)
        {
            var parent = await CreerParentAsync();
            var offre = await Contexte.Offres.AsNoTracking().FirstAsync(o => !o.EstEssai);
            var debut = DateTime.UtcNow.AddDays(-3);
            Contexte.Abonnements.Add(new Abonnement
            {
                ParentId = parent.Id, OffreId = offre.Id, DateDebut = debut, Statut = StatutAbonnement.Actif,
                PeriodeDebut = debut, PeriodeFin = debut.AddMonths(1), DateCreation = debut,
            });
            var niveau = await Contexte.NiveauxScolaires.Select(n => n.Id).FirstAsync();
            foreach (var prenom in prenoms)
            {
                Contexte.Eleves.Add(new Eleve { ParentId = parent.Id, NiveauScolaireId = niveau, Prenom = prenom });
            }
            await Contexte.SaveChangesAsync();
            return parent.Id;
        }

        private async Task<List<int>> DestinatairesAsync()
        {
            var fin = DateTime.UtcNow.Date.AddDays(1);
            var bilans = await new BilanRepository(NouveauContexte()).GetBilansAsync(fin.AddDays(-7), fin);
            return bilans.Select(b => b.ParentId).ToList();
        }

        [Fact]
        public async Task Une_famille_creee_par_Adam_ne_recoit_aucun_bilan()
        {
            var adam = await FamilleAbonneeAsync("Léa", "TEST ADAM");
            var ordinaire = await FamilleAbonneeAsync("Léa");

            var destinataires = await DestinatairesAsync();

            Assert.DoesNotContain(adam, destinataires);
            Assert.Contains(ordinaire, destinataires);
        }

        [Fact]
        public void Les_adresses_de_l_equipe_sont_ecartees()
        {
            Assert.Contains("ceo@mimia.fr", BilanRepository.AdressesSansBilan);
            Assert.Contains("test@mimia.fr", BilanRepository.AdressesSansBilan);
        }
    }
}
