using Moq;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LA RÉPARTITION DES HEURES ENTRE LES ENFANTS (Camara, 07/12/2026) : plus de plafond fixe par enfant. Un enfant seul
    /// a tout le pot ; plusieurs : parts égales par défaut, puis ce que le parent choisit. Vrai dépôt, base en mémoire.
    /// Duo : 18 h (1 080 min), 2 enfants couverts.
    /// </summary>
    public class RepartitionDesHeuresInMemoryTests
    {
        private const int Duo = 3;

        private static async Task<Func<ContexteEnMemoire>> FamilleAsync(params (int Id, string Prenom, int DejaMinutes)[] enfants)
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var debut = DateTime.UtcNow.Date.AddDays(-3);

            await using var c = nouveau();
            c.Offres.Add(new Offre
            {
                Id = Duo, Code = "DUO", Libelle = "Duo", EstEssai = false, MinutesPotMensuel = 1080,
                MinutesPlafondEnfant = 720, NombreEnfantsMax = 2, Active = true,
            });
            c.Parents.Add(new Dal.Entities.Parent { Id = 10, IdentityUserId = "id-10", Mail = "parent@exemple.invalid", Prenom = "Mouna", DateCreation = debut });
            c.Abonnements.Add(new Abonnement
            {
                Id = 30, ParentId = 10, OffreId = Duo, DateDebut = debut, PeriodeDebut = debut,
                PeriodeFin = debut.AddMonths(1), DateCreation = debut, Statut = StatutAbonnement.Actif,
            });
            foreach (var (id, prenom, deja) in enfants)
            {
                c.Eleves.Add(new Dal.Entities.Eleve { Id = id, ParentId = 10, Prenom = prenom, DateCreation = debut });
                if (deja > 0)
                    c.ConsommationsEleves.Add(new ConsommationEleve { AbonnementId = 30, EleveId = id, PeriodeDebut = debut, SecondesConsommees = deja * 60 });
            }
            await c.SaveChangesAsync();
            return nouveau;
        }

        private static AbonnementRepository Depot(ContexteEnMemoire c) =>
            new(c, null, Mock.Of<IComptesProteges>());

        private static async Task<Dictionary<int, int>> PartsAsync(Func<ContexteEnMemoire> nouveau)
        {
            await using var c = nouveau();
            var etat = await Depot(c).GetEtatQuotaAsync(10);
            return etat!.Enfants.ToDictionary(e => e.EleveId, e => e.MinutesPlafond);
        }

        [Fact]
        public async Task Un_seul_enfant_a_toutes_les_heures_du_Duo()
        {
            var nouveau = await FamilleAsync((20, "Rayan", 750));

            Assert.Equal(1080, (await PartsAsync(nouveau))[20]);

            // L'ancien plafond (12 h) l'aurait bloqué à 720 min ; il passe à 750.
            await using var c = nouveau();
            var verdict = await Depot(c).VerifierAsync(20);
            Assert.True(verdict.Autorise);
            Assert.Equal(330, verdict.MinutesRestantes);
        }

        [Fact]
        public async Task Deux_enfants_parts_egales_par_defaut()
        {
            var nouveau = await FamilleAsync((20, "Rayan", 0), (21, "Lina", 0));

            var parts = await PartsAsync(nouveau);
            Assert.Equal(540, parts[20]);
            Assert.Equal(540, parts[21]);
        }

        [Fact]
        public async Task Le_parent_met_tout_sur_un_enfant_puis_revient_au_defaut()
        {
            var nouveau = await FamilleAsync((20, "Rayan", 0), (21, "Lina", 0));

            await using (var c = nouveau())
                Assert.True(await Depot(c).RepartirLesHeuresAsync(10, new Dictionary<int, int> { [20] = 1080, [21] = 0 }));

            var parts = await PartsAsync(nouveau);
            Assert.Equal(1080, parts[20]);
            Assert.Equal(0, parts[21]);

            await using (var c = nouveau())
            {
                var verdict = await Depot(c).VerifierAsync(21);
                Assert.False(verdict.Autorise);
                Assert.Equal(MotifRefus.PlafondEnfant, verdict.Motif);
            }

            await using (var c = nouveau())
                Assert.True(await Depot(c).RepartirLesHeuresAsync(10, null));

            Assert.All((await PartsAsync(nouveau)).Values, p => Assert.Equal(540, p));
        }

        [Fact]
        public async Task Plus_pour_l_un_que_pour_l_autre()
        {
            var nouveau = await FamilleAsync((20, "Rayan", 0), (21, "Lina", 0));

            await using (var c = nouveau())
                Assert.True(await Depot(c).RepartirLesHeuresAsync(10, new Dictionary<int, int> { [20] = 780, [21] = 300 }));

            var parts = await PartsAsync(nouveau);
            Assert.Equal(780, parts[20]);
            Assert.Equal(300, parts[21]);
        }

        [Fact]
        public async Task Un_enfant_d_une_autre_famille_est_refuse()
        {
            var nouveau = await FamilleAsync((20, "Rayan", 0), (21, "Lina", 0));

            await using var c = nouveau();
            Assert.False(await Depot(c).RepartirLesHeuresAsync(10, new Dictionary<int, int> { [20] = 540, [99] = 540 }));
            Assert.False(await Depot(c).RepartirLesHeuresAsync(10, new Dictionary<int, int> { [20] = -5, [21] = 600 }));
        }
    }
}
