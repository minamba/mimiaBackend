using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// CAMPAGNE D'ESPAGNOL D'ADAM (29/11/2026), signalements #94, #95, #97, #98, #99 : le bloc commun
    /// « LangueEtrangereEcriteEtParlee » est donné à TOUTES les langues étrangères (pas au français), une seule
    /// fois, après le socle ; la spécialité d'espagnol ne contient plus les formes fautives relevées.
    /// </summary>
    public class LangueEtrangereEcriteEtParleeTests
    {
        private const string Titre = "## Une réponse TAPÉE dans la langue se juge à son orthographe";

        [Theory]
        [InlineData("agent-espagnol")]
        [InlineData("agent-llcer-espagnol")]
        [InlineData("agent-anglais")]
        [InlineData("agent-llcer-anglais")]
        [InlineData("agent-amc")]
        [InlineData("agent-allemand")]
        [InlineData("agent-italien")]
        [InlineData("agent-chinois")]
        [InlineData("agent-arabe")]
        public void Toute_langue_etrangere_recoit_le_bloc_une_fois(string agent)
        {
            var specialite = PromptsPedagogiques.Specialite(agent);
            var premier = specialite.IndexOf(Titre, StringComparison.Ordinal);

            Assert.True(premier > 0, $"{agent} : bloc absent");
            Assert.Equal(-1, specialite.IndexOf(Titre, premier + 1, StringComparison.Ordinal));
            // Les cinq défauts sont couverts.
            Assert.Contains("## Ne donne pas la réponse avant qu'il l'ait cherchée", specialite);
            Assert.Contains("## Une question sur un mot : oui ou non d'abord", specialite);
            Assert.Contains("## La part de la langue étrangère monte avec la classe", specialite);
            Assert.Contains("## Ta propre langue est juste", specialite);
            // Le bloc vient APRÈS la règle de reconstruction de la langue (il la précise).
            Assert.True(premier > specialite.IndexOf("ne se traduit pas vers le français", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("agent-francais")]
        [InlineData("agent-maths")]
        [InlineData("agent-histoire-geo")]
        [InlineData(null)]
        public void Le_francais_et_les_autres_matieres_ne_le_recoivent_pas(string? agent)
        {
            Assert.DoesNotContain(Titre, PromptsPedagogiques.Specialite(agent));
        }

        [Fact]
        public void La_specialite_d_espagnol_n_ecrit_plus_les_formes_fautives_relevees_par_Adam()
        {
            var espagnol = PromptsEspagnol.Specialite;

            Assert.DoesNotContain("ceta", espagnol);
            Assert.DoesNotContain("prétérito", espagnol);
            Assert.DoesNotContain("fuí", espagnol);
            Assert.Contains("la zeta", espagnol);
            Assert.Contains("el pretérito indefinido", espagnol);
        }
    }
}
