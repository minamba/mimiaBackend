using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #89 : l'élève renvoie son texte après avoir corrigé UNE faute, le professeur écrit la version propre
    /// à sa place et dit « C'est tout juste maintenant ! » alors que quatre fautes restent. Le rappel part quand le
    /// message est une nouvelle version du précédent, et seulement là (aucun jeton ajouté ailleurs).
    /// </summary>
    public class NouvelleVersionDuTexteTests
    {
        [Theory]
        // Le cas du signalement : « et » → « est », le reste inchangé.
        [InlineData("le chat se reveil et il mange sa pâté. il est content",
                    "le chat se reveil et il mange sa pâté. il et content")]
        // Accents et majuscules retouchés : toujours son texte.
        [InlineData("Le chat se réveille et il mange sa pâtée. Il est content.",
                    "le chat se reveil et il mange sa pâté. il est content")]
        // Un fait accroché par l'application n'empêche pas de reconnaître le texte.
        [InlineData("le chat se reveil et il mange sa pâté. il est content [Écrit au clavier]",
                    "le chat se reveil et il mange sa pâté. il et content")]
        // En anglais aussi (portée générique).
        [InlineData("Last weekend I went to the park with my friend.",
                    "Last weekend I go to the park with my frend.")]
        public void Une_nouvelle_version_de_son_texte_recoit_le_rappel(string message, string precedent)
        {
            Assert.True(NouvelleVersionDuTexte.Concerne(message, precedent));
        }

        [Theory]
        // Réponse courte : ReponseCourte s'en occupe.
        [InlineData("il est content", "le chat se reveil et il mange sa pâté. il et content")]
        // Un autre texte, sans rapport.
        [InlineData("Le chien court dans le jardin avec sa balle rouge.",
                    "le chat se reveil et il mange sa pâté. il et content")]
        // Une question, même longue et proche : ce n'est pas un texte à relire.
        [InlineData("le chat se reveil et il mange sa pâté, c'est juste ?",
                    "le chat se reveil et il mange sa pâté. il et content")]
        // Premier message : rien à comparer.
        [InlineData("le chat se reveil et il mange sa pâté. il et content", null)]
        // La suite de son histoire (nouvelles phrases) : pas une version retouchée.
        [InlineData("Ensuite le chat va dormir sur le canapé du salon toute la nuit.",
                    "le chat se reveil et il mange sa pâté. il est content")]
        public void Autre_message_ne_recoit_rien(string message, string? precedent)
        {
            Assert.False(NouvelleVersionDuTexte.Concerne(message, precedent));
        }

        private const string Retouche = "le chat se reveil et il mange sa pâté. il est content";
        private const string Precedent = "le chat se reveil et il mange sa pâté. il et content";

        // #89 v2 (Ismail) : une copie au tableau semblable au message précédent est déjà jugée par le code (#88).
        [Fact]
        public void Copie_au_tableau_deja_jugee_ne_recoit_pas_le_rappel()
        {
            Assert.True(NouvelleVersionDuTexte.Concerne(Retouche, Precedent, exercicesTypeEnJeu: false, copieDejaJugee: false));
            Assert.False(NouvelleVersionDuTexte.Concerne(Retouche, Precedent, exercicesTypeEnJeu: false, copieDejaJugee: true));
        }

        // #89 v2 (Ismail) : en exercices type (#90), pas de verdict sur une réponse tapée.
        [Fact]
        public void Exercice_type_ne_recoit_pas_le_rappel()
        {
            Assert.False(NouvelleVersionDuTexte.Concerne(Retouche, Precedent, exercicesTypeEnJeu: true, copieDejaJugee: false));
        }
    }
}
