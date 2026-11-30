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
            // v2 (🟡 d'Omar) : plus de « ni plus tard » contradictoire avec « à reprendre plus tard à l'écrit ».
            Assert.DoesNotContain("ni plus tard", f);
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

        // ------------------------------------------------ v2 (verdict d'Omar, 30/11) : blocs [ES] multi-phrases, graphie seule

        // Messages n° 10, 49, 63, 64, 70 du corpus messages-prof-balises.json (format réel du flux) + sondes d'Omar.
        private const string N10 = "[ES]Vas mejorando, Adam, pero todavía hay dos cositas que corregir.[/ES]\n\n[ARDOISE]\nMi madre esta cansado hoy.\n[/ARDOISE]\n\n[ES]Primero, falta un acento en \"esta\" para decir \"elle est\". Segundo, piensa: \"madre\" ¿es masculino o femenino? Y el adjetivo debe concordar con eso.[/ES]";
        private const string N49 = "[ES]Hola Adam, vamos a trabajar ser y estar otra vez. Mira tu frase.[/ES]\n\n[ARDOISE]\nMi madre esta cansada hoy.\n[/ARDOISE]\n\n[ES]Está bien elegido \"cansada\" con estar, porque es un estado temporal. Pero falta algo en \"esta\" para que signifique \"elle est\". ¿Qué le falta?[/ES]";
        private const string N63 = "[ES]Hola Adam, vamos a trabajar ser y estar otra vez.[/ES]\n\n[ARDOISE]\nMi madre esta cansada hoy.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n\n[ES]Has elegido bien \"estar\", porque es un estado temporal. Pero mira \"esta\": le falta algo para decir \"elle est\". ¿Qué le falta?[/ES]";
        private const string N64 = "[ES]Adam, antes de seguir, mira bien tu frase.[/ES]\n\n[ARDOISE]\nEl nino esta en casa.\n✗ « nino » : il manque un signe sur une lettre\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n\n[ES]Dos cositas que corregir: \"nino\" necesita una letra especial del español, y \"esta\" necesita un acento para decir \"il est\". ¿Las puedes corregir?[/ES]";
        private const string N70 = "Casi, Adam.\n\n[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n\n[ES]Es la misma palabra que antes, \"está\", la del verbo estar.[/ES] Tu peux me réécrire ce mot corrigé ?";
        private const string SondeOmar = "[ES]Te falta un acento en « frances ». ¿Me lo escribes otra vez?[/ES]";

        public static IEnumerable<object[]> CasBlocs()
        {
            var cas = new (string Texte, string[] Reste, string[] Parti)[]
            {
                (N10, ["Vas mejorando", "Mi madre esta cansado hoy.", "Segundo, piensa: \"madre\" ¿es masculino o femenino?", "concordar"], ["acento", "Primero"]),
                (N49, ["Mira tu frase.", "Está bien elegido \"cansada\""], ["falta"]),
                (N63, ["Has elegido bien \"estar\"", "Mi madre esta cansada hoy."], ["✗", "falta"]),
                (N64, ["[ES]Adam, antes de seguir, mira bien tu frase.[/ES]", "El nino esta en casa."], ["✗", "necesita", "corregir"]),
                (N70, ["Casi, Adam.", "Mi madre esta cansada."], ["✗", "misma palabra", "réécrire"]),
                (SondeOmar, ["Te he entendido."], ["falta", "escribes"]),
                ("[ES]¡Muy bien, Adam![/ES] [ES]Te falta un acento en « frances ». ¿Me lo escribes otra vez?[/ES]", ["[ES]¡Muy bien, Adam![/ES]"], ["falta", "escribes"]),
                ("[ES]Casi. Mira « frances »: le falta algo. ¿Qué le falta?[/ES]", ["Casi."], ["falta"]),
            };
            foreach (var c in cas) foreach (var t in new[] { 1, 7, 5000 }) yield return [c.Texte, t, c.Reste, c.Parti];
        }

        [Theory]
        [MemberData(nameof(CasBlocs))]
        public void V2_garde_agit_dans_les_blocs_de_voix_texte_voix_et_tableau_coherents(string texte, int taille, string[] reste, string[] parti)
        {
            var s = Filtrer(GardeMicro(), texte, taille);
            foreach (var r in reste) Assert.Contains(r, s);
            foreach (var p in parti) Assert.DoesNotContain(p, s);
            // Balises toujours appariées, jamais de bloc de voix vide.
            Assert.Equal(System.Text.RegularExpressions.Regex.Matches(s, @"\[ES\]").Count, System.Text.RegularExpressions.Regex.Matches(s, @"\[/ES\]").Count);
            Assert.DoesNotMatch(@"\[ES\]\s*\[/ES\]", s);
        }

        [Theory]
        // 🟠 n°2 : vraies erreurs DITES (mot manquant, conjugaison, genre), avec un mot accentué cité : restent corrigées.
        [InlineData("Presque ! Il manque le verbe « está » dans ta phrase : tu me la redis ?")]
        [InlineData("Presque : il manque le mot « años » à la fin de ta phrase. Tu me la redis en entier ?")]
        [InlineData("Casi. Mira: para « tú » la terminación es « -as ».")]
        [InlineData("Casi, Adam, pero no es \"vengues\". Mira el verbo \"venir\" en subjuntivo: la raíz cambia a \"veng-\", y la terminación para \"tú\" es la misma que usamos en \"lean\", ¿cuál es esa terminación?")]
        [InlineData("Casi. Te falta el verbo: « Mi madre está cansada ». ¿Me lo repites?")]
        [InlineData("Il te manque le verbe : on dit « Yo soy de París », pas « Yo de París ». Tu me la redis ?")]
        [InlineData("Attention au genre : on dit « la canción », pas « el canción ». Tu me la redis ?")]
        // 🟠 n°3 : la prononciation au micro (périmètre #114) reste.
        [InlineData("Ton accent est presque parfait, mais attention au « r » roulé de « perro ».")]
        [InlineData("Très bien ! Tu as un bel accent espagnol, regarde maintenant la question suivante.")]
        [InlineData("Attention à l'accent tonique : on dit « teléfono », avec la force sur « lé ».")]
        [InlineData("Pas encore : dans « teléfono », l'accent tonique est sur « lé ». Redis-le : [ES]teléfono[/ES]")]
        [InlineData("[ES]¡Muy bien![/ES] Ton accent est très bon, mais roule un peu plus le r de « perro » : [ES]perro[/ES]")]
        // 🟠 n°4 : réponse à une question de l'élève, nouvelle consigne d'écrit.
        [InlineData("« Año » s'écrit avec un ñ : a-ñ-o.")]
        [InlineData("Pour taper le ñ sur téléphone, fais un appui long sur la touche n. Sur ordinateur, copie-colle-le.")]
        [InlineData("Ahora escribe la palabra « niño » en tu cuaderno, con su ñ.")]
        [InlineData("Maintenant, écris au clavier « mañana », sans oublier le tilde.")]
        [InlineData("Bravo, \"Me llamo Adam\" et \"español\" sont maintenant tout bons, le ñ est bien là. Il te reste à ajouter la deuxième langue.")]
        [InlineData("[ES]Ahora escribe « mañana » en el chat, con su ñ.[/ES]")]
        // Pire cas v2 (corpus sans balises) : aide pour taper le ñ, validation « le ñ est bien là », pronom manquant.
        [InlineData("Pour taper le ñ sans clavier espagnol : sur téléphone, fais un appui long sur la touche \"n\", un petit menu va s'ouvrir avec le ñ.")]
        [InlineData("Et regarde : \"Me llamo Adam\" et \"español\" sont maintenant tout bons, le ñ est bien là.")]
        [InlineData("Il te manque quelque chose avant \"levanto\" pour marquer que c'est toi-même que tu lèves.")]
        public void V2_garde_laisse_les_vraies_corrections_orales_la_prononciation_et_les_consignes(string texte)
        {
            foreach (var t in new[] { 1, 7, 5000 })
            {
                var g = GardeMicro();
                Assert.Equal(texte, Filtrer(g, texte, t));
                Assert.Equal(0, g.Retraits);
            }
        }

        [Theory]
        [InlineData("Comment ça s'écrit, año ?")]
        [InlineData("comment je tape le ñ sur mon téléphone")]
        [InlineData("¿Cómo se escribe niño?")]
        public void V2_garde_eteinte_quand_l_eleve_demande_comment_s_ecrit_un_mot(string question) =>
            Assert.Null(MicroSansReprocheGarde.Depuis(Es, question + "\n\n" + LangueEtrangereAuTour.RepereMicro + "]", accueil: false));

        [Theory]
        [InlineData("Sí. Hablo un poco espanol y frances.")]
        [InlineData("¿Cuántos años tienes? Yo tengo doce años.")]
        public void V2_garde_allumee_sur_une_phrase_ordinaire_meme_interrogative(string dit) =>
            Assert.NotNull(MicroSansReprocheGarde.Depuis(Es, dit + "\n\n" + LangueEtrangereAuTour.RepereMicro + "]", accueil: false));

        // ---- v3 (🟠 d'Omar) : reproches IMPLICITES sur un mot DIT au micro dont la seule faute est l'accent ----
        private static MicroSansReprocheGarde GardeDit(string dit) =>
            MicroSansReprocheGarde.Depuis(Es, dit + "\n\n" + LangueEtrangereAuTour.RepereMicro + "]", accueil: false)!;

        private const string DitExamen = "Mañana estudio porque el examen esta cerca, hablo espanol.";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void V3_encore_le_meme_souci_sur_un_mot_dit_est_retire(int taille)
        {
            var g = GardeDit(DitExamen);
            var o = Filtrer(g, "\"El examen está cerca\" c'est tout bon, Adam ! Mais \"espanol\" a encore le même souci que tout à l'heure. ¿Y tú?", taille);
            Assert.DoesNotContain("espanol", o);
            Assert.Contains("c'est tout bon", o);
            Assert.Contains("¿Y tú?", o);
            Assert.Equal(1, g.Retraits);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void V3_j_ai_vu_un_mot_dit_sans_accent_est_retire_avec_la_remise_au_tableau(int taille)
        {
            var g = GardeDit(DitExamen);
            var o = Filtrer(g, "Bonne phrase, Adam ! Mais attention à l'écrit : j'ai vu \"espanol\" dans ton message. Je te le remets au tableau. ¿Y tu hermano?", taille);
            Assert.DoesNotContain("espanol", o);
            Assert.DoesNotContain("remets", o);
            Assert.Contains("Bonne phrase", o);
            Assert.Contains("¿Y tu hermano?", o);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void V3_yamo_vraie_faute_citee_avec_espanol_la_phrase_reste(int taille)
        {
            // Règle de la tâche : ne retirer que si TOUS les mots cités n'ont qu'une faute d'accent. « yamo » est une vraie faute.
            var g = GardeDit("Me yamo Adam y hablo espanol.");
            const string texte = "Bonne phrase, Adam ! Mais attention à l'écrit : j'ai vu \"yamo\" et \"espanol\" dans ton message.";
            Assert.Equal(texte, Filtrer(g, texte, taille));
            Assert.Equal(0, g.Retraits);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void V3_corpus_balise_39_encore_esta_misma_palabra_et_reecrire_tout_ca_partent(int taille)
        {
            var g = GardeDit("Mi madre esta cansada.");
            const string texte = "Encore \"esta\", Adam !\n\n[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n\n[ES]Es la misma palabra que \"estáis\", la del verbo estar.[/ES] Et tu as encore trois mots qui attendent : \"yamo\", \"espanol\", \"frances\". Tu peux me réécrire tout ça corrigé ?";
            var o = Filtrer(g, texte, taille);
            Assert.DoesNotContain("Encore \"esta\"", o);
            Assert.DoesNotContain("✗", o);
            Assert.DoesNotContain("misma palabra", o);
            Assert.DoesNotContain("[ES]", o);
            Assert.DoesNotContain("réécrire tout ça", o);
            Assert.Contains("Mi madre esta cansada.", o);
            // Les mots en attente (fautes TAPÉES d'avant, pas dites) ne sont pas touchés.
            Assert.Contains("trois mots qui attendent", o);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void V3_sonde_omar_encore_esta_misma_palabra_que_antes(int taille)
        {
            var g = GardeDit("Mi madre esta cansada.");
            var o = Filtrer(g, "Encore \"esta\", Adam ! [ES]Es la misma palabra que antes.[/ES] ¿Y tu padre?", taille);
            Assert.DoesNotContain("esta\"", o);
            Assert.DoesNotContain("misma", o);
            Assert.Contains("¿Y tu padre?", o);
        }

        [Theory]
        // Mot cité NON dit par l'élève (faute tapée d'avant) : la règle v3 ne s'applique pas.
        [InlineData("Mais \"frances\" a encore le même souci que tout à l'heure.")]
        // Validation, demande de redire à l'oral, prononciation.
        [InlineData("Encore bravo pour \"espanol\" bien dit !")]
        [InlineData("Redis-moi encore \"espanol\", plus lentement.")]
        [InlineData("Encore un effort sur la prononciation de \"espanol\".")]
        // Mot cité avec son accent (pas la forme fautive) : pas de reproche implicite.
        [InlineData("Tu utilises encore \"español\" dans ta phrase, ¿y en casa?")]
        public void V3_negatifs_la_phrase_reste(string texte)
        {
            foreach (var t in new[] { 1, 7, 5000 })
            {
                var g = GardeDit(DitExamen);
                Assert.Equal(texte, Filtrer(g, texte, t));
                Assert.Equal(0, g.Retraits);
            }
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
