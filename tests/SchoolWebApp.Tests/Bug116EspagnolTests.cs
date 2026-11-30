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

        // ---- v2 (verdict d'Omar) ----

        private static string? FaitSous(string ardoise, string message)
        {
            var prof = "[ARDOISE]\n" + ardoise + "\n[/ARDOISE]\n[ES]¿Qué cambia?[/ES]";
            var fil = new List<(string Role, string? Contenu)> { ("assistant", prof) };
            var t = LangueEtrangereAuTour.TableauAffiche(fil);
            return LangueEtrangereAuTour.Fait(Es, "TROISIEME", message, prof, [], false,
                porteurDuTableau: t.Porteur, reponsesDepuisLeTableau: t.ReponsesDepuis, fil: fil);
        }

        private const string TableauFrances = "Hablo un poco espanol y frances.\n✗ « frances » : il manque un accent écrit";
        private const string TableauNino = "El nino esta en casa.\n✗ « nino » : il manque le tilde";
        private const string TableauCansado = "Mi madre está cansado hoy.\n✗ « cansado » : accorde avec madre";

        [Theory]
        [InlineData("Quiero trabajar ser y estar.")]
        [InlineData("miércoles y sábado.")]
        [InlineData("On y va ?")]
        [InlineData("Hablo un poco espanol y el examen esta cerca.")]
        public void V2_mot_outil_ou_fin_de_phrase_ne_suffit_pas(string message)
        {
            Assert.Null(LangueEtrangereAuTour.MotALaPlace("frances", TableauFrances, message));
            var f = FaitSous(TableauFrances, message)!;
            Assert.DoesNotContain("À la place de", f);
            Assert.Contains("Encore à corriger par lui : « frances »", f);
        }

        [Fact]
        public void V2_article_el_ne_suffit_pas()
        {
            const string message = "Hablo un poco espanol y el examen esta cerca.";
            Assert.Null(LangueEtrangereAuTour.MotALaPlace("nino", TableauNino, message));
            var f = FaitSous(TableauNino, message)!;
            Assert.DoesNotContain("À la place de", f);
            Assert.Contains("Encore à corriger par lui : « nino »", f);
        }

        [Fact]
        public void V2_phrase_apres_deux_points_en_francais()
        {
            var f = FaitApresAccueil("Je sais pas encore la date. Interroge-moi directement s'il te plaît. Ma réponse : Mi madre es cansada hoy.")!;
            Assert.Contains("À la place de « esta », il a écrit « es »", f);
            Assert.Contains("« Mi madre es cansada hoy. »", f);
        }

        [Fact]
        public void V2_mot_oublie_n_est_pas_un_remplacement()
        {
            Assert.Null(LangueEtrangereAuTour.MotALaPlace("esta", "Mi madre esta cansada hoy.", "Mi madre cansada hoy."));
        }

        [Fact]
        public void V2_un_mot_ajoute_est_tolere()
        {
            Assert.Equal(("es", "Mi madre es muy cansada hoy."),
                LangueEtrangereAuTour.MotALaPlace("esta", "Mi madre esta cansada hoy.", "Mi madre es muy cansada hoy."));
        }

        [Theory]
        [InlineData("Mi madre parece cansada hoy.", "esta", "parece")]
        [InlineData("Mi madre está enferma hoy.", "cansado", "enferma")]
        public void V2_variante_juste_texte_neutre(string message, string tape, string mot)
        {
            var f = tape == "esta" ? FaitApresAccueil(message)! : FaitSous(TableauCansado, message)!;
            Assert.Contains($"À la place de « {tape} », il a écrit « {mot} » : juge ce mot dans SA nouvelle phrase.", f);
            Assert.Contains("Ligne ✗ seulement pour une faute certaine ; une variante juste se valide.", f);
            Assert.DoesNotContain("pas la forme attendue", f);
            Assert.DoesNotContain("dont celui qu'il a mis à la place", f);
            // Règle #95 : aucune forme juste écrite (« está » pour esta, « cansada » pour cansado).
            Assert.DoesNotContain(tape == "esta" ? "está" : "cansada", f);
        }
    }
}
