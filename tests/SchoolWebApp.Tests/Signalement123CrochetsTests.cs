using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #123 (Adam, CE1, lot 16) : « [On reste sur la lecture, Adam, on regarde la phrase ensuite !] » affiché
    /// dans la bulle et lu à voix haute. Une phrase entre crochets perd ses crochets ; un fait recopié est retiré.
    /// </summary>
    public class Signalement123CrochetsTests
    {
        // Message EXACT du fil (fil-lot16-ce1-lecture1.txt, 18:20:51).
        private const string Exact =
            "[On reste sur la lecture, Adam, on regarde la phrase ensuite !]\n\n"
            + "Léa, dans l'histoire, c'est le prénom qui est écrit juste là, au début du texte.\n\n"
            + "Regarde bien le tableau : comment s'écrit le mot « noir » dans la deuxième phrase ?";

        private static string EnFlux(string texte, int taille)
        {
            var f = new ApartesInternes.Filtre();
            var sortie = new System.Text.StringBuilder();
            for (var i = 0; i < texte.Length; i += taille)
                sortie.Append(f.Passer(texte.Substring(i, Math.Min(taille, texte.Length - i))));
            return sortie.Append(f.Terminer()).ToString();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Ko123_message_exact_sans_crochets_en_flux(int taille)
        {
            var sortie = EnFlux(Exact, taille);
            Assert.DoesNotContain("[", sortie);
            Assert.DoesNotContain("]", sortie);
            Assert.StartsWith("On reste sur la lecture, Adam, on regarde la phrase ensuite !\n\nLéa, dans l'histoire", sortie);
            Assert.Equal(sortie, ApartesInternes.Retirer(Exact));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Fait_recopie_retire_en_entier(int taille)
        {
            var texte = "[Vérifié par l'application : sa réponse est FAUSSE, dis-le dès ton premier mot.] Non, regarde encore le tableau.";
            Assert.Equal("Non, regarde encore le tableau.", EnFlux(texte, taille));
            Assert.Equal("Non, regarde encore le tableau.", ApartesInternes.Retirer(texte));
        }

        [Theory]
        [InlineData("[ARDOISE]\nLe chat de Léa\n\nLéa a un petit chat.\n[/ARDOISE]\nLis-moi la première phrase.")]
        [InlineData("Répète : [ES]Hola, ¿cómo estás hoy, amigo?[/ES]")]
        [InlineData("[DICTEE]Le chat dort sur le lit.[/DICTEE]")]
        [InlineData("[DICTEE_CORRIGEE]\ntitre: Dictée\netat: corrigee\ndicte:\ncopie:\nremarque: Très bien.\n[/DICTEE_CORRIGEE]")]
        [InlineData("[ARDOISE]\njoyeux → [ ]\ngrand → [ ]\n[/ARDOISE]")]
        [InlineData("Souligne le sujet : [Le petit chat] dort.")]       // pas une phrase (pas de point dedans)
        [InlineData("Lis : [Le chat dort.]")]                           // moins de 4 mots
        [InlineData("[le chat dort sur le lit.]")]                       // minuscule : pas une phrase du prof
        [InlineData("[On reste sur la lecture, Adam")]                  // jamais fermé
        [InlineData("Écris [une phrase\navec un saut de ligne.]")]
        [InlineData("[FIN_SEANCE]")]
        public void Rien_d_autre_ne_bouge(string texte)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
                Assert.Equal(texte, EnFlux(texte, taille));
            Assert.Equal(texte, CrochetsDeRegie.Retirer(texte));
        }

        [Fact]
        public void Juger()
        {
            Assert.False(CrochetsDeRegie.Juger("[On reste sur la lecture, Adam, on regarde la phrase ensuite !]"));
            Assert.True(CrochetsDeRegie.Juger("[Vérifié par l'application : sa réponse est juste.]"));
            Assert.True(CrochetsDeRegie.Juger("[Sa réponse est FAUSSE, dis-le clairement.]"));
            Assert.Null(CrochetsDeRegie.Juger("[ARDOISE]"));
            Assert.Null(CrochetsDeRegie.Juger("[Le chat dort.]"));
        }
    }
}
