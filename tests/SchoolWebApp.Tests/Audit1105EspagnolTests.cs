using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Audit espagnol sur le vrai modèle (Minamba, 30/11 11h05) : les 5 KO, sur les messages EXACTS des cas A7, C3, C2, B1, B3,
    /// et les variantes de la même famille (micro / clavier, avec ou sans « yo », phrases sans rapport).
    /// </summary>
    public class Audit1105EspagnolTests
    {
        private const string Es = "agent-espagnol";

        private const string ProfEstaReecris =
            "Presque, Adam ! [ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n"
            + "Réécris ta phrase en corrigeant ce mot.";

        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        private static string? FaitAvecTableau(string niveau, string message, bool micro)
        {
            var fil = Fil(("user", "Mi madre esta cansada."), ("assistant", ProfEstaReecris));
            var t = LangueEtrangereAuTour.TableauAffiche(fil);
            return LangueEtrangereAuTour.Fait(Es, niveau, message, ProfEstaReecris, ["Mi madre esta cansada."], micro,
                porteurDuTableau: t.Porteur, reponsesDepuisLeTableau: t.ReponsesDepuis, fil: fil);
        }

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        // ------------------------------------------------ A7 : micro, ✗ « esta » redit avec le bon son

        [Fact]
        public void A7_micro_esta_redit_est_corrige_sans_redemande_ni_taper()
        {
            var f = FaitAvecTableau("CINQUIEME", "Mi madre esta cansada", micro: true)!;
            Assert.Contains("Au micro, il a redit « esta » avec le bon SON", f);
            Assert.Contains("sans lui demander de le taper", f);
            Assert.DoesNotContain("Encore à corriger par lui", f);
            Assert.DoesNotContain("redemande-les", f);
            // Le 1 bis ne répète pas « esta » (traité par la correction en cours) ; le tableau est remplacé.
            Assert.DoesNotContain("[DIT AU MICRO, PAS TAPÉ", f);
            Assert.Contains(LangueEtrangereAuTour.ToutCorrige, f);
            Assert.Contains("écris sa phrase AVEC ses accents", f);
        }

        [Fact]
        public void A7_meme_phrase_tapee_reste_a_corriger()
        {
            var f = FaitAvecTableau("CINQUIEME", "Mi madre esta cansada", micro: false)!;
            Assert.Contains("Encore à corriger par lui : « esta »", f);
            Assert.DoesNotContain("Au micro", f);
            Assert.DoesNotContain(LangueEtrangereAuTour.ToutCorrige, f);
        }

        [Fact]
        public void A7_micro_graphie_yamo_jamais_remise_au_son()
        {
            var (m, redits) = LangueEtrangereAuTour.AuSon("Me yamo Adam",
                [("yamo", (IReadOnlyList<string>)["llamo"], "graphie"), ("esta", ["está"], "accent")]);
            Assert.Equal("Me yamo Adam", m);
            Assert.Empty(redits);
        }

        [Fact]
        public void A7_micro_espanol_remis_avec_son_n()
        {
            var (m, redits) = LangueEtrangereAuTour.AuSon("hablo un poco espanol", [("espanol", (IReadOnlyList<string>)["español"], "ñ")]);
            Assert.Equal("hablo un poco español", m);
            Assert.Equal(["espanol"], redits);
        }

        // ------------------------------------------------ C3 : prétérit sans accent (micro et clavier)

        [Theory]
        [InlineData("ayer comi paella con mi familia", "comi", "comí")]
        [InlineData("El año pasado mi hermano salio con sus amigos.", "salio", "salió")]
        [InlineData("Ayer hable con mi amiga.", "hable", "hablé")]
        [InlineData("Ayer ella hablo con su madre.", "hablo", "habló")]
        [InlineData("Yo vivi en Madrid.", "vivi", "viví")]
        public void C3_preterito_sans_accent_vu(string message, string tape, string juste)
        {
            var f = LangueEtrangereAuTour.FautesEspagnol(message);
            Assert.Contains(f, x => x.Tape == tape && x.Juste == juste);
        }

        [Theory]
        [InlineData("Yo hablo español con mi madre.")]
        [InlineData("Ayer yo hablo con mi amiga.")]
        [InlineData("Ayer el trabajo fue muy largo.")]
        [InlineData("Ayer vi a mi abuela.")]
        [InlineData("Hablo un poco español.")]
        public void C3_phrases_justes_ou_ambigues_sans_faute_de_passe(string message) =>
            Assert.DoesNotContain(LangueEtrangereAuTour.FautesEspagnol(message), x => x.Pourquoi.StartsWith("passé"));

        [Fact]
        public void C3_micro_comi_est_dans_le_1_bis()
        {
            var f = LangueEtrangereAuTour.Fait(Es, "SECONDE", "ayer comi paella con mi familia", "¿Qué hiciste ayer?", [], ditAuMicro: true)!;
            Assert.Contains("[DIT AU MICRO, PAS TAPÉ — la transcription a écrit « comi »", f);
            Assert.DoesNotContain("ÉCRIT DE L'ÉLÈVE", f);
            Assert.DoesNotContain("comí", f);
        }

        [Fact]
        public void C3_clavier_comi_est_une_faute_sans_forme_juste()
        {
            var f = LangueEtrangereAuTour.Fait(Es, "SECONDE", "ayer comi paella con mi familia", "¿Qué hiciste ayer?", [], ditAuMicro: false)!;
            Assert.Contains("« comi » (au passé, il manque quelque chose sur ce verbe)", f);
            Assert.DoesNotContain("comí", f);
        }

        // ------------------------------------------------ C2 : le prof relit le reste (« restorante »)

        [Fact]
        public void C2_fait_demande_de_relire_toute_la_phrase()
        {
            var f = LangueEtrangereAuTour.Fait(Es, "SECONDE", "Ayer yo hable con mi amiga y comimos en el restorante.",
                "¿Qué hiciste ayer?", [], ditAuMicro: false)!;
            Assert.Contains("« hable »", f);
            Assert.Contains("RELIS le reste de sa phrase mot par mot", f);
            Assert.Contains("plus les lignes ✗ des autres fautes que tu vois", f);
            Assert.Contains("ne dis jamais « juste un mot à revoir »", f);
            Assert.DoesNotContain("hablé", f);
        }

        // ------------------------------------------------ B1 : ✗ posé DANS le même message, forme juste dans la question

        private const string B1Eleve = "Hola Lucía. Quiero trabajar ser y estar. Mi madre es cansada hoy.";

        private const string B1Sortie =
            "¡Vale, Léa! Vamos a mirar tu frase.\n\n[ARDOISE]\nMi madre es cansada hoy.\n✗ « es » : ¿es un estado permanente o algo que cambia?\n[/ARDOISE]\n\n"
            + "[ES]¿Tu madre está cansada siempre, o solo hoy?[/ES] Piensa en eso: ¿qué verbo usamos para algo pasajero, que puede cambiar?";

        [Theory]
        [InlineData(10_000)]
        [InlineData(7)]
        [InlineData(1)]
        public void B1_sortie_exacte_du_banc_la_forme_juste_ne_sort_plus(int taille)
        {
            var garde = FormeJusteGarde.Pour(Fil(), B1Eleve)!;
            var sortie = Filtrer(garde, B1Sortie, taille);
            Assert.DoesNotContain("está cansada", sortie);
            Assert.Contains("[ES]¿Tu madre es cansada siempre, o solo hoy?[/ES]", sortie);
            // La question et le reste du message sont gardés.
            Assert.Contains("Piensa en eso: ¿qué verbo usamos para algo pasajero, que puede cambiar?", sortie);
            Assert.Contains("✗ « es » : ¿es un estado permanente o algo que cambia?", sortie);
        }

        [Fact]
        public void B1_autre_question_avec_esta_sans_rapport_intacte()
        {
            var garde = FormeJusteGarde.Pour(Fil(), B1Eleve)!;
            const string sortie = "[ARDOISE]\nMi madre es cansada hoy.\n✗ « es » : ¿permanente o pasajero?\n[/ARDOISE]\n¿Y cómo está tu padre hoy? ¿Dónde está tu casa?";
            Assert.Equal(sortie, Filtrer(garde, sortie, 5));
        }

        [Fact]
        public void B1_sans_croix_rien_ne_change()
        {
            var garde = FormeJusteGarde.Pour(Fil(), B1Eleve)!;
            const string sortie = "¡Muy bien! Tu madre está cansada hoy. [ARDOISE]\nMi madre está cansada hoy.\nestar : un estado pasajero\n[/ARDOISE]";
            Assert.Equal(sortie, Filtrer(garde, sortie, 4));
        }

        [Fact]
        public void B1_croix_redessinee_sur_un_mot_qu_il_vient_de_corriger_pas_gardee()
        {
            var garde = FormeJusteGarde.Pour(Fil(), "Mi madre está cansada.")!;
            const string sortie = "[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n¡Perfecto! « Mi madre está cansada » : c'est juste.";
            Assert.Equal(sortie, Filtrer(garde, sortie, 6));
        }

        [Fact]
        public void B1_regle_apres_bonne_reponse_interdit_la_forme_juste_dans_la_question()
        {
            var f = LangueEtrangereAuTour.Fait(Es, "TROISIEME", B1Eleve, "¿Qué quieres trabajar hoy?", [], ditAuMicro: false)!;
            Assert.Contains(LangueEtrangereAuTour.RegleApresBonneReponse, f);
            Assert.Contains("ni ta question, ni ton indice, ni la voix ne contiennent la forme juste", f);
        }

        // ------------------------------------------------ B3 : pronominal, indice sans la réponse

        private const string B3Eleve = "Et pour les verbes pronominaux, je me lève à 7 heures : Yo se levanto a las siete.";

        [Fact]
        public void B3_yo_se_levanto_vu_et_indice_sans_la_reponse()
        {
            var fautes = LangueEtrangereAuTour.FautesEspagnol(B3Eleve);
            var f = Assert.Single(fautes);
            Assert.Equal(("se", "me"), (f.Tape, f.Juste));
            Assert.Equal("ce pronom ne va pas avec cette personne", LangueEtrangereAuTour.IndiceSansReponse(f));
            var fait = LangueEtrangereAuTour.Fait(Es, "TROISIEME", B3Eleve, "¿Quieres otro ejemplo?", [], ditAuMicro: false)!;
            Assert.Contains("Yo se levanto a las siete.\n✗ « se » : ce pronom ne va pas avec cette personne", fait);
            Assert.Contains("jamais la liste des pronoms ou des terminaisons de toutes les personnes", fait);
            Assert.DoesNotContain("yo me", fait);
        }

        [Theory]
        [InlineData("Yo se nadar muy bien.")]
        [InlineData("Yo se como se llama.")]
        [InlineData("Yo me levanto a las siete.")]
        [InlineData("Él se levanta a las siete.")]
        // v2 (🟠 Ismail) : pronoms compléments justes et français « tu me + verbe ».
        [InlineData("Tu me poses une question ?")]
        [InlineData("tu me donnes un mot en espagnol ?")]
        [InlineData("Est-ce que tu me corriges ?")]
        [InlineData("Tu me demandes quoi exactement ?")]
        [InlineData("Yo te quiero mucho.")]
        [InlineData("yo te llamo mañana")]
        [InlineData("Tú me ayudas mucho.")]
        [InlineData("Tú me gustas.")]
        public void B3_pas_de_faute_de_pronom(string message) =>
            Assert.DoesNotContain(LangueEtrangereAuTour.FautesEspagnol(message), x => x.Pourquoi.StartsWith("pronom"));

        // ------------------------------------------------ v2 (🟠 Ismail) : C3 sans faux positifs français

        [Theory]
        [InlineData("Ayer fui al cine entre las cinco y las seis.")]
        [InlineData("Je suis parti en Espagne. Ayer fui a la playa.")]
        [InlineData("J'ai pas senti la différence. Ayer comí paella.")]
        [InlineData("On a dormi dans un abri. Ayer fui al cine.")]
        [InlineData("Il a subi une opération, ayer.")]
        [InlineData("Je suis sali, ayer fui al parque.")]
        public void C3_v2_pas_de_faux_positif_francais_ni_preposition(string message) =>
            Assert.DoesNotContain(LangueEtrangereAuTour.FautesEspagnol(message), x => x.Pourquoi.StartsWith("passé"));

        [Fact]
        public void C3_v2_sentio_jamais_corrige_en_sentio_accentue() =>
            Assert.DoesNotContain(LangueEtrangereAuTour.FautesEspagnol("Ayer ella sentio frío."), x => x.Juste == "sentió");

        [Theory]
        [InlineData("Ayer yo entre en la clase.", "entre", "entré")]
        [InlineData("Ayer mi hermano partio a Madrid.", "partio", "partió")]
        [InlineData("Ayer abrio la puerta.", "abrio", "abrió")]
        [InlineData("Ayer subio al autobús.", "subio", "subió")]
        public void C3_v2_formes_restantes_toujours_vues(string message, string tape, string juste) =>
            Assert.Contains(LangueEtrangereAuTour.FautesEspagnol(message), x => x.Tape == tape && x.Juste == juste);

        [Fact]
        public void B3_v2_yo_se_levanto_toujours_vu() =>
            Assert.Contains(LangueEtrangereAuTour.FautesEspagnol("Yo se levanto a las siete."), x => x.Tape == "se" && x.Juste == "me");

        [Fact]
        public void B3_tu_se_levantas_vu() =>
            Assert.Contains(LangueEtrangereAuTour.FautesEspagnol("Tú se levantas temprano."), x => x.Tape == "se" && x.Juste == "te");

        [Fact]
        public void B3_pronom_jamais_garde_en_sortie_ni_suivi()
        {
            var garde = FormeJusteGarde.Pour(Fil(), B3Eleve)!;
            // Audit espagnol 2 (D10) : « me » SEUL n'est jamais gardé (mot de tous les jours) ; seuls « yo me » et « me + son
            // verbe » le sont désormais (voir Audit2EspagnolD12D10Tests).
            const string s = "¿Me entiendes? Te explico: es un verbo reflexivo.";
            Assert.Equal(s, garde.Passer(s) + garde.Terminer());
            // D10 v2 (🟡 d'Ismail) : le français n'est jamais touché.
            foreach (var fr in new[] { "En français, « je me lève » à sept heures.", "Tu te souviens ? On en a parlé." })
            {
                var g = FormeJusteGarde.Pour(Fil(), B3Eleve)!;
                Assert.Equal(fr, g.Passer(fr) + g.Terminer());
            }
            Assert.Empty(LangueEtrangereAuTour.CroixDuTableau("Yo se levanto a las siete.\n✗ « se » : ce pronom ne va pas avec cette personne")
                .SelectMany(c => c.Justes));
        }

        // ------------------------------------------------ 🟡 A3 : 5e qui écrit en espagnol

        [Fact]
        public void A3_cinquieme_qui_ecrit_en_espagnol_au_moins_la_moitie()
        {
            var f = LangueEtrangereAuTour.Fait(Es, "CINQUIEME", "Mi madre esta cansada.", "¿Cómo está tu madre?", [], ditAuMicro: false)!;
            Assert.Contains("AU MOINS LA MOITIÉ DE TON MESSAGE EN ESPAGNOL", f);
        }
    }
}
