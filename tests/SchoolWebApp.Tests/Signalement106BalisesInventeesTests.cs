using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #106 (Adam, 30/11/2026, CE2, dictée de phrases) — « [TYPE_SUPPORT] », balise inventée par Adrien sur le
    /// modèle de [TYPE_DICTEE], s'affichait dans une bulle et partait à la synthèse vocale. Aucun appel au modèle.
    /// </summary>
    public class Signalement106BalisesInventeesTests
    {
        // Le message enregistré relevé par Adam (bloc abrégé).
        private const string MessageAdam =
            "D'accord, super ! Tu l'écris sur ton cahier ou au clavier ?\n[TYPE_SUPPORT]\n\n[DICTEE]Le chat dort.[/DICTEE]";

        private const string Attendu =
            "D'accord, super ! Tu l'écris sur ton cahier ou au clavier ?\n\n[DICTEE]Le chat dort.[/DICTEE]";

        private static string ParFlux(string texte, int taille)
        {
            var filtre = new ApartesInternes.Filtre();
            var sortie = string.Empty;
            for (var i = 0; i < texte.Length; i += taille)
            {
                sortie += filtre.Passer(texte.Substring(i, Math.Min(taille, texte.Length - i)));
            }

            return sortie + filtre.Terminer();
        }

        [Fact]
        public void Le_texte_enregistre_et_relu_perd_la_balise_inventee()
        {
            Assert.Equal(Attendu, ApartesInternes.Retirer(MessageAdam));
            Assert.Equal(Attendu, BalisesInventees.Retirer(MessageAdam, out var n));
            Assert.Equal(1, n);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(7)]
        [InlineData(500)]
        public void Le_flux_ecran_et_voix_perd_la_balise_quelle_que_soit_la_coupe(int taille)
        {
            Assert.Equal(Attendu, ParFlux(MessageAdam, taille));
        }

        [Theory]
        [InlineData("[TYPE_DICTEE] Tu veux une dictée de mots ou une dictée de phrases ?")]
        [InlineData("[DICTEE]Le chat dort.[/DICTEE]")]
        [InlineData("[SUPPORT_ECRIT] Tu l'écris où ?")]
        [InlineData("Range [T] et [TYPE] ; [TYPE_] ; [TYPE_x] ; [[DICTEE]x[/DICTEE]")]
        [InlineData("Une balise jamais fermée [TYPE_SUPP")]
        [InlineData("(3 + 4) × 2 = 14")]
        public void Le_reste_ne_bouge_pas(string texte)
        {
            Assert.Equal(texte, ApartesInternes.Retirer(texte));
            foreach (var taille in new[] { 1, 2, 5, 500 }) Assert.Equal(texte, ParFlux(texte, taille));
        }

        [Fact]
        public void Une_balise_inventee_en_tete_part_avec_son_blanc()
        {
            Assert.Equal("Tu veux écrire où ?", ApartesInternes.Retirer("[TYPE_SUPPORT] Tu veux écrire où ?"));
            Assert.Equal("Tu veux écrire où ?", ParFlux("[TYPE_CHOIX_SUPPORT] Tu veux écrire où ?", 1));
        }
    }
}
