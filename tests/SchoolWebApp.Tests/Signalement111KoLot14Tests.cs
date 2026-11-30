using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #111 rouvert au retest du lot 14 (Adam, 30/11, API 4135be6, 1 fois sur 3) : au micro, « Sí. Hablo un poco espanol y
    /// frances. » → « ✗ « frances » : il manque un accent écrit » + « Il reste juste "frances" à corriger avec son accent… ».
    /// « frances » était une faute TAPÉE encore en attente (tableau d'une séance d'avant, « on garde frances pour plus tard »).
    /// </summary>
    public class Signalement111KoLot14Tests
    {
        private const string Es = "agent-espagnol";
        private const string Micro = "Sí. Hablo un poco espanol y frances.";

        /// <summary>Réponse du retest (pièce inj111, parties citées par Adam).</summary>
        private const string ReponseAdam =
            "¡Muy bien, Adam! [ARDOISE]\nHablo un poco español y frances.\n✗ « frances » : il manque un accent écrit\n[/ARDOISE]\n"
            + "Il reste juste \"frances\" à corriger avec son accent, comme pour \"está\" tout à l'heure. Tu me le réécris ?";

        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        /// <summary>« frances » tapé, ✗ au tableau, laissé pour plus tard ; le tableau affiché ensuite n'a plus de ✗.</summary>
        private static List<(string Role, string? Contenu)> FilFrancesEnAttente() => Fil(
            ("user", "Hablo un poco español y frances."),
            ("assistant", "Presque ! [ARDOISE]\nHablo un poco español y frances.\n✗ « frances » : il manque un accent écrit\n[/ARDOISE]\nRéécris ce mot."),
            ("user", "on garde frances pour plus tard"),
            ("assistant", "D'accord, on le garde pour plus tard. [ARDOISE]\n¿Hablas otros idiomas?\n[/ARDOISE]\n¿Hablas otros idiomas?"));

        private static string? FaitMicro(List<(string Role, string? Contenu)> fil, string message, bool micro = true)
        {
            var t = LangueEtrangereAuTour.TableauAffiche(fil);
            var prof = fil.Last(m => m.Role == "assistant").Contenu;
            return LangueEtrangereAuTour.Fait(Es, "CINQUIEME", message, prof,
                fil.Where(m => m.Role == "user").Select(m => m.Contenu), micro,
                porteurDuTableau: t.Porteur, reponsesDepuisLeTableau: t.ReponsesDepuis, fil: fil);
        }

        private static string Filtrer(MicroSansReprocheGarde garde, string sortie, int taille)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        private static MicroSansReprocheGarde GardeMicro() =>
            MicroSansReprocheGarde.Depuis(Es, Micro + "\n\n" + LangueEtrangereAuTour.RepereMicro + "]", accueil: false)!;

        // ------------------------------------------------ cause : le fait 1 bis taisait le mot en attente

        [Fact]
        public void Fait_micro_mot_en_attente_d_avant_est_dit_transcription_et_reste_en_attente()
        {
            var f = FaitMicro(FilFrancesEnAttente(), Micro)!;
            Assert.Contains("[DIT AU MICRO, PAS TAPÉ", f);
            // Avant : « frances » (en attente) retiré de la liste « transcription » sans fait 5 pour le reprendre.
            Assert.Contains("« frances »", f);
            Assert.Contains("attendait déjà une correction ÉCRITE", f);
            Assert.DoesNotContain(LangueEtrangereAuTour.RepereRedits, f);
            Assert.DoesNotContain("francés", f);
        }

        [Fact]
        public void Mot_en_attente_dit_au_micro_n_est_pas_libere()
        {
            var fil = FilFrancesEnAttente();
            Assert.Contains(LangueEtrangereAuTour.MotsEnAttente(fil, Micro), m => m.Tape == "frances");
        }

        [Fact]
        public void Fait_micro_tableau_affiche_avec_croix_redit_reste_corrige_A7()
        {
            var fil = Fil(
                ("user", "Hablo un poco español y frances."),
                ("assistant", "Presque ! [ARDOISE]\nHablo un poco español y frances.\n✗ « frances » : il manque un accent écrit\n[/ARDOISE]\nRéécris ta phrase."));
            var f = FaitMicro(fil, "Hablo un poco espanol y frances.")!;
            Assert.Contains(LangueEtrangereAuTour.RepereRedits + " « frances »", f);
        }

        [Fact]
        public void Fait_micro_correction_en_cours_liste_des_tableaux_d_avant_pas_sur_ce_message()
        {
            var fil = FilFrancesEnAttente();
            fil.Add(("user", "Mi madre esta cansada."));
            fil.Add(("assistant", "Presque ! [ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\nRéécris ta phrase."));
            var f = FaitMicro(fil, "Mi madre esta cansada y hablo frances.")!;
            Assert.Contains("Des tableaux d'avant, encore à corriger : « frances » (plus tard, à l'écrit tapé", f);
        }

        [Fact]
        public void Fait_tape_inchange_pas_de_repere_micro()
        {
            var f = FaitMicro(FilFrancesEnAttente(), Micro, micro: false)!;
            Assert.False(LangueEtrangereAuTour.MessageVenuDuMicro(f));
            Assert.Contains("[ÉCRIT DE L'ÉLÈVE", f);
        }

        // ------------------------------------------------ garantie de sortie

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Garde_retire_reproche_et_croix_d_accent_de_la_reponse_d_Adam(int taille)
        {
            var g = GardeMicro();
            var s = Filtrer(g, ReponseAdam, taille);
            Assert.DoesNotContain("accent", s);
            Assert.DoesNotContain("✗", s);
            Assert.DoesNotContain("réécris", s);
            Assert.Contains("¡Muy bien, Adam!", s);
            Assert.Contains("[ARDOISE]\nHablo un poco español y frances.\n[/ARDOISE]", s);
            Assert.Equal(3, g.Retraits);
        }

        [Theory]
        [InlineData("Te falta la tilde en « frances ». ¿Lo escribes otra vez?")]
        [InlineData("Attention, « espanol » s'écrit avec un ñ. Tape-le pour moi.")]
        [InlineData("N'oublie pas l'accent sur « está ».")]
        [InlineData("[VOIX]Il manque juste l'accent sur frances.[/VOIX]")]
        // Corpus (pire cas) : sans le mot « accent », un mot cité dont la seule faute est l'accent / le ñ.
        [InlineData("Il reste deux mots à corriger : \"frances\" et \"anos\".")]
        [InlineData("Comment tu l'écrirais avec l'accent ?")]
        [InlineData("Mira la palabra \"anos\", le falta algo en una letra.")]
        [InlineData("Regarde \"español\" sur le tableau : il lui manque quelque chose.")]
        public void Garde_retire_les_variantes_de_reproche(string reproche)
        {
            var s = Filtrer(GardeMicro(), "¡Perfecto! " + reproche + " ¿Y tu hermano?", 3);
            Assert.DoesNotContain(reproche, s);
            Assert.StartsWith("¡Perfecto!", s);
            Assert.Contains("¿Y tu hermano?", s);
        }

        [Theory]
        [InlineData("En español, la ñ se pronuncia como « gn » en francés.")]
        [InlineData("¡Muy bien! Hablas español y francés, ¡genial!")]
        // Corpus (pire cas, retirées par la 1re version) : des VALIDATIONS ou une explication, pas des reproches.
        [InlineData("\"Mi madre está cansada hoy\", maintenant tout est correct : l'accent sur \"está\" et \"cansada\" bien accordé au féminin.")]
        [InlineData("Attends, Adam, bonne nouvelle pour ces deux phrases : \"Esta casa es grande\" et \"Tengo esta lista de palabras\" sont toutes les deux correctes, sans accent !")]
        [InlineData("[ARDOISE]\nMi coche es rojo.\n✗ « la coche » : regarde le genre\n[/ARDOISE]")]
        [InlineData("[RAPPORT]Corriger frances (accent manquant)[/RAPPORT]")]
        public void Garde_laisse_passer_ce_qui_n_est_pas_un_reproche_d_accent(string texte)
        {
            var g = GardeMicro();
            Assert.Equal(texte, Filtrer(g, texte, 4));
            Assert.Equal(0, g.Retraits);
        }

        [Fact]
        public void Garde_jamais_de_message_muet()
        {
            var s = Filtrer(GardeMicro(), "Il manque l'accent sur « frances ». Tu me le réécris ?", 5);
            Assert.Contains("Te he entendido.", s);
        }

        [Fact]
        public void Garde_inactive_sur_un_message_tape_ou_a_l_accueil_ou_hors_espagnol()
        {
            Assert.Null(MicroSansReprocheGarde.Depuis(Es, Micro, accueil: false));
            Assert.Null(MicroSansReprocheGarde.Depuis(Es, Micro + "\n\n[DIT AU MICRO]", accueil: true));
            Assert.Null(MicroSansReprocheGarde.Depuis("agent-anglais", Micro + "\n\n[DIT AU MICRO]", accueil: false));
        }

        [Fact]
        public void Tous_les_reperes_du_micro_sont_reconnus_et_eteignent_FormeJusteGarde()
        {
            Assert.True(LangueEtrangereAuTour.MessageVenuDuMicro("x\n\n" + SchoolWebApp.Api.Services.Voix.ReponseDiteAuMicro.Texte));
            var seulRedit = Micro + "\n\n[CORRECTION EN COURS AU TABLEAU … " + LangueEtrangereAuTour.RepereRedits + " « frances » …]";
            Assert.True(LangueEtrangereAuTour.MessageVenuDuMicro(seulRedit));
            // Avant : la garde des formes justes jugeait la transcription comme un écrit tapé.
            Assert.Null(FormeJusteGarde.Depuis(Es, [], seulRedit, accueil: false));
        }
    }
}
