using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Dal.Seed;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LA 3E PRÉPA-MÉTIERS PASSE LE BREVET (Min's, 08/12/2026 : « faut le mettre absolument ») — tâche
    /// 2026-12-08-1758. Les vrais semeurs (référentiel, examens, dates officielles) sur une base en mémoire, puis le
    /// vrai dépôt, pour les quatre cas figés : 3e prépa-métiers → la section du brevet, avec ses dates de juin 2027 ;
    /// 3e → inchangée ; 4e → rien ; 1re et terminale → leur bac, pas le brevet.
    /// </summary>
    public class Brevet3ePrepaMetiersTests
    {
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
        public async Task TroisiemePrepaMetiers_voit_la_preparation_au_brevet_avec_ses_dates_2027()
        {
            var fabrique = await BaseSemeeAsync();
            await using var db = fabrique();
            var repo = new ExamenRepository(db);

            var prepa = await repo.GetPreparationExamenAsync(1, "TROISIEME_PREPA");
            var troisieme = await repo.GetPreparationExamenAsync(1, "TROISIEME");

            Assert.NotNull(prepa);
            Assert.Equal("DNB_2027", prepa!.Code);
            Assert.Equal("Préparation au brevet", prepa.TitreSection);
            Assert.Equal(2027, prepa.Session);

            // Les mêmes quatre écrits que la 3e (français, maths, histoire-géographie-EMC, sciences)…
            Assert.Equal(
                troisieme!.Epreuves.Select(e => e.Code),
                prepa.Epreuves.Select(e => e.Code));
            Assert.Equal(
                ["DNB_2027_FRANCAIS", "DNB_2027_MATHS", "DNB_2027_HG_EMC", "DNB_2027_SCIENCES"],
                prepa.Epreuves.Select(e => e.Code));

            // … avec leurs dates officielles de juin 2027, identiques à celles de la 3e.
            var datesPrepa = prepa.Epreuves.Select(e => e.DateOfficielle?.DateEpreuve).ToList();
            var datesTroisieme = troisieme.Epreuves.Select(e => e.DateOfficielle?.DateEpreuve).ToList();
            Assert.Equal(datesTroisieme, datesPrepa);
            Assert.All(datesPrepa, d => Assert.True(d is { Year: 2027, Month: 6 }, $"date attendue en juin 2027 : {d}"));
        }

        [Theory]
        [InlineData("QUATRIEME")]
        [InlineData("CINQUIEME")]
        public async Task Les_classes_sans_examen_ne_voient_toujours_rien(string classe)
        {
            var fabrique = await BaseSemeeAsync();
            await using var db = fabrique();

            Assert.Null(await new ExamenRepository(db).GetPreparationExamenAsync(1, classe));
        }

        [Theory]
        [InlineData("PREMIERE")]
        [InlineData("TERMINALE")]
        public async Task Premiere_et_terminale_gardent_leur_bac(string classe)
        {
            var fabrique = await BaseSemeeAsync();
            await using var db = fabrique();

            var examen = await new ExamenRepository(db).GetPreparationExamenAsync(1, classe);

            Assert.NotNull(examen);
            Assert.StartsWith("BAC", examen!.Code);
        }
    }
}
