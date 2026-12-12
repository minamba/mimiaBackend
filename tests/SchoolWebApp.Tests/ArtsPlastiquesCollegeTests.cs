using SchoolWebApp.Api.Services.Prompts;
using SchoolWebApp.Dal.Seed.Referentiels;
using SchoolWebApp.Dal.Seed.Referentiels.Generale;
using SchoolWebApp.Domain.Models;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Arts plastiques ouverts au COLLÈGE (Min's, 12/12/2026) : obligatoires de la 6e à
    /// la 3e, rien en seconde, spécialité seulement en 1re et terminale.
    /// Bornes semées : 6 à 12 (ReferentielSeeder).
    /// </summary>
    public class ArtsPlastiquesCollegeTests
    {
        private const string Code = "ARTS_PLASTIQUES";
        private const int Min = 6, Max = 12;

        private static bool Ouvert(string niveau, int rang, params string[] specialites) =>
            VoiesScolaires.EstAuProgramme(Code, Min, Max, niveau, rang, false, specialites);

        // Cas 1 : 6e, 5e, 4e, 3e — sans rien cocher.
        [Theory]
        [InlineData("SIXIEME", 6)]
        [InlineData("CINQUIEME", 7)]
        [InlineData("QUATRIEME", 8)]
        [InlineData("TROISIEME", 9)]
        public void College_apparait_sans_case(string niveau, int rang) =>
            Assert.True(Ouvert(niveau, rang));

        // Cas 2 : CP à CM2.
        [Theory]
        [InlineData("CP", 1)]
        [InlineData("CE1", 2)]
        [InlineData("CE2", 3)]
        [InlineData("CM1", 4)]
        [InlineData("CM2", 5)]
        public void Primaire_n_apparait_pas(string niveau, int rang) =>
            Assert.False(Ouvert(niveau, rang));

        // Cas 3 : seconde (générale et pro), même si la liste porte le code.
        [Theory]
        [InlineData("SECONDE")]
        [InlineData("SECONDE_PRO")]
        public void Seconde_n_apparait_pas(string niveau)
        {
            Assert.False(Ouvert(niveau, 10));
            Assert.False(Ouvert(niveau, 10, Code));
            Assert.Contains(niveau, VoiesScolaires.NiveauxExclus(Code));
        }

        // Cas 4 et 5 : 1re/Tle générale, avec et sans la spécialité.
        [Theory]
        [InlineData("PREMIERE", 11)]
        [InlineData("TERMINALE", 12)]
        public void Lycee_specialite_seulement(string niveau, int rang)
        {
            Assert.True(Ouvert(niveau, rang, Code));
            Assert.False(Ouvert(niveau, rang));
            Assert.False(Ouvert(niveau, rang, "SES"));
        }

        // Cas 5 bis : 1re/Tle techno et pro, comme avant (pas de spécialité générale).
        [Theory]
        [InlineData("PREMIERE_STMG", 11)]
        [InlineData("TERMINALE_PRO", 12)]
        public void Lycee_hors_generale_rien(string niveau, int rang) =>
            Assert.False(Ouvert(niveau, rang, Code));

        // Cas 6 : 3e prépa-métiers (rang 9) — comme SVT et toute matière du collège.
        [Fact]
        public void Troisieme_prepa_comme_les_autres_matieres_du_college()
        {
            Assert.True(Ouvert("TROISIEME_PREPA", 9));
            Assert.Equal(
                VoiesScolaires.EstAuProgramme("SVT", 1, 12, "TROISIEME_PREPA", 9),
                Ouvert("TROISIEME_PREPA", 9));
        }

        // Cas 4 : le lycée reste intact, le collège a ses 50 lignes, sans collision.
        [Fact]
        public void Referentiel_college_50_lignes_6e_3e_et_lycee_85_intact()
        {
            var college = ReferentielArtsPlastiquesCollege.Competences;
            Assert.Equal(50, college.Length);
            Assert.All(college, c => Assert.Contains(c.Niveau, new[] { "SIXIEME", "CINQUIEME", "QUATRIEME", "TROISIEME" }));
            Assert.All(college, c => Assert.StartsWith("ARTS_", c.Code));

            var lycee = ReferentielArtsVisuels.ARTSPLA1.Concat(ReferentielArtsVisuels.ARTSPLAT).ToArray();
            Assert.Equal(85, lycee.Length);

            var tous = lycee.Concat(college).Select(c => c.Code).ToList();
            Assert.Equal(tous.Count, tous.Distinct().Count());
        }

        // Le texte de Jeanne : collège seulement pour le cycle « College ».
        [Fact]
        public void Prompt_college_pour_le_college_lycee_inchange()
        {
            var college = PromptsPedagogiques.Specialite("agent-arts-plastiques", "College");
            var lycee = PromptsPedagogiques.Specialite("agent-arts-plastiques", "Lycee");

            Assert.Contains("les arts plastiques au collège", college);
            Assert.Contains("l'oral du brevet", college);
            Assert.Contains("photo de sa production", college);
            Assert.DoesNotContain("Coefficient 16", college);

            Assert.Equal(PromptsPedagogiques.Specialite("agent-arts-plastiques"), lycee);
            Assert.Contains("la spécialité arts, arts plastiques", lycee);

            // Les autres professeurs ne changent pas avec le cycle.
            Assert.Equal(PromptsPedagogiques.Specialite("agent-svt"), PromptsPedagogiques.Specialite("agent-svt", "College"));
            Assert.Equal(PromptsPedagogiques.Specialite("agent-histoire-arts"), PromptsPedagogiques.Specialite("agent-histoire-arts", "College"));
        }
    }
}
