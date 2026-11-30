using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #95 KO lot 11 (retest d'Adam 30/11 09h50-10h03, Lucía, 5e) : forme juste donnée avant la tentative (« Es la misma
    /// palabra que "estáis" », accueil « On repart sur "llamo", "español" et "francés" ? ») et « Me llamo Adam. Hablo un poco
    /// español. » plus reconnu (« trois mots qui attendent », tableau figé). Garantie par le code : <see cref="FormeJusteGarde"/>.
    /// </summary>
    public class Signalement95KoLot11Tests
    {
        private const string Agent = "agent-espagnol";

        private const string ProfEstais =
            "Casi, Adam. [ARDOISE]\n¿Dónde estais?\n✗ « estais » : il manque un accent écrit\n[/ARDOISE]\n¿Qué le falta a esta palabra?";

        private const string ProfTroisMots =
            "Muy bien. [ARDOISE]\nMe yamo Adam. Hablo un poco espanol y frances.\n✗ « yamo » : ce son ne s'écrit pas avec un « y » ici\n"
            + "✗ « espanol » : il manque un signe sur une lettre\n✗ « frances » : il manque un accent écrit\n[/ARDOISE]\n"
            + "Tu peux me réécrire ces mots ?";

        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        // ---------------------------------------------------------------- KO 1 : « Es la misma palabra que "estáis" »

        [Theory]
        [InlineData(10_000)]
        [InlineData(7)]
        [InlineData(1)]
        public void Ko1_estais_pas_corrige_sa_forme_juste_ne_sort_pas(int taille)
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais));
            var garde = FormeJusteGarde.Pour(fil, "Mi madre esta cansada.")!;
            var sortie = "Casi. Es la misma palabra que \"estáis\", la del verbo estar. Fíjate bien.\n\n[ARDOISE]\nMi madre está cansada.\n"
                + "✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n¿Lo intentas otra vez?";
            var filtre = Filtrer(garde, sortie, taille);
            Assert.DoesNotContain("estáis", filtre);
            Assert.DoesNotContain("está", filtre);
            Assert.Contains("Regarde encore « estais » : il manque un accent écrit.", filtre);
            Assert.Contains("[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]", filtre);
            Assert.Contains("Casi.", filtre);
            Assert.Contains("¿Lo intentas otra vez?", filtre);
        }

        [Fact]
        public void Ko1_meme_resultat_entier_et_par_morceaux()
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais));
            var sortie = "Es la misma palabra que \"estáis\", la del verbo estar. [ARDOISE]\nMi madre está cansada.\n[/ARDOISE] ¿Y tú?";
            var entier = Filtrer(FormeJusteGarde.Pour(fil, "Mi madre esta cansada.")!, sortie, 10_000);
            Assert.Equal(entier, Filtrer(FormeJusteGarde.Pour(fil, "Mi madre esta cansada.")!, sortie, 1));
            Assert.Equal(entier, Filtrer(FormeJusteGarde.Pour(fil, "Mi madre esta cansada.")!, sortie, 3));
        }

        [Theory]
        [InlineData(10_000)]
        [InlineData(1)]
        public void Banc_sonnet5_appel2_sortie_exacte_esta_glisse_dans_le_texte(int taille)
        {
            var fil = Fil(("user", "Mi madre está cansada."), ("assistant", "¡Muy bien, Adam! Está correcto. [ARDOISE]\nMi madre está cansada.\nestar : un état passager\n[/ARDOISE]\nAhora, pregúntame dónde estamos."),
                ("user", "¿Dónde estais?"), ("assistant", ProfEstais));
            var garde = FormeJusteGarde.Pour(fil, "Mi madre esta cansada.")!;
            const string sortie = "¡Casi, Adam! Esta frase está casi bien, pero hay una falta: mira el mismo verbo que antes.\n\n[ARDOISE]\n"
                + "Mi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n\n¿Recuerdas qué le falta a esta palabra? "
                + "Es la misma que has corregido hace un momento.";
            var filtre = Filtrer(garde, sortie, taille);
            Assert.DoesNotContain("está", filtre);
            Assert.StartsWith("¡Casi, Adam! Regarde encore « esta » : il manque un accent écrit.", filtre);
            Assert.EndsWith("Es la misma que has corregido hace un momento.", filtre);
        }

        // ---------------------------------------------------------------- KO 2 : accueil « llamo », « español », « francés »

        [Fact]
        public void Ko2_accueil_aucune_forme_juste_des_mots_restants()
        {
            var fil = Fil(("user", "Me yamo Adam. Hablo un poco espanol y frances."), ("assistant", ProfTroisMots),
                ("user", "je dois partir"), ("assistant", "D'accord, à la prochaine fois !"));
            var garde = FormeJusteGarde.Pour(fil, null)!;
            var sortie = "¡Hola Adam! On repart sur \"llamo\", \"español\" et \"francés\" ? Tu peux me les réécrire corrigés ?";
            var filtre = Filtrer(garde, sortie, 5);
            foreach (var juste in new[] { "llamo", "español", "francés" }) Assert.DoesNotContain(juste, filtre);
            // v2 (Omar) : une question n'est jamais retirée → la forme tapée remplace la forme juste.
            Assert.Contains("On repart sur \"yamo\", \"espanol\" et \"frances\" ?", filtre);
            Assert.Contains("Tu peux me les réécrire corrigés ?", filtre);
        }

        [Fact]
        public void Accueil_mots_deja_corriges_par_lui_restent_libres()
        {
            var fil = Fil(("user", "Me yamo Adam. Hablo un poco espanol y frances."), ("assistant", ProfTroisMots),
                ("user", "Me llamo Adam. Hablo un poco español."), ("assistant", "On a encore trois mots qui attendent."));
            var garde = FormeJusteGarde.Pour(fil, null)!;
            Assert.Equal(["frances"], garde.MotsGardes);
            var filtre = Filtrer(garde, "Tu avais bien écrit « llamo » et « español ». Il reste « francés ».", 10_000);
            Assert.Contains("« llamo » et « español »", filtre);
            Assert.DoesNotContain("francés", filtre);
        }

        // ---------------------------------------------------------------- régression : « Me llamo Adam… » reconnu

        [Fact]
        public void Regression_mots_corriges_dans_une_reponse_d_avant()
        {
            var reste = LangueEtrangereAuTour.MotsEncoreACorriger(ProfTroisMots, "Y francés también.",
                ["Me llamo Adam. Hablo un poco español."]);
            Assert.Empty(reste);
            Assert.Equal(["frances"], LangueEtrangereAuTour.MotsEncoreACorriger(ProfTroisMots, "Me llamo Adam. Hablo un poco español."));
        }

        [Fact]
        public void Regression_un_mot_retape_faux_apres_coup_redevient_a_corriger()
        {
            var reste = LangueEtrangereAuTour.MotsEncoreACorriger(ProfTroisMots, "Me yamo Adam.", ["Me llamo Adam."]);
            Assert.Contains("yamo", reste);
        }

        [Fact]
        public void Regression_tableau_affiche_meme_si_le_dernier_message_du_prof_n_en_a_pas()
        {
            var fil = Fil(("user", "Me yamo Adam. Hablo un poco espanol y frances."), ("assistant", ProfTroisMots),
                ("user", "Me llamo Adam. Hablo un poco español."), ("assistant", "On a toujours trois mots qui attendent !"));
            var (porteur, depuis) = LangueEtrangereAuTour.TableauAffiche(fil);
            Assert.Equal(ProfTroisMots, porteur);
            Assert.Equal(["Me llamo Adam. Hablo un poco español."], depuis);

            var fait = LangueEtrangereAuTour.Fait(Agent, "5E", "Y francés.", fil[^1].Contenu, null, false, false, porteur, depuis)!;
            Assert.Contains("CORRECTION EN COURS AU TABLEAU", fait);
            Assert.Contains(LangueEtrangereAuTour.ToutCorrige, fait);
            Assert.DoesNotContain("« yamo »", fait);
        }

        [Fact]
        public void Fait_sans_tableau_recent_inchange()
        {
            var fil = Fil(("assistant", "Hola"), ("user", "Hola"), ("assistant", "¿Qué tal?"));
            Assert.Null(LangueEtrangereAuTour.TableauAffiche(fil).Porteur);
        }

        // ---------------------------------------------------------------- ce qui ne doit PAS bouger

        [Fact]
        public void Mot_corrige_au_tour_le_professeur_peut_valider_avec_sa_forme_juste()
        {
            var fil = Fil(("user", "Mi madre esta cansada."), ("assistant",
                "[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n¿Otra vez?"));
            var garde = FormeJusteGarde.Pour(fil, "Mi madre está cansada.");
            Assert.Empty(garde!.MotsGardes);   // audit 1105 : la garde existe (✗ du même message), rien de gardé au départ
        }

        [Fact]
        public void Reponse_venue_du_micro_pas_de_garde()
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais));
            Assert.Null(FormeJusteGarde.Depuis(Agent, null, "Mi madre esta cansada.\n\n[DIT AU MICRO, puis transcrit : …]", false));
            Assert.NotNull(FormeJusteGarde.Pour(fil, "Mi madre esta cansada."));
        }

        [Fact]
        public void Autre_langue_pas_de_garde() =>
            Assert.Null(FormeJusteGarde.Depuis("agent-anglais", null, "I am happy.", false));

        [Fact]
        public void Reponse_de_l_eleve_coupee_au_premier_fait()
        {
            Assert.Equal("Mi madre esta cansada.", FormeJusteGarde.ReponseDeLEleve("Mi madre esta cansada.\n\n[ÉCRIT DE L'ÉLÈVE… « está »]"));
            Assert.Null(FormeJusteGarde.ReponseDeLEleve("[Nouvelle séance]"));
        }

        [Fact]
        public void Fautes_tapees_au_tour_sans_tableau_gardees()
        {
            var garde = FormeJusteGarde.Pour([], "Me yamo Adam.")!;
            var filtre = Filtrer(garde, "Presque ! On écrit « Me llamo Adam ». [ARDOISE]\nMe yamo Adam.\n✗ « yamo » : ce son ne s'écrit pas avec un « y » ici\n[/ARDOISE]", 4);
            Assert.DoesNotContain("llamo", filtre);
            Assert.Contains("Presque !", filtre);
            Assert.Contains("[ARDOISE]\nMe yamo Adam.\n", filtre);
        }

        [Fact]
        public void Balise_de_voix_non_coupee_forme_tapee_remise()
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais));
            var garde = FormeJusteGarde.Pour(fil, "Mi madre esta cansada.")!;
            var filtre = Filtrer(garde, "[ES]Es como estáis.[/ES] Allez !", 10_000);
            Assert.Equal("[ES]Es como estais.[/ES] Allez !", filtre);
        }

        [Fact]
        public void Sortie_sans_forme_juste_identique()
        {
            var fil = Fil(("user", "¿Dónde estais?"), ("assistant", ProfEstais));
            var garde = FormeJusteGarde.Pour(fil, "Mi madre esta cansada.")!;
            const string sortie = "Casi. Mira la palabra « esta » : le falta algo. [ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n¿Lo intentas?";
            Assert.Equal(sortie, Filtrer(garde, sortie, 3));
            Assert.Equal(0, garde.Remplacements);
        }
    }
}
