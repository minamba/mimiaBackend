using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #95 KO lot 11 v2 (CORRIGER d'Omar) : <see cref="FormeJusteGarde"/> supprimait des phrases légitimes (« ¿Hablas español
    /// en casa? » disparaissait après un 1er indice, « ¿Cómo está tu hermano? » aussi). Désormais : jamais de phrase supprimée,
    /// jamais de question retirée, un mot gardé seulement quand il sert de CORRECTION du ✗ ; libéré après deux essais ratés
    /// (règle du prompt « forme juste après sa trouvaille ou deux essais ratés ») ; tout corrigé (#104) → forme juste + règle.
    /// </summary>
    public class Signalement95KoLot11V2Tests
    {
        private const string ProfEspanol =
            "Casi. [ARDOISE]\nHablo un poco espanol.\n✗ « espanol » : il manque un signe sur une lettre\n[/ARDOISE]\n¿Qué le falta?";

        private const string ProfEsta =
            "Casi. [ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n¿Qué le falta a esta palabra?";

        private const string ProfEstais =
            "Casi, Adam. [ARDOISE]\n¿Dónde estais?\n✗ « estais » : il manque un accent écrit\n[/ARDOISE]\n¿Qué le falta a esta palabra?";

        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        // ------------------------------------------------ phrases sans rapport avec le ✗ : jamais touchées

        [Theory]
        [InlineData(10_000)]
        [InlineData(1)]
        public void Omar_dime_en_espanol_et_hablas_espanol_en_casa_intacts(int taille)
        {
            var garde = FormeJusteGarde.Pour(Fil(("user", "Hablo un poco espanol."), ("assistant", ProfEspanol)), "Vale.")!;
            const string sortie = "¡Muy bien! Dime en español cómo te llamas. ¿Hablas español en casa?";
            Assert.Equal(sortie, Filtrer(garde, sortie, taille));
            Assert.Equal(0, garde.Remplacements);
        }

        [Fact]
        public void Omar_como_esta_tu_hermano_intact_avec_esta_en_attente()
        {
            var garde = FormeJusteGarde.Pour(Fil(("user", "Mi madre esta cansada."), ("assistant", ProfEsta)), "Vale.")!;
            Assert.Equal(["esta"], garde.MotsGardes);
            const string sortie = "Muy bien. ¿Cómo está tu hermano?";
            Assert.Equal(sortie, Filtrer(garde, sortie, 3));
        }

        [Fact]
        public void Omar_trois_phrases_avec_espanol_toutes_gardees()
        {
            var garde = FormeJusteGarde.Pour(Fil(("user", "Hablo un poco espanol."), ("assistant", ProfEspanol)), "Vale.")!;
            const string sortie = "Hablas muy bien español. ¿Estudias español en el colegio? Me encanta el español, Adam.";
            Assert.Equal(sortie, Filtrer(garde, sortie, 10_000));
        }

        [Fact]
        public void Explication_ser_estar_avec_esta_en_attente_phrases_sans_rapport_intactes()
        {
            var garde = FormeJusteGarde.Pour(Fil(("user", "Mi madre esta cansada."), ("assistant", ProfEsta)), "No entiendo ser y estar.")!;
            const string sortie = "Te explico. «Ser» es para lo que eres siempre: soy alto. «Estar» es para un estado: hoy estoy cansado. "
                + "¿Cómo está tu madre hoy?";
            Assert.Equal(sortie, Filtrer(garde, sortie, 7));
        }

        [Fact]
        public void Banc_cas_E_exemple_cite_de_plusieurs_mots_intact()
        {
            // Sortie réelle du banc (cas E) : la phrase d'exemple disparaissait derrière « Regarde encore « esta » ».
            var garde = FormeJusteGarde.Pour(Fil(("user", "Mi madre esta cansada."), ("assistant", ProfEsta)), "Je ne comprends pas ser et estar.")!;
            const string sortie = "\"estar\" sert pour un état. Par exemple \"estoy contento\", \"el libro está en la mesa\".";
            Assert.Equal(sortie, Filtrer(garde, sortie, 4));
        }

        [Fact]
        public void Sa_phrase_corrigee_citee_reste_une_correction()
        {
            var garde = FormeJusteGarde.Pour(Fil(("user", "Mi madre esta cansada hoy."), ("assistant", ProfEsta)), "Vale.")!;
            Assert.StartsWith("Regarde encore « esta »", Filtrer(garde, "On écrit « Mi madre está cansada hoy ». ¿Seguimos?", 10_000));
        }

        [Fact]
        public void Fait_du_tour_dit_les_mots_des_tableaux_d_avant_restants_et_deja_corriges()
        {
            const string profTrois = "Muy bien. [ARDOISE]\nMe yamo Adam. Hablo un poco espanol y frances.\n✗ « yamo » : ce son ne s'écrit pas avec un « y » ici\n"
                + "✗ « espanol » : il manque un signe sur une lettre\n✗ « frances » : il manque un accent écrit\n[/ARDOISE]\nTu peux me réécrire ces mots ?";
            var fil = Fil(("user", "Me yamo Adam. Hablo un poco espanol y frances."), ("assistant", profTrois),
                ("user", "Me llamo Adam. Hablo un poco español."), ("assistant", "Bien. ¿Y francés?"),
                ("user", "Mi madre esta cansada."), ("assistant", ProfEsta));
            var (porteur, depuis) = LangueEtrangereAuTour.TableauAffiche(fil);
            var fait = LangueEtrangereAuTour.Fait("agent-espagnol", "5E", "Mi madre esta cansada.", ProfEsta, null, false, false, porteur, depuis, fil)!;
            Assert.Contains("Encore à corriger par lui : « esta »", fait);
            Assert.Contains("Des tableaux d'avant, encore à corriger : « frances ».", fait);
            Assert.Contains("Déjà corrigés par lui, ne les redemande plus : « yamo », « espanol ».", fait);

            // Accueil (banc, cas B) : le [RAPPORT] d'avant disait encore « Corriger yamo, espanol, frances ».
            var accueil = LangueEtrangereAuTour.Fait("agent-espagnol", "5E", null, ProfEsta, null, false, true, null, null, fil)!;
            Assert.Contains("Il lui restait à corriger : « frances », « esta »", accueil);
            Assert.Contains("Déjà corrigés par lui, ne les redemande plus : « yamo », « espanol ».", accueil);
        }

        // ------------------------------------------------ correction : jamais de phrase vide, jamais de question retirée

        [Theory]
        [InlineData(10_000)]
        [InlineData(1)]
        public void Deux_phrases_de_correction_la_2e_recoit_la_forme_tapee_jamais_videe(int taille)
        {
            var garde = FormeJusteGarde.Pour(Fil(("user", "Mi madre esta cansada."), ("assistant", ProfEsta)), "Mi madre esta cansada.")!;
            const string sortie = "On écrit « está » avec un accent. C'est « está », comme estar. Allez !";
            var filtre = Filtrer(garde, sortie, taille);
            Assert.Equal("Regarde encore « esta » : il manque un accent écrit. C'est « esta », comme estar. Allez !", filtre);
        }

        [Fact]
        public void Question_de_correction_jamais_retiree_forme_tapee_remise()
        {
            var garde = FormeJusteGarde.Pour(Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais)), "¿Dónde estais?")!;
            var filtre = Filtrer(garde, "Casi. ¿Ves que se escribe «estáis»? Inténtalo.", 4);
            Assert.Equal("Casi. ¿Ves que se escribe «estais»? Inténtalo.", filtre);
        }

        [Fact]
        public void Ko1_citation_bloquee_question_suivante_gardee()
        {
            var garde = FormeJusteGarde.Pour(Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais)), "Mi madre esta cansada.")!;
            var filtre = Filtrer(garde, "Es la misma palabra que \"estáis\". ¿Y tú, dónde estáis ahora?", 10_000);
            Assert.StartsWith("Regarde encore « estais » : il manque un accent écrit.", filtre);
            Assert.EndsWith("¿Y tú, dónde estáis ahora?", filtre);
        }

        // ------------------------------------------------ deux essais ratés → la forme juste peut être donnée

        [Fact]
        public void Un_seul_essai_rate_le_mot_reste_garde()
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais));
            var garde = FormeJusteGarde.Pour(fil, "¿Dónde estais?");
            Assert.NotNull(garde);
            Assert.Contains("estais", garde!.MotsGardes);
        }

        [Fact]
        public void Deux_essais_rates_le_mot_est_libere()
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais), ("user", "¿Dónde estais?"), ("assistant", ProfEstais));
            var garde = FormeJusteGarde.Pour(fil, "¿Dónde estàis?");
            const string sortie = "Se escribe «estáis», con tilde en la a. [ARDOISE]\n¿Dónde estáis?\nestar : vosotros\n[/ARDOISE]";
            Assert.Equal(sortie, garde is null ? sortie : Filtrer(garde, sortie, 5));
        }

        [Fact]
        public void Demande_explicite_apres_deux_essais_la_reponse_passe()
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais), ("user", "¿Dónde estais?"), ("assistant", ProfEstais),
                ("user", "Donde estais"), ("assistant", ProfEstais));
            Assert.Empty(FormeJusteGarde.Pour(fil, "je n'y arrive pas, dime la respuesta")!.MotsGardes);
        }

        [Fact]
        public void Demande_explicite_apres_un_seul_essai_encore_un_indice()
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais), ("user", "¿Dónde estais?"), ("assistant", ProfEstais));
            var garde = FormeJusteGarde.Pour(fil, "je n'y arrive pas, dime la respuesta")!;
            Assert.Equal(["estais"], garde.MotsGardes);
            Assert.StartsWith("Regarde encore « estais »", Filtrer(garde, "On écrit « estáis ». ¿Seguimos?", 10_000));
        }

        [Fact]
        public void Accueil_jamais_libere_nouvelle_seance_on_recherche()
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais), ("user", "¿Dónde estais?"), ("assistant", ProfEstais),
                ("user", "Donde estais"), ("assistant", "On y reviendra la prochaine fois."));
            Assert.Equal(["estais"], FormeJusteGarde.Pour(fil, null)!.MotsGardes);
        }

        // ------------------------------------------------ #104 : tout corrigé → forme juste + règle passent

        [Fact]
        public void Tout_corrige_104_forme_juste_et_regle_passent()
        {
            var fil = Fil(("user", "Mi madre esta cansada."), ("assistant", ProfEsta));
            Assert.Empty(FormeJusteGarde.Pour(fil, "Mi madre está cansada.")!.MotsGardes);
            Assert.Empty(FormeJusteGarde.Depuis("agent-espagnol", null, "Mi madre está cansada.", false)!.MotsGardes);
            var (porteur, depuis) = LangueEtrangereAuTour.TableauAffiche(fil);
            var fait = LangueEtrangereAuTour.Fait("agent-espagnol", "5E", "Mi madre está cansada.", ProfEsta, null, false, false, porteur, depuis)!;
            Assert.Contains(LangueEtrangereAuTour.ToutCorrige, fait);
            // La forme juste + la règle que ce fait demande au tableau sortent intactes (pas de garde).
            const string sortie = "¡Muy bien, Adam! [ARDOISE]\nMi madre está cansada.\nestar : un état passager\n[/ARDOISE]\n¿Seguimos?";
            Assert.Equal(sortie, FormeJusteGarde.Pour(fil, "Mi madre está cansada.") is { } g ? Filtrer(g, sortie, 3) : sortie);
        }
    }
}
