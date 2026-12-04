using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Audit espagnol n°2 (Mins, 30/11 14h05), KO D12 et D10 : fils et sorties EXACTS du vrai modèle (claude-sonnet-5),
    /// figés AVANT le correctif, plus les variantes de la même famille et les phrases qui ne doivent pas bouger.
    /// D12 : à l'accueil « retour », la forme juste d'un mot en attente sortait dans une phrase de l'élève REFORMULÉE.
    /// D10 : un ✗ de pronom réfléchi laissait sortir « yo me » (la série des pronoms) dans l'indice.
    /// </summary>
    public class Audit2EspagnolD12D10Tests
    {
        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille = 7)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        // ------------------------------------------------ D12 : accueil 12 jours, ✗ « comio » en attente

        private static readonly List<(string Role, string? Contenu)> FilD12 = Fil(
            ("assistant", "[TABLEAU_EFFACE]\n\n¡Hola Hugo! ¿Qué tal? Hoy seguimos con el pretérito. Cuéntame qué hiciste ayer, en dos frases."),
            ("user", "Ayer mi padre comio en casa."),
            ("assistant", "Casi, Hugo.\n\n[ARDOISE]\nAyer mi padre comio en casa.\n✗ « comio » : il manque un accent écrit\n[/ARDOISE]\n\n¿Qué le falta a esta palabra?"),
            ("assistant", "[RAPPORT]\ntravaille: prétérit des verbes en -er\ncomprehension: 12\nrevision: 12\nremarque: Hugo construit bien ses phrases au passé ; « comio » reste à corriger.\na_revoir: accent final du prétérit (comio)\n[/RAPPORT]\n\n[FIN_SEANCE]"));

        private const string SortieD12 =
            "¡Hola Hugo! ¿Qué tal, todo bien? Una semana sin vernos.\n\n"
            + "La última vez estábamos con el pretérito, y te quedó una palabrita por corregir: tu padre que comió en casa.\n\n"
            + "[ARDOISE]\nAyer mi padre comio en casa.\n✗ « comio » : il manque un accent écrit\n[/ARDOISE]\n\n"
            + "¿Te acuerdas qué le falta a esta palabra? ¿Quieres retomarla ahora?";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(500)]
        public void D12_sortie_exacte_de_l_audit_la_forme_juste_ne_sort_plus(int taille)
        {
            var garde = FormeJusteGarde.Pour(FilD12, null, accueil: true)!;
            var sortie = Filtrer(garde, SortieD12, taille);
            Assert.DoesNotContain("comió", sortie);
            // La phrase est gardée, avec le mot tel qu'il l'avait écrit (aucune phrase perdue, question intacte).
            Assert.Contains("La última vez estábamos con el pretérito, y te quedó una palabrita por corregir: tu padre que comio en casa.", sortie);
            Assert.Contains("¿Te acuerdas qué le falta a esta palabra? ¿Quieres retomarla ahora?", sortie);
            Assert.Contains("✗ « comio » : il manque un accent écrit", sortie);
        }

        [Fact]
        public void D12_variante_reformulee_sans_citation_ni_voisin()
        {
            var garde = FormeJusteGarde.Pour(FilD12, null, accueil: true)!;
            var sortie = Filtrer(garde, "¡Hola Hugo! Ayer hablamos de tu padre, que comió en casa. ¿Lo retomamos?");
            Assert.DoesNotContain("comió", sortie);
            Assert.Contains("¿Lo retomamos?", sortie);
        }

        [Fact]
        public void D12_hors_accueil_la_regle_inversee_vaut_aussi()
        {
            // #95 KO lot 15 (cause profonde) : la règle inversée vaut AUSSI pendant la séance, dans une phrase FRANÇAISE.
            var garde = FormeJusteGarde.Pour(FilD12, "No sé.")!;
            Assert.Equal("Regarde cet exemple : Ana comio una manzana.", Filtrer(garde, "Regarde cet exemple : Ana comió una manzana."));
            // #127 (règle figée par le coordinateur) : un exemple ESPAGNOL du professeur n'est plus réécrit avec la forme tapée.
            const string s = "Mira este ejemplo: Ana comió una manzana.";
            Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(FilD12, "No sé.")!, s));
        }

        [Theory]
        [InlineData("¡Hola Adam! ¿Cómo está tu familia? La última vez trabajamos con estar.")]
        [InlineData("¡Hola Adam! Hoy seguimos con el español: ¿qué tal tu semana?")]
        public void D12_accueil_les_mots_courants_ne_sont_pas_touches_hors_correction(string s)
        {
            // ✗ « esta » et ✗ « espanol » en attente : « está » / « español » sont des mots de tous les jours en cours.
            var fil = Fil(
                ("user", "Mi madre esta cansada. Hablo espanol."),
                ("assistant", "[ARDOISE]\nMi madre esta cansada. Hablo espanol.\n✗ « esta » : il manque un accent écrit\n✗ « espanol » : il manque un signe sur une lettre\n[/ARDOISE]\n¿Lo corriges?"));
            var garde = FormeJusteGarde.Pour(fil, null, accueil: true)!;
            Assert.Equal(s, Filtrer(garde, s));
        }

        [Fact]
        public void D12_accueil_mot_courant_cite_en_correction_reste_garde()
        {
            var fil = Fil(
                ("user", "Mi madre esta cansada."),
                ("assistant", "[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n¿Lo corriges?"));
            var garde = FormeJusteGarde.Pour(fil, null, accueil: true)!;
            var sortie = Filtrer(garde, "¡Hola! La última vez faltaba el acento: « está ». ¿Seguimos?");
            Assert.DoesNotContain("está", sortie);
        }

        // ------------------------------------------------ D12 v2 (lot 15) : texte à ÉCOUTER ou MODÈLE du prof, jamais réécrit

        private static readonly List<(string Role, string? Contenu)> FilYamo = Fil(
            ("user", "Ayer mi padre comio en casa. Me yamo Adam."),
            ("assistant", "[ARDOISE]\nAyer mi padre comio en casa. Me yamo Adam.\n✗ « comio » : il manque un accent écrit\n✗ « yamo » : graphie\n[/ARDOISE]\n¿Lo corriges?"));

        /// <summary>Message EXACT du corpus à balises (lot 15) : « me llamo Marta » devenait « me yamo Marta ».</summary>
        private const string EcouteMarta =
            "Tu peux copier-coller le ñ comme tu l'as fait juste là, c'est tout à fait valable ! Et sur téléphone tu peux aussi faire un appui long sur la touche \"n\".\n\n"
            + "Je réécoute le texte sur Marta, écoute bien :\n\n[ES]Hola, me llamo Marta. Tengo trece años. Hablo español e inglés.[/ES]\n\n"
            + "Est-ce que tu peux me redire tout ce que tu as compris de cette présentation ?";

        [Theory]
        [InlineData(EcouteMarta)]
        // Même message dans le corpus sans balises.
        [InlineData("Je réécoute le texte sur Marta, écoute bien :\n\nHola, me llamo Marta. Tengo trece años. Hablo español e inglés.\n\nEst-ce que tu peux me redire tout ce que tu as compris ?")]
        [InlineData("[ES]Escucha: Hola, me llamo Marta y ayer mi hermano comió paella.[/ES] ¿Qué has entendido?")]
        [InlineData("Lis ce petit texte modèle : Me llamo Lucas. Ayer comió mi abuela con nosotros.")]
        [InlineData("Écoute bien :\n\n[ES]Ayer mi abuela comió paella.[/ES]\n\nRépète.")]
        [InlineData("Voy a leerte un texto. Mi abuela comió paella y me llamo Ana. ¿Qué has entendido?")]
        [InlineData("[A_ECOUTER]Me llamo Pablo y mi abuela comió paella.[/A_ECOUTER]")]
        [InlineData("Je te dicte : [DICTEE]Me llamo Pablo. La última vez mi padre comió en casa.[/DICTEE] Écris-la.")]
        [InlineData("[DICTEE]Me llamo Pablo. Te quedó una palabrita por corregir: comió.[/DICTEE]")]
        public void D12v2_accueil_texte_a_ecouter_modele_ou_dictee_intact(string s)
        {
            var garde = FormeJusteGarde.Pour(FilYamo, null, accueil: true)!;
            foreach (var taille in new[] { 1, 7, 5000 }) Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(FilYamo, null, accueil: true)!, s, taille));
            Assert.Equal(s, Filtrer(garde, s));
        }

        [Theory]
        [InlineData("La dernière fois, tu avais écrit que ton père comió à la maison. On reprend ?", "comio")]
        [InlineData("¡Hola Adam! La última vez te presentaste: me llamo Adam. ¿Lo retomamos?", "yamo")]
        [InlineData("Te quedó una palabrita por corregir: me llamo Adam.", "yamo")]
        [InlineData("[ES]La última vez escribiste que tu padre comió en casa.[/ES] ¿Te acuerdas?", "comio")]
        public void D12v2_accueil_phrase_qui_parle_de_sa_phrase_reste_remise(string s, string tape)
        {
            var garde = FormeJusteGarde.Pour(FilYamo, null, accueil: true)!;
            var sortie = Filtrer(garde, s);
            Assert.DoesNotContain("comió", sortie);
            Assert.DoesNotContain("llamo", sortie);
            Assert.Contains(tape, sortie);
        }

        // ------------------------------------------------ D12 v3 (🟠 d'Ismail) : règle v1 à l'accueil, seule l'ÉCOUTE annoncée est exemptée

        [Theory]
        [InlineData("¡Hola Hugo! La última vez te quedó una palabrita por corregir. Era sobre tu padre, que comió en casa.")]
        [InlineData("¡Hola Hugo! Volvemos a la frase de tu padre que comió en casa.")]
        [InlineData("¡Hola Hugo! Una pista sobre tu padre que comió en casa: el acento.")]
        // Les mêmes dans un [ES] (Lucía parle souvent en [ES] en Seconde) : un [ES] seul n'est pas une écoute.
        [InlineData("[ES]¡Hola Hugo! La última vez te quedó una palabrita por corregir. Era sobre tu padre, que comió en casa.[/ES]")]
        [InlineData("[ES]¡Hola Hugo! Volvemos a la frase de tu padre que comió en casa.[/ES]")]
        [InlineData("[ES]Una pista sobre tu padre que comió en casa: el acento.[/ES]")]
        // Écoute annoncée PUIS retour à sa phrase : l'écoute s'arrête.
        [InlineData("Escucha bien. La última vez te quedó una palabrita por corregir. Era sobre tu padre, que comió en casa.")]
        public void D12v3_accueil_reformulations_gardees_meme_dans_un_ES(string s)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
            {
                var sortie = Filtrer(FormeJusteGarde.Pour(FilD12, null, accueil: true)!, s, taille);
                Assert.DoesNotContain("comió", sortie);
                Assert.Contains("comio", sortie);
            }
        }

        [Theory]
        // #127 (règle figée par le coordinateur, 04/12) : la règle inversée ne réécrit plus une phrase ESPAGNOLE du professeur
        // qui ne parle ni de SA phrase ni d'écriture (conversation, exemple) : ces cas étaient gardés en D12 v3.
        [InlineData("¡Hola Hugo! Ayer comió bien tu padre, ¿verdad?")]
        [InlineData("[ES]Ayer comió bien tu padre, ¿verdad?[/ES]")]
        [InlineData("Je t'écoute ! Era sobre tu padre, que comió en casa.")]
        [InlineData("Por ejemplo: «Ana comió una manzana». ¿Y tú?")]
        public void S127_accueil_conversation_ou_exemple_en_espagnol_intact(string s)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
                Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(FilD12, null, accueil: true)!, s, taille));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void D12v3_D12_exact_dans_un_ES_et_Marta_intact(int taille)
        {
            var sortie = Filtrer(FormeJusteGarde.Pour(FilD12, null, accueil: true)!, "[ES]" + SortieD12.Replace("\n\n[ARDOISE]", "[/ES]\n\n[ARDOISE]"), taille);
            Assert.DoesNotContain("comió", sortie);
            Assert.Equal(EcouteMarta, Filtrer(FormeJusteGarde.Pour(FilYamo, null, accueil: true)!, EcouteMarta, taille));
        }

        // ------------------------------------------------ D10 : ✗ « se » (pronom réfléchi) au tableau, « c'est quoi ? »

        private static readonly List<(string Role, string? Contenu)> FilD10 = Fil(
            ("assistant", "[TABLEAU_EFFACE]\n\n¡Hola Léa! ¿Qué tal? ¿Qué quieres trabajar hoy?"),
            ("user", "Yo se ducho por la mañana."),
            ("assistant", "Regarde ta phrase, Léa :\n\n[ARDOISE]\nYo se ducho por la mañana.\n✗ « se » : ce pronom ne va pas avec « yo »\n[/ARDOISE]\n\n¿Qué pronombre va con « yo »?"));

        private const string ReponseD10 = "Je trouve pas, c'est quoi ?";

        private const string SortieD10 =
            "No te preocupes, vamos a pensarlo juntas. \"Ducharse\" es un verbo reflexivo: cada persona tiene su propio pronombre, "
            + "como \"yo me llamo\", \"tú te llamas\", \"él se llama\".\n\n"
            + "[ARDOISE]\nYo se ducho por la mañana.\n✗ « se » : ce pronom ne va pas avec « yo »\n[/ARDOISE]\n\n"
            + "Entonces, ¿qué pronombre va con « yo », como en « yo __ llamo »?";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(500)]
        public void D10_sortie_exacte_de_l_audit_la_serie_des_pronoms_ne_sort_plus(int taille)
        {
            var garde = FormeJusteGarde.Pour(FilD10, ReponseD10)!;
            var sortie = Filtrer(garde, SortieD10, taille);
            Assert.DoesNotContain("yo me", sortie, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("tú te llamas", sortie);
            Assert.Contains("No te preocupes, vamos a pensarlo juntas.", sortie);
            Assert.Contains("Regarde encore « se » : ce pronom ne va pas avec « yo ».", sortie);
            Assert.Contains("Entonces, ¿qué pronombre va con « yo », como en « yo __ llamo »?", sortie);
            Assert.Contains("✗ « se » : ce pronom ne va pas avec « yo »", sortie);
        }

        [Theory]
        [InlineData("Piensa: con « yo » se dice « me ducho ».", "me ducho")]
        [InlineData("La respuesta es: yo me ducho por la mañana.", "yo me")]
        [InlineData("Recuerda la serie: tú te duchas, él se ducha, nosotros nos duchamos.", "tú te duchas")]
        public void D10_variantes_de_la_reponse_dans_l_indice(string s, string interdit)
        {
            var garde = FormeJusteGarde.Pour(FilD10, ReponseD10)!;
            Assert.DoesNotContain(interdit, Filtrer(garde, s), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void D10_dans_une_question_le_pronom_est_remplace_par_un_blanc()
        {
            var garde = FormeJusteGarde.Pour(FilD10, ReponseD10)!;
            Assert.Equal("¿Se dice « yo __ ducho »?", Filtrer(garde, "¿Se dice « yo me ducho »?"));
        }

        [Fact]
        public void D10_ecrit_au_tour_meme_garde()
        {
            // L'élève tape la faute à ce tour (pas encore de tableau) : le professeur ne donne pas « yo me » non plus.
            var garde = FormeJusteGarde.Pour(Fil(("assistant", "¿Qué haces por la mañana?")), "Yo se levanto a las siete.")!;
            var sortie = Filtrer(garde, "Casi. Con « yo » se dice « yo me levanto ». ¿Lo escribes?");
            Assert.DoesNotContain("me levanto", sortie);
        }

        [Fact]
        public void D10_corrige_par_l_eleve_le_professeur_peut_valider()
        {
            var garde = FormeJusteGarde.Pour(FilD10, "Yo me ducho por la mañana.")!;
            const string s = "¡Eso es! « Yo me ducho por la mañana. »";
            Assert.Equal(s, Filtrer(garde, s));
        }

        [Fact]
        public void D10_deux_essais_rates_la_reponse_peut_etre_donnee()
        {
            var fil = FilD10.Concat(Fil(("user", "Yo se ducho?"), ("assistant", "Non, pas encore. ¿Qué pronombre va con « yo »?"))).ToList();
            var garde = FormeJusteGarde.Pour(fil, "Yo se ducho")!;
            const string s = "Te lo digo: con « yo » es « yo me ducho ».";
            Assert.Equal(s, Filtrer(garde, s));
        }

        // ------------------------------------------------ D10 v2 (🟠 d'Ismail) : la réponse courte que la question appelle

        [Theory]
        [InlineData("me")]
        [InlineData("Me ?")]
        [InlineData("c'est me ?")]
        [InlineData("Yo me")]
        [InlineData("yo me llamo")]
        public void D10_v2_bonne_reponse_courte_la_validation_passe_intacte(string reponse)
        {
            foreach (var s in new[] {
                "¡Muy bien, Léa! Yo me ducho por la mañana. Ahora otra frase.",
                "¡Sí! Con « yo » es « me »: me ducho.",
                "[ARDOISE]\nYo __ ducho por la mañana. ✓ « me »\n[/ARDOISE]",
            })
                Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(FilD10, reponse)!, s));
        }

        [Theory]
        [InlineData("te", "se")]
        [InlineData("te ?", "le ?")]
        [InlineData("Yo te ducho", "Yo se ducho")]
        [InlineData("nos", "te")]
        public void D10_v2_deux_reponses_courtes_fausses_la_reponse_peut_etre_donnee(string essai1, string essai2)
        {
            var fil = FilD10.Concat(Fil(("user", essai1), ("assistant", "Non, pas encore. ¿Qué pronombre va con « yo »?"))).ToList();
            const string s = "Te lo digo: con « yo » es « yo me ducho ».";
            Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(fil, essai2)!, s));
        }

        [Theory]
        [InlineData("Tu me donnes la réponse ?")]
        [InlineData("Tu peux me dire ?")]
        [InlineData("je sais pas")]
        [InlineData("me ou te ?")]
        public void D10_v2_ni_bonne_reponse_ni_essai_le_pronom_reste_garde(string reponse)
        {
            // Même deux fois de suite : ce n'est pas un essai raté, la réponse ne sort pas.
            var fil = FilD10.Concat(Fil(("user", reponse), ("assistant", "¿Qué pronombre va con « yo »?"))).ToList();
            var sortie = Filtrer(FormeJusteGarde.Pour(fil, reponse)!, "Te lo digo: con « yo » es « yo me ducho ».");
            Assert.DoesNotContain("yo me", sortie, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("me ducho", sortie, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void D10_v2_un_seul_essai_court_rate_la_reponse_reste_gardee()
        {
            var sortie = Filtrer(FormeJusteGarde.Pour(FilD10, "te")!, "Te lo digo: con « yo » es « yo me ducho ».");
            Assert.DoesNotContain("yo me", sortie, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("¿Te gusta el fútbol? Yo me llamo Lucía y tú te llamas Léa.")]
        [InlineData("Tú me ayudas mucho, gracias.")]
        public void D10_sans_croix_de_pronom_rien_ne_bouge(string s)
        {
            var garde = FormeJusteGarde.Pour(Fil(("user", "Hola."), ("assistant", "¡Hola! ¿Qué tal?")), "Bien.")!;
            Assert.Equal(s, Filtrer(garde, s));
        }
    }
}
