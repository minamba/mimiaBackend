using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Dal.Seed;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LES ÉPREUVES MANQUANTES DU BAC PRO 2027 — tâche 2026-12-08-1915 (Slimane/Omar, mail examens). Annexe V du
    /// calendrier MENE2622686N : maths et physique-chimie sur ordinateur du 24 mai au 4 juin, LVA le 3 juin. Vrais
    /// semeurs sur une base en mémoire, puis le vrai dépôt.
    /// </summary>
    public class ExamensEpreuvesManquantesTests
    {
        private static readonly string[] Nouvelles = ["BAC_PRO_2027_MATHS", "BAC_PRO_2027_PHYSIQUE_CHIMIE", "BAC_PRO_2027_LVA"];

        private static async Task<Func<ContexteEnMemoire>> BaseSemeeAsync()
        {
            var fabrique = ContexteEnMemoire.Fabrique();
            await using var db = fabrique();
            await ReferentielSeeder.SeedAsync(db);
            await ExamenSeeder.SeedAsync(db);
            await CalendrierExamensSeeder.SeedAsync(db);
            return fabrique;
        }

        [Fact]
        public async Task BacPro_voit_maths_physique_et_lva_avec_leurs_dates_officielles()
        {
            var fabrique = await BaseSemeeAsync();
            await using var db = fabrique();

            var bacPro = await new ExamenRepository(db).GetPreparationExamenAsync(1, "TERMINALE_PRO");

            Assert.NotNull(bacPro);
            Assert.Equal("BAC_PRO_2027", bacPro!.Code);
            Assert.Equal(
                ["BAC_PRO_2027_FRANCAIS", "BAC_PRO_2027_HG_EMC", "BAC_PRO_2027_PSE", "BAC_PRO_2027_ECO_DROIT",
                 "BAC_PRO_2027_ECO_GESTION", "BAC_PRO_2027_MATHS", "BAC_PRO_2027_PHYSIQUE_CHIMIE", "BAC_PRO_2027_LVA"],
                bacPro.Epreuves.Select(e => e.Code));

            var dates = bacPro.Epreuves.ToDictionary(e => e.Code, e => e.DateOfficielle);

            foreach (var code in new[] { "BAC_PRO_2027_MATHS", "BAC_PRO_2027_PHYSIQUE_CHIMIE" })
            {
                var d = dates[code]!;
                Assert.Equal("PERIODE", d.Nature);
                Assert.Equal(new DateTime(2027, 5, 24), d.DateEpreuve);
                Assert.Equal(new DateTime(2027, 6, 4), d.DateFin);
                Assert.Equal(new TimeSpan(8, 0, 0), d.HeureDebut);
                Assert.Null(d.HeureFin);
            }

            var lva = dates["BAC_PRO_2027_LVA"]!;
            Assert.Equal("JOUR", lva.Nature);
            Assert.Equal(new DateTime(2027, 6, 3), lva.DateEpreuve);
            Assert.Equal(new TimeSpan(8, 0, 0), lva.HeureDebut);
            Assert.Equal(new TimeSpan(9, 0, 0), lva.HeureFin);

            // Les quatre écrits d'avant gardent leurs dates.
            Assert.Equal(new DateTime(2027, 6, 8), dates["BAC_PRO_2027_FRANCAIS"]!.DateEpreuve);
            Assert.Equal(new DateTime(2027, 6, 9), dates["BAC_PRO_2027_HG_EMC"]!.DateEpreuve);
            Assert.Equal(new DateTime(2027, 6, 14), dates["BAC_PRO_2027_PSE"]!.DateEpreuve);
            Assert.Equal(new DateTime(2027, 6, 15), dates["BAC_PRO_2027_ECO_DROIT"]!.DateEpreuve);

            // L'élève en CCF sait que ces dates ne le convoquent pas.
            Assert.Contains(bacPro.NotesControleContinu, n => n.Contains("CCF") && n.Contains("épreuve ponctuelle"));
        }

        [Fact]
        public async Task Le_controle_des_cartes_ne_signale_rien_sur_les_nouvelles_epreuves()
        {
            var fabrique = await BaseSemeeAsync();
            await using var db = fabrique();

            var bacPro = (await new ExamenRepository(db).VerifierAsync()).Single(v => v.Code == "BAC_PRO_2027");

            foreach (var code in Nouvelles)
            {
                var carte = bacPro.Epreuves.Single(e => e.Code == code);
                Assert.True(carte.Problemes.Count == 0, $"{code} : {string.Join(" | ", carte.Problemes)}");
            }
        }

        [Theory]
        [InlineData("TROISIEME")]
        [InlineData("TROISIEME_PREPA")]
        [InlineData("PREMIERE")]
        [InlineData("TERMINALE")]
        public async Task Les_autres_classes_ne_changent_pas(string classe)
        {
            var fabrique = await BaseSemeeAsync();
            await using var db = fabrique();

            var examen = await new ExamenRepository(db).GetPreparationExamenAsync(1, classe);

            Assert.NotNull(examen);
            Assert.DoesNotContain(examen!.Epreuves, e => Nouvelles.Contains(e.Code));
            Assert.NotEqual("BAC_PRO_2027", examen.Code);
            // Tâche 2150 : aucune de leurs épreuves n'est marquée ponctuelle.
            Assert.DoesNotContain(examen.Epreuves, e => e.Ponctuelle);
        }

        /// <summary>
        /// Tâche 2026-12-08-2150 : l'API marque les trois épreuves ponctuelles, et elles seules, pour que le front
        /// les sorte du bandeau de session (qui redevient le 8 juin, français) et les annonce sur leur carte.
        /// </summary>
        [Fact]
        public async Task BacPro_seules_les_trois_epreuves_ponctuelles_sont_marquees()
        {
            var fabrique = await BaseSemeeAsync();
            await using var db = fabrique();

            var bacPro = await new ExamenRepository(db).GetPreparationExamenAsync(1, "TERMINALE_PRO");

            Assert.Equal(Nouvelles, bacPro!.Epreuves.Where(e => e.Ponctuelle).Select(e => e.Code));

            // Sans elles, la première épreuve datée est le français du mardi 8 juin 2027.
            var premiere = bacPro.Epreuves
                .Where(e => !e.Ponctuelle && e.DateOfficielle is not null)
                .OrderBy(e => e.DateOfficielle!.DateEpreuve)
                .First();
            Assert.Equal("BAC_PRO_2027_FRANCAIS", premiere.Code);
            Assert.Equal(new DateTime(2027, 6, 8), premiere.DateOfficielle!.DateEpreuve);
        }
    }
}
