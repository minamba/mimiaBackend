using SchoolWebApp.Api.Services;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// « CHOISIR MON CHAPITRE » (30/11/2026) : le message envoyé par la fenêtre se relit côté serveur (chapitre exact),
    /// et le détecteur de changement d'exercice le reconnaît (il ferme l'exercice tenu par le code). Le message est le
    /// jumeau de src/lib/choixDuChapitre.js.
    /// </summary>
    public class ChoixDuChapitreTests
    {
        [Theory]
        [InlineData("Les fractions")]
        [InlineData("Écrire et comparer des nombres décimaux")]
        [InlineData("Le passé composé : accord avec être")]
        public void Le_message_se_relit(string chapitre)
        {
            Assert.Equal(chapitre, ChoixDuChapitre.Lire(ChoixDuChapitre.Message(chapitre)));
        }

        [Fact]
        public void Le_message_est_celui_du_front()
        {
            Assert.Equal("Je change de chapitre : je veux travailler sur « Les fractions ».",
                ChoixDuChapitre.Message("  Les fractions "));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Je veux travailler sur les fractions")]
        [InlineData("On peut changer de chapitre ?")]
        public void Un_message_ordinaire_n_est_pas_un_choix(string? message)
        {
            Assert.Null(ChoixDuChapitre.Lire(message));
        }

        [Fact]
        public void Le_detecteur_de_changement_le_reconnait()
        {
            Assert.Equal(ChangementDExercice.Nature.Changer,
                ChangementDExercice.Lire(ChoixDuChapitre.Message("Les fractions")));
        }

        [Fact]
        public void Le_fait_nomme_le_chapitre_et_interdit_de_redemander()
        {
            var fait = ChoixDuChapitre.Fait("Les fractions");
            Assert.Contains("« Les fractions »", fait);
            Assert.Contains("Ne lui demande PAS", fait);
        }
    }
}
