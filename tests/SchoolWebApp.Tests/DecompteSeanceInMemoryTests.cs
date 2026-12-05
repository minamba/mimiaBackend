using Microsoft.EntityFrameworkCore;
using Moq;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LA BASE EN MÉMOIRE (EF Core InMemory) : le VRAI dépôt, sans SQL Server. Le contexte de prod, plus la vue
    /// `vw_ForfaitAbonnement` (sans clé) servie vide : le dépôt retombe alors sur le pot et le plafond de l'offre, comme
    /// pour un abonnement sans recharge. Un contexte NEUF par étape (écriture, décompte, relecture), comme une requête.
    /// </summary>
    public sealed class ContexteEnMemoire : SchoolWebAppDatabaseContext
    {
        private ContexteEnMemoire(DbContextOptions<SchoolWebAppDatabaseContext> options) : base(options) { }

        public static Func<ContexteEnMemoire> Fabrique()
        {
            var options = new DbContextOptionsBuilder<SchoolWebAppDatabaseContext>()
                .UseInMemoryDatabase("mimia-" + Guid.NewGuid().ToString("N"))
                .Options;
            return () => new ContexteEnMemoire(options);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
#pragma warning disable CS0618 // ToInMemoryQuery : seul moyen de servir une vue sans clé en mémoire.
            modelBuilder.Entity<ForfaitAbonnement>().ToInMemoryQuery(
                () => Set<Abonnement>().Where(a => false).Select(a => new ForfaitAbonnement { AbonnementId = a.Id }));
#pragma warning restore CS0618
        }
    }

    /// <summary>
    /// LE DÉCOMPTE DE SÉANCE, VRAI DÉPÔT (v2 du mail « temps épuisé », Ismail) : `AbonnementRepository.ImputerAsync`, offre
    /// chargée comme en prod (`Courant` : Include). Essai (reste 181 / 180 / 0 s), formule payante (sous 80 %, ≥ 80 %, alerte
    /// déjà posée), super-administrateur, offre absente. Ce fichier n'emploie que des API présentes dans la base 86d6644 :
    /// il sert aussi de contre-épreuve sur elle. `MIMIA_TEST_SORTIE=<fichier>` : une ligne brute par cas.
    /// </summary>
    public class DecompteSeanceInMemoryTests
    {
        private const double Seuil = 0.80; // ChatViewModelBuilder.SeuilAlerteQuota
        private const string MailSuperAdmin = "super-admin@exemple.invalid";

        private const int Essai = 1, Solo = 2;

        private sealed record Etat(bool Alerte, int SecondesConsommees, bool DrapeauAlerte)
        {
            public override string ToString() => $"alerte={Alerte} consommees={SecondesConsommees}s drapeau80={DrapeauAlerte}";
        }

        /// <summary>Un parent, un enfant, un abonnement (essai 30 min ou Solo 600 min), déjà consommé `dejaSecondes`.</summary>
        private static async Task<Etat> DecompterAsync(
            int offre, int dejaSecondes, int secondes, bool alerteDejaPosee = false, bool superAdmin = false, bool offreAbsente = false)
        {
            var nouveau = ContexteEnMemoire.Fabrique();
            var debut = DateTime.UtcNow.Date.AddDays(-3);

            await using (var c = nouveau())
            {
                c.Offres.Add(new Offre { Id = Essai, Code = "ESSAI", Libelle = "Essai", EstEssai = true, MinutesPotMensuel = 30, MinutesPlafondEnfant = 30, NombreEnfantsMax = 3, Active = true });
                c.Offres.Add(new Offre { Id = Solo, Code = "SOLO", Libelle = "Solo", EstEssai = false, MinutesPotMensuel = 600, MinutesPlafondEnfant = 600, NombreEnfantsMax = 1, Active = true });
                c.Parents.Add(new Dal.Entities.Parent { Id = 10, IdentityUserId = "id-10", Mail = superAdmin ? MailSuperAdmin : "parent@exemple.invalid", Prenom = "Camille", DateCreation = debut });
                c.Eleves.Add(new Dal.Entities.Eleve { Id = 20, ParentId = 10, Prenom = "Léo", DateCreation = debut });
                c.Abonnements.Add(new Abonnement
                {
                    Id = 30, ParentId = 10, OffreId = offreAbsente ? 99 : offre, DateDebut = debut, PeriodeDebut = debut,
                    PeriodeFin = debut.AddMonths(1), DateCreation = debut, Statut = StatutAbonnement.Actif,
                    AlerteQuotaEnvoyee = alerteDejaPosee,
                });
                if (dejaSecondes > 0)
                {
                    c.ConsommationsEleves.Add(new ConsommationEleve { AbonnementId = 30, EleveId = 20, PeriodeDebut = debut, SecondesConsommees = dejaSecondes });
                }
                await c.SaveChangesAsync();
            }

            bool alerte;
            await using (var c = nouveau())
            {
                var proteges = new Mock<IComptesProteges>();
                proteges.Setup(p => p.Protege(It.IsAny<string?>())).Returns((string? m) => m == MailSuperAdmin);
                alerte = await new AbonnementRepository(c, null, proteges.Object).ImputerAsync(20, secondes, Seuil);
            }

            await using (var c = nouveau())
            {
                var conso = await c.ConsommationsEleves.Where(l => l.AbonnementId == 30).SumAsync(l => l.SecondesConsommees);
                var drapeau = await c.Abonnements.Where(a => a.Id == 30).Select(a => a.AlerteQuotaEnvoyee).FirstAsync();
                return new Etat(alerte, conso, drapeau);
            }
        }

        private static void Noter(string cas, Etat etat)
        {
            var sortie = Environment.GetEnvironmentVariable("MIMIA_TEST_SORTIE");
            if (string.IsNullOrWhiteSpace(sortie)) return;
            lock (typeof(DecompteSeanceInMemoryTests)) File.AppendAllText(sortie, $"{cas} => {etat}{Environment.NewLine}");
        }

        // ------------------------------------------------------------------ essai : « temps épuisé » (≤ 180 s restants)

        [Theory]
        //           déjà   décompte  reste après  alerte  consommées
        [InlineData(1559, 60, /*181*/ false, 1619)]
        [InlineData(1560, 60, /*180*/ true, 1620)]
        [InlineData(1770, 60, /*  0*/ true, 1800)] // borné au reste : 30 s imputées
        [InlineData(0, 60, /*1740*/ false, 60)]
        public async Task Essai_reste_apres_decompte(int deja, int secondes, bool alerteAttendue, int consommeesAttendues)
        {
            var etat = await DecompterAsync(Essai, deja, secondes);
            Noter($"essai deja={deja}s +{secondes}s (reste {1800 - consommeesAttendues}s)", etat);

            Assert.Equal(alerteAttendue, etat.Alerte);
            Assert.Equal(consommeesAttendues, etat.SecondesConsommees);
            Assert.False(etat.DrapeauAlerte); // l'essai ne pose jamais le drapeau des 80 % : « une fois » = le journal des envois
        }

        [Fact]
        public async Task Essai_deja_sous_trois_minutes_chaque_decompte_redit_vrai()
        {
            // Pas de drapeau : le 2e décompte sous 3 min redemande l'envoi, que le journal (index unique) refuse s'il est parti.
            var etat = await DecompterAsync(Essai, 1700, 30, alerteDejaPosee: true);
            Noter("essai deja=1700s +30s, drapeau80 deja pose", etat);
            Assert.True(etat.Alerte);
            Assert.Equal(1730, etat.SecondesConsommees);
        }

        [Fact]
        public async Task Essai_epuise_rien_n_est_decompte()
        {
            var etat = await DecompterAsync(Essai, 1800, 60);
            Noter("essai deja=1800s +60s (epuise)", etat);
            Assert.False(etat.Alerte);
            Assert.Equal(1800, etat.SecondesConsommees);
        }

        // ------------------------------------------------------------------ formule payante : INCHANGÉE (80 %)

        [Theory]
        //               déjà     décompte  drapeau  alerte  consommées  drapeau après
        [InlineData(0, 60, false, false, 60, false)]                  // sous 80 %
        [InlineData(28_700, 60, false, false, 28_760, false)]         // 479 min : sous 80 %
        [InlineData(28_740, 60, false, true, 28_800, true)]           // 480 min = 80 % de 600
        [InlineData(30_000, 60, true, false, 30_060, true)]           // alerte déjà posée
        [InlineData(35_990, 60, true, false, 36_000, true)]           // forfait plein : borné au reste (10 s)
        public async Task Payant_inchange(int deja, int secondes, bool posee, bool alerteAttendue, int consommeesAttendues, bool drapeauAttendu)
        {
            var etat = await DecompterAsync(Solo, deja, secondes, alerteDejaPosee: posee);
            Noter($"payant deja={deja}s +{secondes}s drapeau80={posee}", etat);

            Assert.Equal(new Etat(alerteAttendue, consommeesAttendues, drapeauAttendu), etat);
        }

        // ------------------------------------------------------------------ super-administrateur (sans limite)

        [Fact]
        public async Task Super_admin_payant_decompte_en_entier_alerte_inchangee()
        {
            var etat = await DecompterAsync(Solo, 35_990, 60, superAdmin: true);
            Noter("super-admin payant deja=35990s +60s", etat);
            Assert.Equal(new Etat(true, 36_050, true), etat);
        }

        [Fact]
        public async Task Super_admin_payant_alerte_deja_posee()
        {
            var etat = await DecompterAsync(Solo, 35_990, 60, alerteDejaPosee: true, superAdmin: true);
            Noter("super-admin payant deja=35990s +60s drapeau80=True", etat);
            Assert.Equal(new Etat(false, 36_050, true), etat);
        }

        [Fact]
        public async Task Super_admin_en_essai_decompte_en_entier_sans_temps_epuise()
        {
            // Sans limite, pas de « reste » : « temps épuisé » ne part pas pour lui. Pas de plantage sur l'offre.
            var etat = await DecompterAsync(Essai, 1790, 60, superAdmin: true);
            Noter("super-admin essai deja=1790s +60s", etat);
            Assert.Equal(new Etat(false, 1850, false), etat);
        }

        // ------------------------------------------------------------------ l'offre : toujours chargée

        [Fact]
        public async Task Offre_absente_l_abonnement_n_est_pas_lu_rien_ne_plante()
        {
            // `Courant` charge l'offre par Include sur une clé OBLIGATOIRE (int, Restrict) : un abonnement sans offre n'est pas
            // lu du tout. `abonnement.Offre` ne peut donc pas être nul dans ImputerAsync.
            var etat = await DecompterAsync(Essai, 0, 60, offreAbsente: true);
            Noter("offre absente +60s", etat);
            Assert.Equal(new Etat(false, 0, false), etat);
        }
    }
}
