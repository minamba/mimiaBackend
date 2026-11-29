using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #82 (24/11/2026) : à « Et le jour juste avant mardi, c'est mercredi ? », Yann (sciences, CE1)
    /// a répondu « je ne vais pas répondre à ta place, regarde un calendrier chez toi » puis est passé aux animaux.
    /// La règle absolue « tu ne donnes jamais la réponse » était lue comme « ne dis pas si c'est juste ».
    /// Le Noyau, commun à tous les professeurs, précise désormais : dire clairement que l'idée est fausse,
    /// faire trouver ici avec un appui, ne jamais renvoyer chercher ailleurs.
    /// </summary>
    public class NoyauIdeeFausseTests
    {
        [Fact]
        public void Le_noyau_impose_de_dire_qu_une_idee_fausse_est_fausse_sans_renvoyer_ailleurs()
        {
            var noyau = PromptsPedagogiques.Noyau;
            var regle = noyau.IndexOf("Ne pas donner la réponse ne veut JAMAIS dire refuser de dire si une", StringComparison.Ordinal);
            var seconde = noyau.IndexOf("# Ta seconde règle absolue", StringComparison.Ordinal);

            Assert.True(regle > 0 && regle < seconde, "La précision doit suivre la règle absolue, avant la seconde.");
            Assert.Contains("« Non, ce n'est pas mercredi »", noyau);
            Assert.Contains("Ne le\nrenvoie jamais chercher ailleurs (calendrier, livre, parents", noyau.Replace("\r\n", "\n"));
        }
    }
}
