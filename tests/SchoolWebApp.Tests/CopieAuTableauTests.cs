using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #88 (Adam, CE1, Français, copie) : « le chat dort » (sans majuscule ni point) validé « Bien copié :
    /// « Le chat dort. » ». Juge seul, sans base ni modèle.
    /// </summary>
    public class CopieAuTableauTests
    {
        private const string Consigne88 =
            "On va s'entraîner à copier une phrase. Regarde bien le tableau :\n[ARDOISE]Le chat dort.[/ARDOISE]\n"
            + "Recopie-la exactement, avec la majuscule et le point !";

        private const string Relance88 = "Presque ! Regarde bien le dernier mot « dort » : il manque une lettre. Essaie encore.";

        private static CopieAuTableau.Verdict? Juger(string copie, params string[] prof) => CopieAuTableau.Juger(prof, copie);

        [Fact]
        public void Le_cas_du_signalement_sans_majuscule_ni_point_est_faux_apres_une_relance()
        {
            var v = Juger("le chat dort", Consigne88, Relance88);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Contains(v.Ecarts, e => e.Contains("majuscule au début"));
            Assert.Contains(v.Ecarts, e => e.Contains("le point à la fin"));
            Assert.Equal(2, v.Ecarts.Count);
            var fait = CopieAuTableau.Fait(v);
            Assert.Contains("n'est PAS juste", fait);
            Assert.Contains("bien copié", fait);
        }

        [Fact]
        public void La_premiere_copie_du_signalement_liste_les_trois_ecarts()
        {
            var v = Juger("le chat dor", Consigne88);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Equal(3, v.Ecarts.Count);
            Assert.Contains(v.Ecarts, e => e.Contains("« dor » au lieu de « dort »"));
        }

        [Theory]
        [InlineData("Le chat dort.")]
        [InlineData("Le chat dort .")]
        [InlineData("  Le  chat dort. ")]
        [InlineData("« Le chat dort. »")]
        public void Une_copie_exacte_est_juste(string copie)
        {
            var v = Juger(copie, Consigne88, Relance88);
            Assert.NotNull(v);
            Assert.True(v!.Juste);
            Assert.Contains("JUSTE", CopieAuTableau.Fait(v));
        }

        [Theory]
        [InlineData("Le chat dort", "il manque le point")]
        [InlineData("Le chat dort!", "« ! » au lieu de « . »")]
        [InlineData("le chat dort.", "majuscule au début")]
        [InlineData("Le chat dor.", "« dor » au lieu de « dort »")]
        [InlineData("Le Chat dort.", "« Chat » au lieu de « chat » (majuscule)")]
        public void Chaque_ecart_est_nomme(string copie, string ecart)
        {
            var v = Juger(copie, Consigne88);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Contains(v.Ecarts, e => e.Contains(ecart));
        }

        [Fact]
        public void Mot_manquant_ou_en_trop()
        {
            const string prof = "Recopie la phrase du tableau : [ARDOISE]Le petit chat noir dort sur le lit.[/ARDOISE]";
            Assert.Contains(Juger("Le petit chat dort sur le lit.", prof)!.Ecarts, e => e.Contains("il manque le mot « noir »"));
            Assert.Contains(Juger("Le petit chat noir dort sur le grand lit.", prof)!.Ecarts, e => e.Contains("le mot « grand » est en trop"));
        }

        [Fact]
        public void Accents_virgule_et_nom_propre()
        {
            const string prof = "Copie cette phrase dans ta zone de réponse : « Léa a été à l'école, puis à Paris. »";
            var v = Juger("Lea a ete a l'école puis a paris.", prof);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Contains(v.Ecarts, e => e.Contains("une virgule"));
            Assert.Contains(v.Ecarts, e => e.Contains("« ete » au lieu de « été » (accent)"));
            Assert.Contains(v.Ecarts, e => e.Contains("il manque la majuscule à « Paris »"));
            Assert.Contains(v.Ecarts, e => e.Contains("« Lea » au lieu de « Léa » (accent)"));
            Assert.True(Juger("Léa a été à l’école, puis à Paris.", prof)!.Juste);
        }

        [Theory]
        // Pas de consigne de copie.
        [InlineData("le chat dort", "Lis cette phrase à voix haute : [ARDOISE]Le chat dort.[/ARDOISE]")]
        // Transformation : la phrase attendue n'est pas celle du tableau.
        [InlineData("Le chat dormait.", "Recopie cette phrase en mettant le verbe au passé : [ARDOISE]Le chat dort.[/ARDOISE]")]
        [InlineData("Le chat dort.", "Recopie la phrase en corrigeant les erreurs : [ARDOISE]Le chat dor.[/ARDOISE]")]
        [InlineData("Les chats dorment.", "Recopie la phrase au pluriel : [ARDOISE]Le chat dort.[/ARDOISE]")]
        // L'élève fait autre chose.
        [InlineData("j'ai fini !", Consigne88)]
        [InlineData("c'est quoi un point ?", Consigne88)]
        [InlineData("dort", Consigne88)]
        [InlineData("", Consigne88)]
        public void Pas_de_verdict(string copie, string prof)
        {
            Assert.Null(Juger(copie, prof));
        }

        [Fact]
        public void Une_nouvelle_consigne_de_transformation_arrete_la_copie()
        {
            const string ensuite = "Bravo ! Maintenant, écris cette phrase au pluriel.";
            Assert.Null(Juger("Les chat dort.", Consigne88, ensuite));
        }

        [Fact]
        public void Une_relance_qui_parle_d_erreur_ne_coupe_pas_le_verdict()
        {
            const string relance = "Il y a encore une petite erreur, corrige ta copie : regarde le début et la fin.";
            var v = Juger("le chat dort", Consigne88, relance);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
        }

        [Fact]
        public void Un_mot_seul_sans_ponctuation_au_tableau()
        {
            const string prof = "Recopie ce mot : [ARDOISE]maison[/ARDOISE]";
            Assert.True(Juger("maison.", prof)!.Juste);
            Assert.True(Juger("maison", prof)!.Juste);
            Assert.False(Juger("maizon", prof)!.Juste);
        }
    }
}
