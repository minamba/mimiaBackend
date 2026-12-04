using System.Text;
using SchoolWebApp.Api.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #63 ROUVERT et #126 (retest lot 16, Adam, CP, Maths, Nora, 30/11/2026 20h03). Messages EXACTS du fil
    /// fil-lot16-cp-maths.txt (pièces des signalements #63 et #126).
    /// </summary>
    public class Signalement63Lot16Tests
    {
        private const string Accueil = "[TABLEAU_EFFACE]\n\nSalut Adam !\n\nOn reprend là où on s'était arrêtés.\n\n[ARDOISE]\n79, 80, 81, ...\n[/ARDOISE]\n\nNouveau défi : dis-moi le nombre juste après 85.";
        private const string Apres62 = "Bien sûr, Adam !\n\n[ARDOISE]\n61, 62, 63, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 62.";

        private static string Flux(Func<string?, string> passer, Func<string> terminer, string texte, int taille)
        {
            var sortie = new StringBuilder();
            for (var i = 0; i < texte.Length; i += taille)
                sortie.Append(passer(texte.Substring(i, Math.Min(taille, texte.Length - i))));
            sortie.Append(terminer());
            return sortie.ToString();
        }

        private static string Tableau(string texte, int taille)
        {
            var f = new CalculAuTableau.SuiteSansReponseAuTableau();
            return Flux(f.Passer, f.Terminer, texte, taille);
        }

        // ───────── #126 : le tableau ne montre pas la réponse ─────────

        [Theory]
        [InlineData("[ARDOISE]\n79, 80, 81, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 80.", "79, 80, ...")]
        [InlineData("Avec plaisir, Adam !\n\n[ARDOISE]\n44, 45, 46, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 45.", "44, 45, ...")]
        [InlineData(Apres62, "61, 62, ...")]
        [InlineData("D'accord, on continue la suite des nombres.\n\n[ARDOISE]\n8, 9, 10, ...\n[/ARDOISE]\n\nQu'est-ce qui vient après 9 ?", "8, 9, ...")]
        [InlineData("[ARDOISE]\n78, 79, 80, 81, 82…\n[/ARDOISE]\nEt après 80 ?", "78, 79, 80, …")]
        public void Ko126_la_reponse_sort_du_tableau(string texte, string tableau)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
            {
                var s = Tableau(texte, taille);
                Assert.Contains("[ARDOISE]\n" + tableau + "\n[/ARDOISE]", s);
                Assert.Equal(texte[texte.IndexOf("[/ARDOISE]", StringComparison.Ordinal)..], s[s.IndexOf("[/ARDOISE]", StringComparison.Ordinal)..]);
            }
        }

        [Theory]
        [InlineData("Oui, bravo Adam, c'est bien 10 !\n\n[ARDOISE]\n9, 10, 11, ...\n[/ARDOISE]\n\nEt après 11, qu'est-ce qui vient ?")]
        [InlineData(Accueil)]
        [InlineData("[ARDOISE]\n79, 80, 81\n[/ARDOISE]\n\nDis-moi le nombre juste après 80.")]
        [InlineData("[ARDOISE]\n79, 80, 81, ...\n[/ARDOISE]\n\nQu'est-ce qui vient juste avant 80 ?")]
        [InlineData("[ARDOISE]\n8 + 3 = ?\n[/ARDOISE]\n\nCombien ça fait ?")]
        [InlineData("Compte avec moi : 1, 2, 3... jusqu'à 10 !")]
        [InlineData("[ARDOISE]\n10, 20, 30, ...\n[/ARDOISE]\n\nQu'est-ce qui vient après 20 ?")]
        public void Contre_cas_le_tableau_ne_change_pas(string texte)
        {
            foreach (var taille in new[] { 1, 7, 5000 }) Assert.Equal(texte, Tableau(texte, taille));
        }

        [Fact]
        public void Ko126_apres_la_coupe_le_juge_relit_une_seule_question()
        {
            var brut = "D'accord Adam, on y revient tout de suite !\n\n[ARDOISE]\n79, 80, 81, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 80.";
            Assert.Null(CalculAuTableau.Juger(new[] { brut }, "81"));
            var coupe = Tableau(brut, 5000);
            Assert.Equal(CalculAuTableau.Jugement.Juste, CalculAuTableau.Juger(new[] { coupe }, "81")?.Jugement);
            Assert.Equal(CalculAuTableau.Jugement.Faux, CalculAuTableau.Juger(new[] { coupe }, "82")?.Jugement);
        }
    }
}
