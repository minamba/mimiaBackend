using SchoolWebApp.Api.Services;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #102 (Adam, 5e, 29/11/2026) : deux séances d'espagnol au clavier ont noté
    /// « Prononcer à l'espagnole… » (Phonologie) et « Se présenter » (Expression orale).
    /// Sans preuve d'oral, ces domaines ne sont plus proposés à l'observateur.
    /// </summary>
    public class OralNonProuveTests
    {
        private static List<CompetenceCandidate> Candidates() =>
        [
            new() { Code = "ES_5E_EO_PRESENTER", Domaine = "Expression orale" },
            new() { Code = "ES_5E_PHONO_SONS", Domaine = "Phonologie" },
            new() { Code = "ES_5E_CO_CONSIGNES", Domaine = "Compréhension de l'oral" },
            new() { Code = "ES_5E_EE_ECRIRE", Domaine = "Expression écrite" },
            new() { Code = "ES_5E_LEX", Domaine = null },
        ];

        [Fact]
        public void Au_clavier_ni_prononciation_ni_expression_orale()
        {
            var codes = ObservateurCompetencesService.CandidatesObservables(Candidates(), oralProuve: false)
                .Select(c => c.Code).ToList();

            Assert.DoesNotContain("ES_5E_EO_PRESENTER", codes);
            Assert.DoesNotContain("ES_5E_PHONO_SONS", codes);
            // Écouter n'est pas parler : la compréhension de l'oral reste observable.
            Assert.Contains("ES_5E_CO_CONSIGNES", codes);
            Assert.Contains("ES_5E_EE_ECRIRE", codes);
            Assert.Contains("ES_5E_LEX", codes);
        }

        [Fact]
        public void Oral_prouve_tout_reste()
        {
            Assert.Equal(5, ObservateurCompetencesService.CandidatesObservables(Candidates(), oralProuve: true).Count);
        }

        [Theory]
        [InlineData("Phonologie", true)]
        [InlineData(" expression orale ", true)]
        [InlineData("Compréhension de l'oral", false)]
        [InlineData("Oral", false)]
        [InlineData(null, false)]
        public void Domaines_qui_exigent_d_entendre_l_eleve(string? domaine, bool attendu)
        {
            Assert.Equal(attendu, ObservateurCompetencesService.ExigeOral(domaine));
        }
    }
}
