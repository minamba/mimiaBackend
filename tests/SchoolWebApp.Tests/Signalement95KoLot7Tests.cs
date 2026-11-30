using SchoolWebApp.Api.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #95 KO lot 7 (espagnol 5e, élève 31) : messages EXACTS du fil d'Adam (pièce jointe 374, fil-lot7-es5e.txt).
    /// </summary>
    public class Signalement95KoLot7Tests
    {
        private const string Agent = "agent-espagnol";

        private const string Message1 = "On passe à autre chose. Je me présente : Me yamo Adam. Hablo un poco espanol y frances.";
        private const string Message2 = "la voiture, en espagnol, c'est bien la coche ?";
        private const string Message4 = "Hablo un poco español.";
        private const string Message5 = "Hablo un poco espanol y frances.";
        private const string Message6 = "D'accord. Maintenant je voudrais apprendre à dire mon âge, j'ai douze ans.";

        // Le tableau tel que le professeur DEVAIT l'écrire après le message 1 (avec ✗).
        private const string ProfAvecCroix = "Bonne phrase, Adam !\n\n[ARDOISE]\nMe yamo Adam.\nHablo un poco espanol y frances.\n"
            + "✗ « yamo » : ce son ne s'écrit pas avec un « y » ici\n✗ « espanol » : il manque un signe sur une lettre\n"
            + "✗ « frances » : il manque un accent écrit\n[/ARDOISE]\n\nTu peux me réécrire ces mots corrigés ?";

        // Le tableau réel du lot 7 (sans ✗) : la forme juste au-dessus.
        private const string ProfLot7 = "Oui, parfait, \"Hablo un poco español\" avec le ñ, c'est tout bon !\n\n[ARDOISE]\nMe llamo Adam.\n"
            + "Hablo un poco español y francés.\nTengo doce años.\n[/ARDOISE]\n\nRegarde \"francés\" : il lui manque un accent. "
            + "Tu peux me le réécrire corrigé ?";

        private static string? Fait(string message, string? prof = null, bool accueil = false) =>
            LangueEtrangereAuTour.Fait(Agent, "CINQUIEME", accueil ? null : message, prof, null, false, accueil);

        [Fact]
        public void Message1_le_tableau_donne_par_le_code_est_sa_phrase_avec_croix_sans_forme_juste()
        {
            var f = Fait(Message1)!;
            Assert.Contains("Me yamo Adam.\nHablo un poco espanol y frances.\n✗ « yamo »", f);
            Assert.Contains("✗ « espanol » : il manque un signe sur une lettre", f);
            Assert.Contains("✗ « frances » : il manque un accent écrit", f);
            Assert.Contains("EXACTEMENT ces lignes", f);
            foreach (var juste in new[] { "llamo", "español", "francés", "Tengo" })
                Assert.DoesNotContain(juste, f);
            // Le français autour (« On passe à autre chose. Je me présente : ») ne va pas au tableau.
            Assert.DoesNotContain("présente", LangueEtrangereAuTour.TableauDesFautes(Message1, LangueEtrangereAuTour.FautesEspagnol(Message1)));
        }

        [Fact]
        public void Message5_faute_refaite_meme_tableau_et_jamais_recopier()
        {
            var f = Fait(Message5, ProfLot7)!;
            Assert.Contains("Hablo un poco espanol y frances.\n✗ « espanol »", f);
            Assert.Contains("Ne lui demande jamais de recopier", f);
            Assert.DoesNotContain("francés", f);
            Assert.DoesNotContain("español", f);
        }

        [Fact]
        public void Message4_correction_partielle_avec_croix_au_tableau_ne_reecrit_pas_la_phrase_entiere()
        {
            var f = Fait(Message4, ProfAvecCroix)!;
            Assert.Contains("CORRECTION EN COURS", f);
            Assert.Contains("ne réécris pas sa phrase entière corrigée", f);
            Assert.DoesNotContain("ÉCRIT DE L'ÉLÈVE", f);
        }

        [Fact]
        public void Message2_question_de_vocabulaire_garde_presque_et_l_article()
        {
            var f = Fait(Message2, ProfAvecCroix)!;
            Assert.Contains("presque", f);
            Assert.DoesNotContain("EXACTEMENT ces lignes", f);
            Assert.DoesNotContain("el coche", f);
        }

        [Fact]
        public void Message6_apprendre_a_dire_pas_de_oui_et_tableau_vide_de_l_ancienne_phrase()
        {
            var f = Fait(Message6, ProfLot7)!;
            Assert.Contains("AUTRE exemple", f);
            Assert.Contains("pas de « Oui, c'est exactement ça »", f);
            Assert.Contains("n'y remets aucune phrase d'avant", f);
            Assert.DoesNotContain("CORRECTION EN COURS", f);
        }

        [Fact]
        public void Accueil_de_la_seance_suivante_ne_cite_pas_la_phrase_a_trouver()
        {
            var f = Fait("", null, accueil: true)!;
            Assert.Contains("REPRISE DE SÉANCE", f);
            Assert.DoesNotContain("CORRECTION EN COURS", f);
        }

        [Fact]
        public void Contre_cas_rien_a_dire_sans_faute_ni_croix_ni_accueil()
        {
            Assert.Null(Fait("D'accord, on continue.", "Très bien.\n[ARDOISE]\nMe llamo Adam.\n[/ARDOISE]"));
            // Il passe à autre chose : pas de « correction en cours ».
            Assert.DoesNotContain("CORRECTION EN COURS", Fait("On passe à un autre exercice.", ProfAvecCroix) ?? "");
        }

        [Fact]
        public void Seconde_95_trous_toujours_proteges()
        {
            var prof = "On reprend :\n[ARDOISE]\nAyer yo _____ mis deberes y _____ al cine. (hacer) (ir)\n[/ARDOISE]";
            Assert.Contains("EXERCICE À TROUS", LangueEtrangereAuTour.Fait(Agent, "SECONDE", "Hola", prof, null, false));
        }

        [Fact]
        public void Passe_sans_accent_l_indice_ne_donne_pas_le_e_accentue()
        {
            var f = LangueEtrangereAuTour.Fait(Agent, "SECONDE", "Ayer yo hable con mi amigo.", null, null, false)!;
            Assert.Contains("« hable »", f);
            Assert.DoesNotContain("hablé", f);
            Assert.Contains("Ayer yo hable con mi amigo.\n✗ « hable »", f);
        }
    }
}
