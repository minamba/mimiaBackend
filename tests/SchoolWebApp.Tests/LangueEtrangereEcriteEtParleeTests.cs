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

        /// <summary>
        /// #104 (Adam, espagnol 3e et seconde) : phrase fausse au tableau sans marque, tableau figé sur l'ancien
        /// exercice, conjugaison dite mais jamais écrite, « on garde ta phrase au tableau pour la prochaine fois ».
        /// Toutes les langues étrangères reçoivent la règle, une fois ; le français et les autres matières non.
        /// </summary>
        [Theory]
        [InlineData("agent-espagnol")]
        [InlineData("agent-anglais")]
        [InlineData("agent-allemand")]
        [InlineData("agent-llcer-espagnol")]
        public void Le_tableau_marque_la_faute_et_suit_le_cours(string agent)
        {
            const string Section = "## Le tableau suit le cours : faute marquée, forme juste, règle en cours";
            var specialite = PromptsPedagogiques.Specialite(agent);
            var debut = specialite.IndexOf(Section, StringComparison.Ordinal);

            Assert.True(debut > 0, $"{agent} : section absente");
            Assert.Equal(-1, specialite.IndexOf(Section, debut + 1, StringComparison.Ordinal));
            var section = specialite[debut..specialite.IndexOf("## Une question sur un mot", debut, StringComparison.Ordinal)];
            // 1) la faute est marquée, sans la forme juste, tant qu'il cherche ;
            Assert.Contains("✗ « es » : ce n'est pas le bon verbe ici", section);
            // 2) puis la forme juste remplace la sienne ;
            Assert.Contains("JUSTE remplace la sienne au tableau", section);
            // 3) la conjugaison expliquée s'écrit au tableau ;
            Assert.Contains("fuisteis", section);
            // 4) un nouvel exercice ou texte remplace le tableau, sauf le texte d'une dictée ;
            Assert.Contains("remplace le tableau DANS LE MESSAGE", section);
            Assert.Contains("le texte d'une dictée, qui n'y va jamais", section);
            // 5) jamais de promesse de « garder » une phrase au tableau.
            Assert.Contains("Ne dis JAMAIS « je garde ta phrase au tableau pour la prochaine", section);
            // L'interdit « pas de tableau complet du verbe » renvoie à la règle (il ne dure que pendant la recherche).
            Assert.Contains("voir plus bas « Le tableau suit", specialite);
        }

        [Theory]
        [InlineData("agent-francais")]
        [InlineData("agent-maths")]
        public void Le_francais_et_les_maths_n_ont_pas_la_section_tableau_des_langues(string agent)
        {
            Assert.DoesNotContain("## Le tableau suit le cours", PromptsPedagogiques.Specialite(agent));
        }
    }
}
