using SchoolWebApp.Api.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Lot 9 : croisement de #95 (indice sans réponse, tableau imposé, f3b48ff) et de #111/#94 (esta/estas/estan relevés
    /// au clavier, transcription au micro jamais comptée fausse, 52352fc + 9dd7845 + 1547930), même fichier.
    /// </summary>
    public class Lot9Croisement95Et111Tests
    {
        private const string Agent = "agent-espagnol";
        private const string Phrase = "Mi casa esta cerca del colegio y mis padres estan en Madrid.";

        private static string? Fait(string message, bool auMicro) =>
            LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", message, null, null, auMicro);

        [Fact]
        public void Tape_en_5e_esta_et_estan_relevees_avec_indice_sans_la_forme_juste()
        {
            var f = Fait(Phrase, auMicro: false)!;
            Assert.Contains("[ÉCRIT DE L'ÉLÈVE", f);
            Assert.Contains("✗ « esta » : il manque un accent écrit", f);
            Assert.Contains("✗ « estan » : il manque un accent écrit", f);
            Assert.Contains("EXACTEMENT ces lignes", f);
            Assert.DoesNotContain("DIT AU MICRO, PAS TAPÉ", f);
            foreach (var juste in new[] { "está", "están", "Están", "Está" })
                Assert.DoesNotContain(juste, f);
        }

        [Fact]
        public void Meme_phrase_au_micro_aucune_faute_ni_ligne_croix()
        {
            var f = Fait(Phrase, auMicro: true)!;
            Assert.Contains("[DIT AU MICRO, PAS TAPÉ", f);
            Assert.Contains("ce n'est PAS une faute de l'élève", f);
            Assert.DoesNotContain("[ÉCRIT DE L'ÉLÈVE", f);
            Assert.DoesNotContain("✗", f);
            Assert.DoesNotContain("EXACTEMENT ces lignes", f);
        }

        [Fact]
        public void Lista_nom_tape_pas_de_faute_esta_et_tableau_sans_reponse()
        {
            // 1547930 : « esta lista de palabras » = nom, pas le verbe ; seul « espanol » reste relevé, sans « español ».
            var f = Fait("Mira esta lista de palabras en espanol.", auMicro: false)!;
            Assert.DoesNotContain("« esta »", f);
            Assert.Contains("✗ « espanol » : il manque un signe sur une lettre", f);
            Assert.DoesNotContain("español", f);
        }
    }
}
