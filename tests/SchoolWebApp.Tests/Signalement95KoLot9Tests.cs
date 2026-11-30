using SchoolWebApp.Api.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #95 KO lot 9 (retest Adam 30/11, 5e, Lucía) : la forme juste était encore donnée avant la tentative de l'élève —
    /// « complète avec "francés" » (mot oublié dans sa correction), accueil « On repart sur "¿Dónde estáis?" ? »,
    /// « Es la misma palabra que antes, "está" » (micro). Les faits du code ne contiennent plus ces formes justes et
    /// nomment les mots restants tels que l'élève les a écrits.
    /// </summary>
    public class Signalement95KoLot9Tests
    {
        private const string Agent = "agent-espagnol";

        private const string ProfCroix = "Bonne phrase, Adam !\n\n[ARDOISE]\nMe yamo Adam.\nHablo un poco espanol y frances.\n"
            + "✗ « yamo » : ce son ne s'écrit pas avec un « y » ici\n✗ « espanol » : il manque un signe sur une lettre\n"
            + "✗ « frances » : il manque un accent écrit\n[/ARDOISE]\n\nTu peux me réécrire ces mots corrigés ?";

        private const string ProfEstais = "Presque !\n\n[ARDOISE]\n¿Dónde estais?\n✗ « estais » : il manque un accent écrit\n"
            + "[/ARDOISE]\n\nRegarde bien ce mot : qu'est-ce qui lui manque ?";

        [Fact]
        public void Cas1_mot_oublie_dans_la_correction_est_cite_tel_qu_il_l_a_ecrit()
        {
            var f = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", "Me llamo Adam. Hablo un poco español.", ProfCroix,
                null, ditAuMicro: false) ?? "";
            Assert.Contains("CORRECTION EN COURS", f);
            Assert.Contains("Encore à corriger par lui : « frances »", f);
            Assert.DoesNotContain("francés", f);
            Assert.DoesNotContain("« yamo »", f);
            Assert.DoesNotContain("« espanol »", f);
        }

        [Fact]
        public void Mots_encore_a_corriger_suit_ce_qu_il_a_reecrit()
        {
            Assert.Equal(new[] { "frances" },
                LangueEtrangereAuTour.MotsEncoreACorriger(ProfCroix, "Me llamo Adam. Hablo un poco español."));
            Assert.Equal(new[] { "yamo", "espanol", "frances" },
                LangueEtrangereAuTour.MotsEncoreACorriger(ProfCroix, "Je ne sais pas."));
            Assert.Empty(LangueEtrangereAuTour.MotsEncoreACorriger(ProfCroix, "Me llamo Adam. Hablo un poco español y francés."));
            Assert.Empty(LangueEtrangereAuTour.MotsEncoreACorriger("Très bien !", "Hablo francés."));
        }

        // Tableau d'Adam (esmic 07:40) : la faute sur « esta » dépend du mot qui suit (verbe estar, #111/#94).
        private const string ProfEsta = "Presque !\n\n[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n"
            + "[/ARDOISE]\n\nRegarde bien ce mot : qu'est-ce qui lui manque ?";

        [Fact]
        public void Mots_encore_a_corriger_esta_forme_juste_cherchee_dans_la_phrase_du_tableau()
        {
            Assert.Empty(LangueEtrangereAuTour.MotsEncoreACorriger(ProfEsta, "Mi madre está cansada."));
            Assert.Equal(new[] { "esta" }, LangueEtrangereAuTour.MotsEncoreACorriger(ProfEsta, "Mi madre esta cansada."));
            Assert.Equal(new[] { "esta" },
                LangueEtrangereAuTour.MotsEncoreACorriger(ProfEsta, "Esta casa es grande. Tengo esta lista de palabras."));
        }

        [Fact]
        public void Cas3_tape_esta_corrige_le_fait_ne_redemande_pas_esta()
        {
            var f = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", "Mi madre está cansada.", ProfEsta, null, ditAuMicro: false) ?? "";
            Assert.DoesNotContain("Encore à corriger par lui", f);
        }

        [Fact]
        public void Cas2_accueil_nomme_estais_sans_l_accent()
        {
            var f = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", null, ProfEstais, null, ditAuMicro: false, accueil: true) ?? "";
            Assert.Contains("REPRISE DE SÉANCE", f);
            Assert.Contains("Il lui restait à corriger : « estais »", f);
            Assert.DoesNotContain("estáis", f);
        }

        [Fact]
        public void Cas3_micro_mi_madre_esta_cansada_ne_donne_pas_esta_accentue()
        {
            var micro = LangueEtrangereAuTour.VenuDuMicro(true, null);
            var f = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", "Mi madre esta cansada.", null, null, micro) ?? "";
            Assert.Contains("DIT AU MICRO, PAS TAPÉ", f);
            Assert.Contains("« esta »", f);
            Assert.Contains("ne lui demande pas de les réécrire (ni maintenant ni plus tard)", f);
            Assert.DoesNotContain("está", f);
        }

        [Fact]
        public void Cas3_tape_mot_deja_corrige_avant_n_est_pas_redonne()
        {
            var f = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", "Mi madre esta cansada.", ProfEstais, null, ditAuMicro: false) ?? "";
            Assert.Contains("même si ce mot a déjà été corrigé plus tôt", f);
            Assert.Contains("✗ « esta »", f);
            Assert.DoesNotContain("está", f);
        }

        [Fact]
        public void Coche_question_fait_chercher_l_article()
        {
            var f = LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", "la voiture, en espagnol, c'est bien la coche ?", null, null,
                ditAuMicro: false) ?? "";
            Assert.Contains("fais-le chercher", f);
            Assert.DoesNotContain("el coche", f);
            Assert.DoesNotContain("corrige l'article", f);
        }
    }
}
