using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #116 (lot 12, Lucía, 3e) : accueil qui reprend « Mi madre esta cansada hoy. ✗ « esta » », puis l'élève tape
    /// « Hola Lucía. Quiero trabajar ser y estar. Mi madre es cansada hoy. ». Le fait 5 disait « Encore à corriger : « esta »,
    /// redemande-le » : Lucía citait « esta cansada hoy » (qu'il n'avait pas écrit) et ne relevait pas « es ».
    /// </summary>
    public class Bug116EspagnolTests
    {
        private const string Es = "agent-espagnol";

        private const string Accueil =
            "[TABLEAU_EFFACE]\n\n[ES]¡Hola Adam! Me alegro de verte otra vez.[/ES]\n\n[ARDOISE]\nMi madre esta cansada hoy.\n"
            + "✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n\n[ES]Antes de empezar algo nuevo, mira esta frase: ya "
            + "corregimos el acuerdo femenino, pero falta todavía una cosa en \"esta\". Recuerda: \"esta\" sin acento significa "
            + "\"cette\", y \"está\" con acento es el verbo \"il/elle est\". Aquí hablamos del verbo, ¿qué le falta?[/ES]";

        private const string Message116 = "Hola Lucía. Quiero trabajar ser y estar. Mi madre es cansada hoy.";

        private static string? FaitApresAccueil(string message, bool micro = false)
        {
            var fil = new List<(string Role, string? Contenu)> { ("assistant", Accueil) };
            var t = LangueEtrangereAuTour.TableauAffiche(fil);
            return LangueEtrangereAuTour.Fait(Es, "TROISIEME", message, Accueil, [], micro,
                porteurDuTableau: t.Porteur, reponsesDepuisLeTableau: t.ReponsesDepuis, fil: fil);
        }

        [Fact]
        public void Cas116_le_mot_remplace_est_juge_dans_sa_nouvelle_phrase()
        {
            var f = FaitApresAccueil(Message116)!;
            Assert.Contains("À la place de « esta », il a écrit « es »", f);
            Assert.Contains("« Mi madre es cansada hoy. »", f);
            Assert.DoesNotContain("Encore à corriger par lui : « esta »", f);
            Assert.DoesNotContain("está", f);
            Assert.DoesNotContain(LangueEtrangereAuTour.ToutCorrige, f);
        }

        [Fact]
        public void Cas116_au_micro_aussi()
        {
            var f = FaitApresAccueil("Mi madre es cansada hoy", micro: true)!;
            Assert.Contains("À la place de « esta », il a écrit « es »", f);
            Assert.DoesNotContain("está", f);
        }

        [Fact]
        public void Mot_garde_tel_quel_reste_a_corriger()
        {
            var f = FaitApresAccueil("Mi madre esta cansado hoy.")!;
            Assert.Contains("Encore à corriger par lui : « esta »", f);
            Assert.DoesNotContain("À la place de", f);
        }

        [Fact]
        public void Voisin_aussi_change_le_mot_remplace_est_vu()
        {
            var f = FaitApresAccueil("Mi madre es cansado hoy.")!;
            Assert.Contains("À la place de « esta », il a écrit « es »", f);
        }

        [Fact]
        public void Forme_juste_tout_corrige()
        {
            var f = FaitApresAccueil("Mi madre está cansada hoy.")!;
            Assert.Contains(LangueEtrangereAuTour.ToutCorrige, f);
            Assert.DoesNotContain("À la place de", f);
        }

        [Fact]
        public void Autre_phrase_sans_rapport_pas_de_remplacement()
        {
            var f = FaitApresAccueil("Mi padre es francés.")!;
            Assert.DoesNotContain("À la place de", f);
            Assert.Contains("Encore à corriger par lui : « esta »", f);
        }

        [Fact]
        public void Remplacement_seul_sans_voisins_pas_vu()
        {
            // « es » seul (3 mots ou moins) : pas de phrase à aligner, comportement d'avant.
            var f = FaitApresAccueil("es")!;
            Assert.DoesNotContain("À la place de", f);
        }

        [Fact]
        public void Forme_juste_inconnue_du_code_pas_de_remplacement()
        {
            // ✗ « es » posé par le professeur : le code ne connaît pas sa forme juste, « esta » peut être le bon mot.
            const string prof = "[ARDOISE]\nMi madre es cansada hoy.\n✗ « es » : no es el verbo correcto aquí\n[/ARDOISE]\n¿Ser o estar?";
            foreach (var micro in new[] { true, false })
            {
                var f = LangueEtrangereAuTour.Fait(Es, "TROISIEME", "Mi madre esta cansado hoy.", prof, null, micro)!;
                Assert.DoesNotContain("À la place de", f);
            }
        }

        [Fact]
        public void MotALaPlace_alignement()
        {
            var tableau = "Mi madre esta cansada hoy.\n✗ « esta » : il manque un accent écrit";
            Assert.Equal(("es", "Mi madre es cansada hoy."), LangueEtrangereAuTour.MotALaPlace("esta", tableau, Message116));
            Assert.Null(LangueEtrangereAuTour.MotALaPlace("esta", tableau, "Mi madre esta cansada hoy."));
            Assert.Null(LangueEtrangereAuTour.MotALaPlace("esta", tableau, "Mi madre está cansada hoy."));
            Assert.Null(LangueEtrangereAuTour.MotALaPlace("esta", tableau, "Mi padre es francés."));
        }
    }
}
