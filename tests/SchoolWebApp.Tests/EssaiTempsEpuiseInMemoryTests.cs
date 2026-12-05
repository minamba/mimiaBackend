using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Dal.Seed;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// « TEMPS ÉPUISÉ », LE VRAI DÉPÔT EN MÉMOIRE (v2, Ismail) : `GetEssaiTempsEpuiseAsync` (un seul courriel de fin d'essai,
    /// formule payante exclue), l'exclusion ajoutée à `GetEssaisExpirantAsync` (FIN_ESSAI), la clé rendue après un échec,
    /// et le template semé. Les mêmes cas que `EssaiTempsEpuiseDepotTests` (SQL Server), qui restent pour la base de test.
    /// L'index unique (code, clé) n'existe pas en mémoire : on vérifie que la clé `parent:{id}` n'est plus prise.
    /// </summary>
    public class EssaiTempsEpuiseInMemoryTests
    {
        private const int Essai = 1, Solo = 2;

        private readonly Func<ContexteEnMemoire> _nouveau = ContexteEnMemoire.Fabrique();
        private int _id = 100;

        private async Task<(int Parent, int Essai)> ParentEnEssaiAsync(bool payant = false, bool banni = false, string? mail = null)
        {
            var p = ++_id;
            var a = ++_id;
            var maintenant = DateTime.UtcNow;
            var adresse = mail ?? $"parent{p}@exemple.invalid";

            await using var c = _nouveau();
            if (!await c.Offres.AnyAsync())
            {
                c.Offres.Add(new Offre { Id = Essai, Code = "ESSAI", Libelle = "Essai", EstEssai = true, MinutesPotMensuel = 30, MinutesPlafondEnfant = 30, Active = true });
                c.Offres.Add(new Offre { Id = Solo, Code = "SOLO", Libelle = "Solo", EstEssai = false, MinutesPotMensuel = 600, MinutesPlafondEnfant = 600, Active = true });
            }

            c.Parents.Add(new Dal.Entities.Parent { Id = p, IdentityUserId = $"id-{p}", Mail = adresse, Prenom = "Camille", DateCreation = maintenant });
            c.Abonnements.Add(new Abonnement
            {
                Id = a, ParentId = p, OffreId = Essai, DateDebut = maintenant.AddDays(-2), PeriodeDebut = maintenant.AddDays(-2),
                PeriodeFin = maintenant.AddDays(28), DateCreation = maintenant, Statut = StatutAbonnement.Actif,
                DateFin = maintenant.AddDays(1).Date.AddHours(12),
            });
            if (payant)
            {
                c.Abonnements.Add(new Abonnement
                {
                    Id = ++_id, ParentId = p, OffreId = Solo, DateDebut = maintenant, PeriodeDebut = maintenant,
                    PeriodeFin = maintenant.AddDays(30), DateCreation = maintenant, Statut = StatutAbonnement.Actif,
                });
            }
            if (banni) c.MailsBannis.Add(new MailBanni { Mail = adresse, DateCreation = maintenant });
            await c.SaveChangesAsync();
            return (p, a);
        }

        private async Task JournalAsync(int parentId, string code, string statut, string cle)
        {
            await using var c = _nouveau();
            c.EnvoisAutomatiques.Add(new EnvoiAutomatique
            {
                CodeModele = code, ParentId = parentId, Cle = cle, Occurrence = DateTime.UtcNow, DateEnvoi = DateTime.UtcNow, Statut = statut,
            });
            await c.SaveChangesAsync();
        }

        private async Task<DestinataireAutomatique?> TempsEpuiseAsync(int parentId)
        {
            await using var c = _nouveau();
            return await new EnvoiAutomatiqueRepository(c).GetEssaiTempsEpuiseAsync(parentId);
        }

        private async Task<IReadOnlyList<DestinataireAutomatique>> FinEssaiAsync()
        {
            await using var c = _nouveau();
            return await new EnvoiAutomatiqueRepository(c).GetEssaisExpirantAsync(
                DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(3), DateTime.UtcNow, 1000);
        }

        [Fact]
        public async Task Parent_en_essai_concerne_avec_son_essai()
        {
            var (p, essai) = await ParentEnEssaiAsync();
            var d = await TempsEpuiseAsync(p);
            Assert.NotNull(d);
            Assert.Equal(p, d!.ParentId);
            Assert.Equal(essai, d.AbonnementId);
            Assert.Equal($"parent{p}@exemple.invalid", d.Mail);
        }

        [Fact]
        public async Task Formule_payante_en_cours_adresse_bannie_ou_sans_essai_personne()
        {
            var (abonne, _) = await ParentEnEssaiAsync(payant: true);
            Assert.Null(await TempsEpuiseAsync(abonne));

            var (banni, _) = await ParentEnEssaiAsync(banni: true);
            Assert.Null(await TempsEpuiseAsync(banni));

            Assert.Null(await TempsEpuiseAsync(999_999));
        }

        [Theory]
        [InlineData(CodeModeleMail.EssaiTempsEpuise, StatutEnvoiAutomatique.Envoye, false)]
        [InlineData(CodeModeleMail.EssaiTempsEpuise, StatutEnvoiAutomatique.Reserve, false)]
        [InlineData(CodeModeleMail.EssaiTempsEpuise, StatutEnvoiAutomatique.Echec, true)]
        [InlineData(CodeModeleMail.FinEssai, StatutEnvoiAutomatique.Envoye, false)]
        [InlineData(CodeModeleMail.FinEssai, StatutEnvoiAutomatique.Echec, true)]
        [InlineData(CodeModeleMail.AvisEssai, StatutEnvoiAutomatique.Envoye, true)]
        public async Task Un_seul_courriel_de_fin_d_essai(string code, string statut, bool concerne)
        {
            var (p, essai) = await ParentEnEssaiAsync();
            await JournalAsync(p, code, statut, code == CodeModeleMail.FinEssai ? $"abonnement:{essai}" : $"parent:{p}");
            Assert.Equal(concerne, await TempsEpuiseAsync(p) is not null);
        }

        [Fact]
        public async Task Periode_d_essai_exclut_celui_qui_a_recu_temps_epuise_et_seulement_lui()
        {
            var (recu, essaiRecu) = await ParentEnEssaiAsync();
            var (echec, essaiEchec) = await ParentEnEssaiAsync();
            var (autre, essaiAutre) = await ParentEnEssaiAsync();
            var (abonne, essaiAbonne) = await ParentEnEssaiAsync(payant: true);

            var avant = (await FinEssaiAsync()).Select(d => d.AbonnementId).ToList();
            Assert.Contains(essaiRecu, avant);
            Assert.Contains(essaiEchec, avant);
            Assert.Contains(essaiAutre, avant);
            Assert.DoesNotContain(essaiAbonne, avant); // formule payante : déjà exclue avant la v2

            await JournalAsync(recu, CodeModeleMail.EssaiTempsEpuise, StatutEnvoiAutomatique.Envoye, $"parent:{recu}");
            await JournalAsync(echec, CodeModeleMail.EssaiTempsEpuise, StatutEnvoiAutomatique.Echec, $"parent:{echec}|echec:1");

            var apres = (await FinEssaiAsync()).Select(d => d.AbonnementId).ToList();
            Assert.DoesNotContain(essaiRecu, apres);
            Assert.Contains(essaiEchec, apres); // rien reçu : « Période d’essai » peut partir
            Assert.Contains(essaiAutre, apres);
            Assert.DoesNotContain(essaiAbonne, apres);
            _ = abonne; _ = autre;
        }

        [Fact]
        public async Task Echec_la_cle_est_rendue_le_parent_redevient_concerne_et_une_nouvelle_reservation_passe()
        {
            var (p, _) = await ParentEnEssaiAsync();
            var cle = $"parent:{p}";

            int? premiere;
            await using (var c = _nouveau()) premiere = await new EnvoiAutomatiqueRepository(c).ReserverAsync(CodeModeleMail.EssaiTempsEpuise, p, cle, DateTime.UtcNow);
            Assert.NotNull(premiere);
            Assert.Null(await TempsEpuiseAsync(p)); // réservé : plus concerné

            await using (var c = _nouveau()) await new EnvoiAutomatiqueRepository(c).LibererApresEchecAsync(premiere!.Value);

            await using (var c = _nouveau())
            {
                var ligne = await c.EnvoisAutomatiques.SingleAsync(e => e.Id == premiere);
                Assert.Equal(StatutEnvoiAutomatique.Echec, ligne.Statut);
                Assert.Equal($"{cle}|echec:{premiere}", ligne.Cle);
                Assert.False(await c.EnvoisAutomatiques.AnyAsync(e => e.CodeModele == CodeModeleMail.EssaiTempsEpuise && e.Cle == cle));
            }

            Assert.NotNull(await TempsEpuiseAsync(p)); // à nouveau concerné : le prochain décompte retente

            int? seconde;
            await using (var c = _nouveau()) seconde = await new EnvoiAutomatiqueRepository(c).ReserverAsync(CodeModeleMail.EssaiTempsEpuise, p, cle, DateTime.UtcNow);
            Assert.NotNull(seconde);
            Assert.NotEqual(premiere, seconde);
        }

        [Fact]
        public async Task Echec_cle_trop_longue_elle_est_retiree()
        {
            var (p, _) = await ParentEnEssaiAsync();
            int? id;
            await using (var c = _nouveau()) id = await new EnvoiAutomatiqueRepository(c).ReserverAsync(CodeModeleMail.EssaiTempsEpuise, p, new string('x', 75), DateTime.UtcNow);
            await using (var c = _nouveau()) await new EnvoiAutomatiqueRepository(c).LibererApresEchecAsync(id!.Value);
            await using (var c = _nouveau()) Assert.Null((await c.EnvoisAutomatiques.SingleAsync(e => e.Id == id)).Cle);
        }

        [Fact]
        public async Task Template_seme_eteint_sujet_sans_prenom_support_en_variable()
        {
            await using (var c = _nouveau()) await ModelesMailSeeder.SeedAsync(c);

            await using var lu = _nouveau();
            var m = await lu.ModelesMail.SingleAsync(x => x.Code == CodeModeleMail.EssaiTempsEpuise);
            Assert.False(m.Actif);
            Assert.Equal("Votre essai Mimia est terminé", m.Sujet);
            Assert.DoesNotContain("{{", m.Sujet);
            Assert.NotEqual("Votre essai s’est-il bien passé ?", m.Sujet);
            Assert.Contains("{{lienSupport}}", m.Texte);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(m.Texte!, "Une question"));
        }
    }
}
