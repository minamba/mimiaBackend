using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Min's, le 30/11/2026 : la prononciation d'un mot en langue étrangère se juge AU SON (« Bonne / Mauvaise prononciation »
    /// et le bruit du jeu), jamais sur la transcription écrite. Cas d'Adam : « Me llamo », « Tengo doce años », « el coche ».
    /// Aucun appel au vrai modèle : les réponses de l'oreille et des références sont simulées (JSON comme celui du fournisseur).
    /// </summary>
    public class PrononciationEnLangueTests
    {
        private const int Seconde = 24000 * 2;

        // ---------------------------------------------------------------- quand juger : la demande du professeur

        // Un ordre EXPLICITE de répéter / prononcer, la balise de l'espagnol juste après (ou collée juste avant, en fin de phrase).
        [Theory]
        [InlineData("Répète : [ES]el coche[/ES]", "el coche")]
        [InlineData("¡Muy bien! Maintenant répète après moi : [ES]Me llamo[/ES]", "Me llamo")]
        [InlineData("On continue. Dis : [ES]Tengo doce años.[/ES]", "Tengo doce años")]
        [InlineData("Escucha bien. Repite: [ES]el coche[/ES]", "el coche")]
        [InlineData("Prononce bien : [ES]el perro[/ES]", "el perro")]
        [InlineData("Redis après moi [ES]buenos días[/ES] !", "buenos días")]
        [InlineData("Repeat after me: [ES]gracias[/ES]", "gracias")]
        [InlineData("Écoute bien. [ES]El coche[/ES]. Répète !", "El coche")]
        [InlineData("Presque ! Répète-le encore une fois : [ES]Me llamo[/ES]", "Me llamo")]
        [InlineData("Tu peux prononcer [ES]la casa[/ES] ?", "la casa")]
        public void Demande_de_repeter_une_courte_phrase(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Les 15 faux déclenchements relevés par Omar le 30/11 (plus les anciens cas) : AUCUN jugement, le micro reste normal.
        [Theory]
        [InlineData("Essaie de conjuguer le verbe [ES]hablar[/ES] avec yo.")]
        [InlineData("Essaie encore : quel est le pluriel de [ES]el libro[/ES] ?")]
        [InlineData("Tu peux me dire quel est le contraire de [ES]grande[/ES] ?")]
        [InlineData("Super ! [ES]Me llamo Ana[/ES]. Maintenant, peux-tu me dire ton âge ?")]
        [InlineData("À toi : [ES]¿Cómo te llamas?[/ES]")]
        [InlineData("Essaie de répondre : [ES]¿Cuántos años tienes?[/ES]")]
        [InlineData("[ES]El coche[/ES] veut dire « la voiture ». Et toi, tu as une voiture ?")]
        [InlineData("Bravo ! [ES]¡Muy bien![/ES] Dis-nous ce que tu as fait hier.")]
        [InlineData("C'est à toi de choisir : [ES]ser[/ES] ou [ES]estar[/ES] ?")]
        [InlineData("Essaie de trouver la bonne réponse : [ES]Yo ___ español[/ES]")]
        [InlineData("Your turn: [ES]¿Qué hiciste ayer?[/ES]")]
        [InlineData("Say the past tense of [ES]ir[/ES].")]
        [InlineData("À ton tour : dis-moi une couleur, par exemple [ES]rojo[/ES].")]
        [InlineData("[ES]El coche[/ES], c'est la voiture. À toi !")]
        [InlineData("Essaye de dire ce que tu manges à midi.")]
        [InlineData("Répète : [ES]¿Cómo te llamas?[/ES]")]                               // une question, même après « répète »
        [InlineData("Prononce : [ES]Yo … de Madrid[/ES]")]                                // un trou
        [InlineData("Tu peux prononcer « el coche » ?")]                                  // plus de guillemets
        [InlineData("Lis au tableau : [ARDOISE]Me llamo[/ARDOISE] Répète-le !")]           // plus de tableau
        [InlineData("[ES]el coche[/ES] veut dire la voiture. Maintenant répète la phrase entière.")] // balise loin de l'ordre
        [InlineData("Comment dit-on la voiture en espagnol ?")]                        // une traduction
        [InlineData("Dis-le en espagnol : la voiture.")]                                // une traduction
        [InlineData("Dis-moi comment tu t'appelles, en une phrase.")]                   // une réponse libre
        [InlineData("[ES]Me llamo Ana[/ES] : ça veut dire quoi ?")]                     // une question de sens
        [InlineData("Réponds à ma question : [ES]¿Cuántos años tienes?[/ES]")]          // aucun ordre de dire
        [InlineData("Répète : [ES]Me llamo Ana y tengo doce años y vivo en Madrid[/ES]")] // trop long pour une « courte phrase »
        [InlineData("Qu'as-tu entendu ? Répète ce que tu as compris.")]                // l'écoute, pas la prononciation
        [InlineData("Très bien ! On passe au verbe ser.")]
        public void Pas_une_demande_de_prononciation(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // #114 (Adam, retest lot 8, 30/11) : les formulations EXACTES de Lucía, toutes à juger au son.
        [Theory]
        [InlineData("Écoute bien ce mot et répète-le après moi : [ES]perro[/ES]", "perro")]                          // essai 1
        [InlineData("Écoute et répète : [ES]carro[/ES]", "carro")]                                                     // essai 2 (déjà jugé)
        [InlineData("Réessaie en m'écoutant bien : [ES]carro[/ES]", "carro")]                                          // essai 3 : « réessaie »
        [InlineData("un seul r cette fois, c'est plus doux : [ES]pero[/ES] Tu peux répéter ?", "pero")]                // essai 4 : l'ordre après
        [InlineData("[ES]Vale, vamos a practicar la pronunciación. Repite: perro.[/ES]", "perro")]                     // essai 5 : dans la balise
        [InlineData("[ES]Muy bien. Repite conmigo: el perro.[/ES]", "el perro")]
        [InlineData("[ES]Repite:[/ES] [ES]el perro[/ES]", "el perro")]
        [InlineData("Presque ! [ES]carro[/ES] Peux-tu le redire ?", "carro")]
        [InlineData("[ES]el coche[/ES]. À toi de le répéter !", "el coche")]
        public void Demandes_d_Adam_114(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // #114 : les messages BRUTS de Lucía tels qu'enregistrés (messages 12474 à 12506 du retest), sauts de ligne compris.
        // Cause de l'essai 1 : « en espagnol » APRÈS la demande (« Attention, en espagnol le rr… ») bloquait tout le message.
        [Theory]
        [InlineData("D'accord, on fait de la prononciation !\n\n[COMPREHENSION_SUPPRIMEE]dernier[/COMPREHENSION_SUPPRIMEE]\n\nÉcoute bien ce mot et répète-le après moi : [ES]perro[/ES]\n\nAttention, en espagnol le \"rr\" se roule bien fort, c'est très différent du \"r\" français.", "perro")]
        [InlineData("¡Muy bien, Adam! \"Perro\" — le rr bien roulé, c'est exactement ça.\n\n[ARDOISE]\nperro\n[/ARDOISE]\n\nOn essaie un autre mot avec le même son ? Écoute et répète : [ES]carro[/ES]", "carro")]
        [InlineData("Pas encore tout à fait, Adam, mais tu y es presque. Réessaie en m'écoutant bien : [ES]carro[/ES]", "carro")]
        [InlineData("D'accord, Adam, on continue la prononciation !\n\n[ARDOISE]\npero\n[/ARDOISE]\n\nÉcoute bien, un seul \"r\" cette fois, c'est plus doux : [ES]pero[/ES]\n\nTu peux répéter ?", "pero")]
        [InlineData("¡Muy bien! [ES]Pedro olvidó su mochila, es correcto.[/ES] También se levantó temprano, desayunó rápido y fue a la escuela en bicicleta — la idea principal la captaste bien.\n\n[ES]Vale, vamos a practicar la pronunciación. Repite: perro.[/ES]\n\nAdelante, dilo al micrófono cuando estés listo.", "perro")]
        public void Messages_bruts_de_Lucia_114(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // #114 v2 (Omar) : « Tu peux réessayer ? » seul compte parce que le message d'AVANT était une demande (12500 → 12502, 12504 → 12506).
        private const string Message12500 = "Pas encore tout à fait, Adam, mais tu y es presque. Réessaie en m'écoutant bien : [ES]carro[/ES]";
        private const string Message12504 = "D'accord, Adam, on continue la prononciation !\n\n[ARDOISE]\npero\n[/ARDOISE]\n\nÉcoute bien, un seul \"r\" cette fois, c'est plus doux : [ES]pero[/ES]\n\nTu peux répéter ?";

        [Theory]
        [InlineData("Pas encore, Adam : tu répètes \"perro\", mais on travaille un autre mot maintenant.\n\n[ARDOISE]\ncarro\n[/ARDOISE]\n\nÉcoute bien la première lettre, elle n'est pas pareille que dans \"perro\" : [ES]carro[/ES]\n\nTu peux réessayer ?", "carro", Message12500)]
        [InlineData("Pas encore, Adam : \"perro\" a le rr qui roule fort, mais \"pero\" n'a qu'un seul r, bien plus doux et rapide.\n\n[ARDOISE]\npero\n[/ARDOISE]\n\nEssaie de dire juste \"pe\" puis \"ro\" très vite à la suite, sans rouler la langue : [ES]pero[/ES]\n\nTu peux réessayer ?", "pero", Message12504)]
        [InlineData("Presque ! [ES]carro[/ES]. Réessaie !", "carro", "Écoute et répète : [ES]carro[/ES]")]
        public void Reessaie_apres_une_demande_114_v2(string parole, string attendu, string avant)
        {
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es", avant));
            Assert.Equal(attendu, PrononciationEnLangue.CibleDuFil([avant, parole], "es"));
        }

        // 🟠 1 d'Omar (v2) : « réessaie » après la CORRECTION d'un exercice, sans demande de prononciation avant.
        [Theory]
        [InlineData("Non, ce n'est pas [ES]soy[/ES]. Réessaie !")]
        [InlineData("Pas tout à fait : tu as écrit [ES]yo hablas[/ES]. Réessaie !")]
        [InlineData("Ce n'est pas le bon temps : [ES]voy[/ES]. À toi de réessayer !")]
        [InlineData("Presque ! Attention à l'accord : [ES]la ciudad es muy bonito[/ES]. Tu peux réessayer ?")]
        [InlineData("Réessaie : [ES]ayer yo (ir) al cine[/ES]")]
        [InlineData("Réessaie : [ES]Yo fui al cine y tú[/ES]")]
        public void Reessaie_sur_une_correction_114_v2(string parole)
        {
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es", "Conjugue le verbe [ES]ser[/ES] avec yo."));
        }

        // Même après une vraie demande, une correction marquée ou une parenthèse reste une correction.
        [Theory]
        [InlineData("Non, ce n'est pas [ES]soy[/ES]. Réessaie !")]
        [InlineData("Pas tout à fait : tu as écrit [ES]yo hablas[/ES]. Réessaie !")]
        [InlineData("Réessaie : [ES]ayer yo (ir) al cine[/ES]")]
        public void Correction_apres_une_demande_114_v2(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es", "Écoute et répète : [ES]carro[/ES]"));

        // 🟠 2 d'Omar (v2) : un ordre DANS la balise suivi d'un choix ou d'une consigne.
        [Theory]
        [InlineData("[ES]Di: sí o no.[/ES]")]
        [InlineData("[ES]Lee la frase y di: verdadero o falso.[/ES]")]
        [InlineData("[ES]Responde con una palabra. Di: grande o pequeño.[/ES]")]
        [InlineData("[ES]Di: el contrario de grande.[/ES]")]
        [InlineData("[ES]Repite: el pretérito de ir.[/ES]")]
        [InlineData("[ES]Pronuncia: la palabra que significa chien.[/ES]")]
        public void Choix_ou_consigne_dans_la_balise_114_v2(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // 🟠 3 d'Omar (v2) : une demande de sens ou de traduction dans la phrase SUIVANTE.
        [Theory]
        [InlineData("Écoute et répète : [ES]perro[/ES]. Tu sais ce que ça veut dire ?")]
        [InlineData("Répète : [ES]el perro[/ES]. Et maintenant, dis-le en français !")]
        [InlineData("Répète : [ES]el perro[/ES]\nTraduis maintenant ce mot.")]
        [InlineData("Répète : [ES]el perro[/ES]. Comment dit-on « le chat » ?")]
        public void Traduction_dans_la_suite_du_message_114_v2(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // Ce qui doit rester détecté (Omar v2) + 🟡 #1 : « Peux-tu répéter ? » sans « le ».
        [Theory]
        [InlineData("Écoute bien ce mot et répète-le après moi : [ES]perro[/ES]\nAttention, en espagnol le rr se roule", "perro")]
        [InlineData("[ES]carro[/ES] Peux-tu répéter ?", "carro")]
        [InlineData("[ES]Ahora di: perro.[/ES]", "perro")]
        [InlineData("[ES]Di: hola.[/ES]", "hola")]
        public void Toujours_detecte_114_v2(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // #114 : « en espagnol » / « veut dire quoi ? » DANS la phrase de la demande bloquent toujours.
        [Theory]
        [InlineData("Répète en espagnol : [ES]el perro[/ES]")]
        [InlineData("Répète : [ES]el perro[/ES], ça veut dire quoi ?")]
        [InlineData("Traduis puis répète : [ES]el perro[/ES]")]
        [InlineData("Répète : [ES]el perro[/ES] et traduis-le.")]
        public void Traduction_dans_la_phrase_de_la_demande_114(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // #114 : des messages ORDINAIRES de même forme (français ET espagnol) ne déclenchent toujours rien.
        [Theory]
        [InlineData("Super, tu prononces bien [ES]el perro[/ES] ! Quelle est ta couleur préférée ?")]   // 🟡 #1 d'Omar (v2)
        [InlineData("Je te dis : [ES]hola[/ES], et toi tu réponds quoi ?")]                              // 🟡 #1 d'Omar (v2)
        [InlineData("Répète : [ES]ser[/ES] ou [ES]estar[/ES] ?")]                                      // un choix
        [InlineData("Réessaie de conjuguer le verbe [ES]hablar[/ES] avec yo.")]
        [InlineData("Réessaie : [ES]Yo ___ español[/ES]")]
        [InlineData("Réessaie : quel est le pluriel de [ES]el libro[/ES] ?")]
        [InlineData("[ES]Repite: ¿Cómo te llamas?[/ES]")]
        [InlineData("[ES]Muy bien. Repite después de mí.[/ES]")]
        [InlineData("[ES]Di: ¿qué hiciste ayer?[/ES]")]
        [InlineData("[ES]Dime: ¿cuántos años tienes?[/ES]")]
        [InlineData("[ES]Vale, vamos a practicar. Responde: tengo doce años.[/ES]")]
        [InlineData("[ES]Escribe: el perro come.[/ES]")]
        [InlineData("[ES]Completa: el perro ___ grande.[/ES]")]
        [InlineData("[ES]Traduce: el perro.[/ES]")]
        [InlineData("[ES]Muy bien, repite conmigo la frase completa la próxima vez.[/ES]")]
        [InlineData("[ES]El perro[/ES] veut dire le chien. Tu peux me dire une phrase avec ce mot ?")]
        [InlineData("[ES]El perro[/ES] : tu peux répéter la phrase entière en français ?")]
        [InlineData("[ES]perro[/ES], tu répètes souvent ce mot !")]
        [InlineData("Lucía te répète : [ES]perro[/ES].")]
        public void Pas_une_demande_114(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // ESPAGNOL SEULEMENT dans ce lot : anglais, allemand, italien attendent l'essai réel de Min's.
        [Theory]
        [InlineData("Sprich nach: [DE]Guten Morgen[/DE]", "de")]
        [InlineData("Ripeti: [IT]la macchina[/IT]", "it")]
        [InlineData("Repeat after me: [EN]I am twelve[/EN]", "en")]
        [InlineData("Sprich nach: [DE]Guten Morgen[/DE]", "es")] // la balise d'une autre langue
        [InlineData("Your turn: [EN]What did you do yesterday?[/EN]", "en")]
        [InlineData("Say the past tense of [EN]go[/EN].", "en")]
        public void Autres_langues_pas_jugees(string parole, string langue) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, langue));

        [Theory]
        [InlineData("es", "es")]
        [InlineData("ES", "es")]
        [InlineData("en", null)]
        [InlineData("de", null)]
        [InlineData("it", null)]
        [InlineData("zh", null)] // jamais mesuré
        [InlineData("ar", null)]
        [InlineData("fr", null)]
        [InlineData(null, null)]
        public void Langues_concernees(string? code, string? attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.LangueDuCours(code));

        [Theory]
        [InlineData(2, "Tengo doce años", true)]
        [InlineData(1, "el coche", true)]
        [InlineData(10, "Tengo doce años", false)] // trop long : le son n'est pas gardé
        [InlineData(2, "Me llamo Ana y tengo doce años y vivo en Madrid con mi familia", false)]
        public void Tour_court(int secondes, string texte, bool attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.TourCourt(secondes * Seconde, texte));

        // ---------------------------------------------------------------- le jugement au son (réponses simulées)

        private static VerdictSon Juger(string cible, string langue, string references, string entendu) =>
            PrononciationEnLangue.Juger(
                $"{{\"ipa\":\"{entendu}\"}}", cible,
                PrononciationEnLangue.LireReferences($"{{\"ipa\":[{references}]}}", langue), langue);

        private const string MeLlamo = "\"me ˈʝamo\",\"me ˈʎamo\",\"me ˈʃamo\"";
        private const string TengoDoce = "\"ˈteŋɡo ˈdoθe ˈaɲos\",\"ˈteŋɡo ˈdose ˈaɲos\"";
        private const string ElCoche = "\"el ˈkotʃe\"";

        [Theory]
        [InlineData("meˈʝamo", true)]      // dit juste, collé
        [InlineData("me ʎaːmo", true)]     // longueur, variante
        [InlineData("mi ʝamo", true)]      // un son d'écart sur 6 : toléré
        [InlineData("me lamo", true)]      // « ll » à la française : un son d'écart, toléré (🟡 choix indulgent)
        [InlineData("le tʃamo", false)]    // deux sons d'écart
        [InlineData("me ʝamoɾa", false)]   // autre chose
        [InlineData("", false)]            // rien de clair
        public void Me_llamo(string entendu, bool juste) =>
            Assert.Equal(juste, Juger("Me llamo", "es", MeLlamo, entendu).Juste);

        [Theory]
        [InlineData("ˈteŋɡo ˈdoθe ˈaɲos", true)] // Espagne
        [InlineData("tenɡo dose aɲos", true)]    // Amérique latine
        [InlineData("tengo dose anos", true)]    // « ñ » dit « n » : un son sur 13, toléré
        [InlineData("tango dos anos", false)]    // trois sons d'écart
        [InlineData("tango doce anos", false)]   // deux sons d'écart sur 13 : plus toléré (contrôle d'Omar)
        [InlineData("tango doθe aɲos", true)]    // un seul son d'écart
        [InlineData("teŋɡo doθe", false)]        // la moitié de la phrase
        public void Tengo_doce_anos(string entendu, bool juste) =>
            Assert.Equal(juste, Juger("Tengo doce años", "es", TengoDoce, entendu).Juste);

        [Theory]
        [InlineData("el ˈkotʃe", true)]
        [InlineData("ɛl kɔtʃe", true)]   // ouverture des voyelles
        [InlineData("el koʃe", true)]    // un son d'écart sur 6
        [InlineData("el koʃɔ̃", false)]   // « el cochon »
        [InlineData("la kotʃe", false)]  // « la coche » : deux sons d'écart
        public void El_coche(string entendu, bool juste) =>
            Assert.Equal(juste, Juger("el coche", "es", ElCoche, entendu).Juste);

        // LE R ROULÉ RESTE DISTINCT : « perro » ≠ « pero », « carro » ≠ « caro » (la difficulté classique de l'espagnol).
        [Theory]
        [InlineData("perro", "\"ˈpero\"", "ˈpero", true)]       // r roulé
        [InlineData("perro", "\"ˈpero\"", "ˈperro", true)]      // « rr » écrit en double par l'oreille
        [InlineData("perro", "\"ˈpero\"", "ˈpeɾo", false)]      // dit « pero »
        [InlineData("pero", "\"ˈpeɾo\"", "ˈpero", false)]       // dit « perro »
        [InlineData("carro", "\"ˈkaro\"", "ˈkaɾo", false)]      // dit « caro »
        [InlineData("caro", "\"ˈkaɾo\"", "ˈkaɾo", true)]
        [InlineData("rojo", "\"ˈroxo\"", "ˈɾoxo", false)]       // r initial non roulé
        [InlineData("por favor", "\"poɾ faˈβoɾ\"", "por faˈβor", true)] // devant consonne et en fin de mot : pas de différence
        public void R_roule(string cible, string references, string entendu, bool juste) =>
            Assert.Equal(juste, Juger(cible, "es", references, entendu).Juste);

        [Fact]
        public void Le_refus_garde_ce_que_l_oreille_a_entendu_pour_le_professeur()
        {
            var verdict = Juger("el coche", "es", ElCoche, "la kotʃe");
            Assert.False(verdict.Juste);
            Assert.Equal("/lakoCe/", verdict.Entendu);
        }

        [Fact]
        public void Reponse_illisible_vaut_refus_sans_entendu()
        {
            var verdict = PrononciationEnLangue.Juger("je ne sais pas", "el coche",
                PrononciationEnLangue.LireReferences("{\"ipa\":[\"el kotʃe\"]}", "es"), "es");
            Assert.False(verdict.Juste);
            Assert.Equal(string.Empty, verdict.Entendu);
        }

        [Theory]
        [InlineData("ˈɡatto", "it", "gato")]        // consonnes doubles
        [InlineData("ˈβaso", "es", "baso")]         // allophone
        [InlineData("ˈθjelo", "es", "sjelo")]       // seseo
        [InlineData("ɪç", "de", "ix")]              // ich / ach
        [InlineData("ˈaɲo", "es", "aɲo")]           // le « ñ » reste
        public void Normalisation(string ipa, string langue, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.Normaliser(ipa, langue));

        [Fact]
        public void Anglais_normalise_comme_au_primaire() =>
            Assert.Equal(RegleVerificationSon.NormaliserIpaAnglaise("aɪ æm ˈtwɛlv"), PrononciationEnLangue.Normaliser("aɪ æm ˈtwɛlv", "en"));

        // ---------------------------------------------------------------- ce que voient l'élève et le professeur

        [Fact]
        public void Texte_de_l_eleve_sans_transcription()
        {
            Assert.Equal("J'ai prononcé « Me llamo ».", PrononciationEnLangue.TexteDeLEleve(new VerdictSon("Me llamo", "", true)));
            Assert.Equal("J'ai essayé de prononcer « Me llamo ».", PrononciationEnLangue.TexteDeLEleve(new VerdictSon("Me llamo", "/lelamo/", false)));
        }

        [Fact]
        public void Fait_pour_le_professeur()
        {
            var juste = PrononciationEnLangue.FaitPourLeProfesseur(new VerdictSon("el coche", "", true), "es");
            Assert.Contains("Bonne prononciation", juste);
            Assert.Contains("ne le lui fais PAS redire", juste);

            var faux = PrononciationEnLangue.FaitPourLeProfesseur(new VerdictSon("el coche", "/lakoCe/", false), "es");
            Assert.Contains("Mauvaise prononciation", faux);
            Assert.Contains("[ES]el coche[/ES]", faux);
            Assert.Contains("/lakoCe/", faux);
            Assert.Contains("Ne parle jamais de cet outil", faux);
        }
    }
}
