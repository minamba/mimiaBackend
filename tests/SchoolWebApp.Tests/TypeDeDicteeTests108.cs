using SchoolWebApp.Api.Services;
using SchoolWebApp.Domain.Models;
using DomainMessage = SchoolWebApp.Domain.Models.Message;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #108 (Adam, CE1, Français) : une demande de copie au tableau ou de mots contraires lançait une
    /// dictée. Rappel du tour seul, sans base ni modèle.
    /// </summary>
    public class TypeDeDicteeTests108
    {
        private static Eleve Ce1() => new() { Age = 7, NiveauCycle = "Primaire" };

        // Liste des dictées archivées telle que ChatViewModelBuilder.ListeDicteesAsync l'ajoute au message du tour.
        private const string Liste =
            "\n\n[Ses dictées archivées dans cette matière, de la plus récente à la plus ancienne. Pour en remettre une "
            + "au tableau — texte et copie d'origine, erreurs numérotées —, écris [DICTEE_AU_TABLEAU]n°[/DICTEE_AU_TABLEAU] :\n"
            + "- n° 41 — 24/11/2026 — « Dictée de mots » — en attente de correction\n"
            + "- n° 40 — 23/11/2026 — « Dictée de 5 mots du CE1 » — corrigée]";

        private static readonly DomainMessage[] Historique =
        {
            new() { Role = "assistant", Contenu = "On reprend d'abord la correction de ta dictée du 24 sur 11 : comment écrirais-tu « chat » ?" },
        };

        [Fact]
        public void Cas1_LaListeDesDicteesNeVautPasChoixEtLaDicteeEstRemise()
        {
            var rappel = TypeDeDictee.Rappel(Ce1(), true, Historique,
                "On verra la dictée après. Écris-moi une petite phrase au tableau, je vais la recopier." + Liste);

            Assert.DoesNotContain("DICTÉE DE MOTS CHOISIE", rappel);
            Assert.Contains("PAS DE DICTÉE MAINTENANT", rappel);
        }

        [Fact]
        public void LaListeSeuleNeVautPasChoix()
        {
            // Sans remise à plus tard : rappel générique (la question mots/phrases), jamais « ton message est la dictée ».
            var rappel = TypeDeDictee.Rappel(Ce1(), true, Historique, "On refait une dictée ?" + Liste);

            Assert.DoesNotContain("CHOISIE", rappel);
            Assert.Contains("MOTS OU PHRASES", rappel);
        }

        [Fact]
        public void Cas2_AutreExerciceDemande_RappelDitQueCeNEstPasUneDictee()
        {
            var rappel = TypeDeDictee.Rappel(Ce1(), true, Historique, "rue. Après, les mots contraires, s'il te plaît.");

            Assert.DoesNotContain("CHOISIE", rappel);
            Assert.Contains("mots contraires à l'oral", rappel);
            Assert.Contains("n'est PAS une dictée", rappel);
        }

        [Theory]
        [InlineData("Je voudrais faire une dictée de mots")]
        [InlineData("Dicte-moi 3 mots")]
        public void SesPropresMotsValentToujoursChoix(string message)
        {
            Assert.Contains("DICTÉE DE MOTS CHOISIE", TypeDeDictee.Rappel(Ce1(), true, Historique, message + Liste));
        }

        [Fact]
        public void LeFaitDeLEcranValentToujoursChoix()
        {
            var message = "Une dictée de mots.\n[DICTÉE DE MOTS : il a choisi une dictée de MOTS. Écris-la dans ton prochain message.]";
            Assert.Contains("DICTÉE DE MOTS CHOISIE", TypeDeDictee.Rappel(Ce1(), true, Historique, message));
        }

        [Theory]
        [InlineData("On verra la dictée après.", true)]
        [InlineData("Non, pas une dictée. Tu me donnes un mot et je te dis son contraire.", true)]
        [InlineData("La dictée plus tard, d'abord une phrase au tableau.", true)]
        [InlineData("On fait une dictée ?", false)]
        [InlineData("Après la dictée, on fera les contraires.", false)]
        [InlineData("Oui, une dictée !", false)]
        [InlineData("Non, pas une dictée de phrases, une dictée de mots.", false)]
        [InlineData("Pas de dictée de mots, une dictée de phrases", false)]
        public void RemetLaDictee(string message, bool attendu)
        {
            Assert.Equal(attendu, TypeDeDictee.RemetLaDictee(message));
        }

        [Theory]
        [InlineData("Non, pas une dictée de phrases, une dictée de mots.")]
        [InlineData("Pas de dictée de mots, une dictée de phrases")]
        public void UnTypeNommeParLaNegative_LeRappelNeRefusePasLaDictee(string message)
        {
            Assert.DoesNotContain("PAS DE DICTÉE MAINTENANT", TypeDeDictee.Rappel(Ce1(), true, Historique, message));
        }

        [Fact]
        public void SansFaits_RetireLesCrochetsImbriques()
        {
            Assert.Equal("a   b", TypeDeDictee.SansFaits("a [x [y] « Dictée de mots » z] b"));
        }
    }
}
