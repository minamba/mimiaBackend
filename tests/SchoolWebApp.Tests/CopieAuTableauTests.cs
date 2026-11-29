using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #88 (Adam, CE1, Français, copie) : « le chat dort » (sans majuscule ni point) validé « Bien copié :
    /// « Le chat dort. » ». Juge seul, sans base ni modèle.
    /// </summary>
    public class CopieAuTableauTests
    {
        private const string Consigne88 =
            "On va s'entraîner à copier une phrase. Regarde bien le tableau :\n[ARDOISE]Le chat dort.[/ARDOISE]\n"
            + "Recopie-la exactement, avec la majuscule et le point !";

        private const string Relance88 = "Presque ! Regarde bien le dernier mot « dort » : il manque une lettre. Essaie encore.";

        private static CopieAuTableau.Verdict? Juger(string copie, params string[] prof) => CopieAuTableau.Juger(prof, copie);

        [Fact]
        public void Le_cas_du_signalement_sans_majuscule_ni_point_est_faux_apres_une_relance()
        {
            var v = Juger("le chat dort", Consigne88, Relance88);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Contains(v.Ecarts, e => e.Contains("majuscule au début"));
            Assert.Contains(v.Ecarts, e => e.Contains("le point à la fin"));
            Assert.Equal(2, v.Ecarts.Count);
            var fait = CopieAuTableau.Fait(v);
            Assert.Contains("n'est PAS juste", fait);
            Assert.Contains("bien copié", fait);
        }

        [Fact]
        public void La_premiere_copie_du_signalement_liste_les_trois_ecarts()
        {
            var v = Juger("le chat dor", Consigne88);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Equal(3, v.Ecarts.Count);
            Assert.Contains(v.Ecarts, e => e.Contains("« dor » au lieu de « dort »"));
        }

        [Theory]
        [InlineData("Le chat dort.")]
        [InlineData("Le chat dort .")]
        [InlineData("  Le  chat dort. ")]
        [InlineData("« Le chat dort. »")]
        public void Une_copie_exacte_est_juste(string copie)
        {
            var v = Juger(copie, Consigne88, Relance88);
            Assert.NotNull(v);
            Assert.True(v!.Juste);
            Assert.Contains("JUSTE", CopieAuTableau.Fait(v));
        }

        [Theory]
        [InlineData("Le chat dort", "il manque le point")]
        [InlineData("Le chat dort!", "« ! » au lieu de « . »")]
        [InlineData("le chat dort.", "majuscule au début")]
        [InlineData("Le chat dor.", "« dor » au lieu de « dort »")]
        [InlineData("Le Chat dort.", "« Chat » au lieu de « chat » (majuscule)")]
        public void Chaque_ecart_est_nomme(string copie, string ecart)
        {
            var v = Juger(copie, Consigne88);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Contains(v.Ecarts, e => e.Contains(ecart));
        }

        [Fact]
        public void Mot_manquant_ou_en_trop()
        {
            const string prof = "Recopie la phrase du tableau : [ARDOISE]Le petit chat noir dort sur le lit.[/ARDOISE]";
            Assert.Contains(Juger("Le petit chat dort sur le lit.", prof)!.Ecarts, e => e.Contains("il manque le mot « noir »"));
            Assert.Contains(Juger("Le petit chat noir dort sur le grand lit.", prof)!.Ecarts, e => e.Contains("le mot « grand » est en trop"));
        }

        [Fact]
        public void Accents_virgule_et_nom_propre()
        {
            const string prof = "Copie cette phrase dans ta zone de réponse : « Léa a été à l'école, puis à Paris. »";
            var v = Juger("Lea a ete a l'école puis a paris.", prof);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Contains(v.Ecarts, e => e.Contains("une virgule"));
            Assert.Contains(v.Ecarts, e => e.Contains("« ete » au lieu de « été » (accent)"));
            Assert.Contains(v.Ecarts, e => e.Contains("il manque la majuscule à « Paris »"));
            Assert.Contains(v.Ecarts, e => e.Contains("« Lea » au lieu de « Léa » (accent)"));
            Assert.True(Juger("Léa a été à l’école, puis à Paris.", prof)!.Juste);
        }

        [Theory]
        // Pas de consigne de copie.
        [InlineData("le chat dort", "Lis cette phrase à voix haute : [ARDOISE]Le chat dort.[/ARDOISE]")]
        // Transformation : la phrase attendue n'est pas celle du tableau.
        [InlineData("Le chat dormait.", "Recopie cette phrase en mettant le verbe au passé : [ARDOISE]Le chat dort.[/ARDOISE]")]
        [InlineData("Le chat dort.", "Recopie la phrase en corrigeant les erreurs : [ARDOISE]Le chat dor.[/ARDOISE]")]
        [InlineData("Les chats dorment.", "Recopie la phrase au pluriel : [ARDOISE]Le chat dort.[/ARDOISE]")]
        // L'élève fait autre chose.
        [InlineData("j'ai fini !", Consigne88)]
        [InlineData("c'est quoi un point ?", Consigne88)]
        [InlineData("dort", Consigne88)]
        [InlineData("", Consigne88)]
        public void Pas_de_verdict(string copie, string prof)
        {
            Assert.Null(Juger(copie, prof));
        }

        [Fact]
        public void Une_nouvelle_consigne_de_transformation_arrete_la_copie()
        {
            const string ensuite = "Bravo ! Maintenant, écris cette phrase au pluriel.";
            Assert.Null(Juger("Les chat dort.", Consigne88, ensuite));
        }

        [Fact]
        public void Une_relance_qui_parle_d_erreur_ne_coupe_pas_le_verdict()
        {
            const string relance = "Il y a encore une petite erreur, corrige ta copie : regarde le début et la fin.";
            var v = Juger("le chat dort", Consigne88, relance);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
        }

        [Fact]
        public void Un_mot_seul_sans_ponctuation_au_tableau()
        {
            const string prof = "Recopie ce mot : [ARDOISE]maison[/ARDOISE]";
            Assert.True(Juger("maison.", prof)!.Juste);
            Assert.True(Juger("maison", prof)!.Juste);
            Assert.False(Juger("maizon", prof)!.Juste);
        }

        // ---- v2 (CORRIGER d'Ismail, 29/11) : de faux FAUX ----

        [Theory]
        // 🟠1 Phrase du tableau qui n'est pas la réponse attendue : choix, trous, ponctuation à ajouter.
        [InlineData("Le chat est noir.", "Recopie la phrase avec le bon mot : « Le chat (et/est) noir. »")]
        [InlineData("Le chat est noir.", "Recopie la phrase : [ARDOISE]Le chat et/est noir.[/ARDOISE]")]
        [InlineData("Le chien dort.", "Copie la bonne réponse : « Le chat dort. » ou « Le chien dort. »")]
        [InlineData("Le chien dort.", "Recopie : « Le chat dort. » ou « Le chien dort. »")]
        [InlineData("verre", "Recopie le bon mot : « vert » ou « verre » ?")]
        [InlineData("verre", "Recopie : « vert » ou « verre » ?")]
        [InlineData("Le chat dort sur le lit.", "Recopie la phrase en ajoutant le mot qui manque : [ARDOISE]Le chat ___ sur le lit.[/ARDOISE]")]
        [InlineData("Le chat dort sur le lit.", "Recopie : [ARDOISE]Le chat … sur le lit.[/ARDOISE]")]
        [InlineData("Le chat dort.", "Recopie la phrase et ajoute la ponctuation : [ARDOISE]le chat dort[/ARDOISE]")]
        [InlineData("Le chat dort.", "Recopie cette phrase en mettant les majuscules et le point : « le chat dort »")]
        [InlineData("Le chat dort.", "Recopie et ponctue : [ARDOISE]Le chat dort[/ARDOISE]")]
        [InlineData("Le chat dort.", "Choisis la phrase juste et recopie-la : « Le chat dort. »")]
        [InlineData("Le chat dort.", "Recopie la phrase et entoure le verbe : « Le chat dort. »")]
        public void Pas_de_verdict_quand_la_phrase_du_tableau_n_est_pas_la_reponse(string copie, string prof)
        {
            Assert.Null(Juger(copie, prof));
        }

        [Fact]
        public void Phrase_sans_majuscule_au_tableau_n_a_jamais_de_verdict()
        {
            // v3 (Ismail) : une phrase au tableau sans majuscule n'est pas un modèle à recopier tel quel.
            const string prof = "Recopie : « le petit chat dort »";
            Assert.Null(Juger("le petit chat dort", prof));
            Assert.Null(Juger("Le petit chat dor.", prof));
        }

        [Theory]
        // v3 🟠 : copie identique au modèle volontairement fautif → pas de faux JUSTE.
        [InlineData("le chat dort", "Recopie cette phrase en mettant les majuscules et le point : « le chat dort »")]
        [InlineData("le chat dort.", "Recopie la phrase en mettant la majuscule : [ARDOISE]le chat dort.[/ARDOISE]")]
        public void Copie_inchangee_d_une_phrase_sans_majuscule_pas_de_verdict(string copie, string prof)
        {
            Assert.Null(Juger(copie, prof));
        }

        [Fact]
        public void Copie_corrigee_d_une_phrase_sans_majuscule_pas_de_faux_FAUX()
        {
            Assert.Null(Juger("Le chat dort.", "Recopie cette phrase en mettant les majuscules et le point : « le chat dort »"));
            Assert.Null(Juger("Le chat dort.", "Recopie la phrase en mettant la majuscule : [ARDOISE]le chat dort.[/ARDOISE]"));
        }

        [Fact]
        public void Un_mot_seul_sans_majuscule_reste_juge()
        {
            // La garde v3 ne vise que les phrases (2 mots ou plus) : un mot seul au tableau reste jugé.
            Assert.True(Juger("maison", "Recopie le mot : [ARDOISE]maison[/ARDOISE]")!.Juste);
        }

        [Fact]
        public void Ponctuation_finale_ajoutee_a_une_phrase_qui_n_en_a_pas()
        {
            Assert.True(Juger("Le chat dort !", "Recopie : [ARDOISE]Le chat dort[/ARDOISE]")!.Juste);
        }

        [Fact]
        public void La_consigne_du_signalement_garde_son_verdict()
        {
            // « avec la majuscule et le point » n'est pas une exclusion ; une relance « bonne réponse » non plus.
            Assert.False(Juger("le chat dort", Consigne88)!.Juste);
            Assert.False(Juger("le chat dort", "Bonne réponse ! " + Consigne88)!.Juste);
            Assert.True(Juger("Le chat dort...", "Recopie : [ARDOISE]Le chat dort…[/ARDOISE]")!.Juste);
        }

        [Theory]
        // 🟠2 Différences de saisie : pas des fautes.
        [InlineData("Ecole fermée demain.", "École fermée demain.")]
        [InlineData("A midi, je mange.", "À midi, je mange.")]
        [InlineData("Mon coeur bat vite.", "Mon cœur bat vite.")]
        [InlineData("Le chat dort...", "Le chat dort…")]
        public void Differences_de_saisie_ne_sont_pas_des_fautes(string copie, string modele)
        {
            var v = Juger(copie, $"Recopie : [ARDOISE]{modele}[/ARDOISE]");
            Assert.NotNull(v);
            Assert.True(v!.Juste);
        }

        [Fact]
        public void Accents_decomposes_NFD_dans_la_copie_ou_le_modele()
        {
            const string phrase = "Léa a été à l'école.";
            var nfd = phrase.Normalize(System.Text.NormalizationForm.FormD);
            Assert.True(Juger(nfd, $"Recopie : [ARDOISE]{phrase}[/ARDOISE]")!.Juste);
            Assert.True(Juger(phrase, $"Recopie : [ARDOISE]{nfd}[/ARDOISE]")!.Juste);
            // Une vraie faute d'accent (minuscule) reste une faute, et une seule.
            var v = Juger("Léa a ete à l'école.".Normalize(System.Text.NormalizationForm.FormD), $"Recopie : [ARDOISE]{phrase}[/ARDOISE]");
            Assert.False(v!.Juste);
            Assert.Equal("« ete » au lieu de « été » (accent)", Assert.Single(v.Ecarts));
        }

        [Fact]
        public void Les_minuscules_accentuees_restent_jugees()
        {
            var v = Juger("Il va a l'école.", "Recopie : [ARDOISE]Il va à l'école.[/ARDOISE]");
            Assert.False(v!.Juste);
            Assert.Contains(v.Ecarts, e => e.Contains("(accent)"));
        }

        [Theory]
        [InlineData("Avec plaisir ! Voici ta petite phrase :\n[ARDOISE]Le chien court vite.[/ARDOISE]\nRecopie cette phrase sur ton cahier, lettre par lettre.")]
        [InlineData("[ARDOISE]Le chien court vite.[/ARDOISE]\nRecopie cette phrase sur ton cahier, lettre par lettre. Quand tu as fini, écris-la ici pour que je vérifie !")]
        [InlineData("Voilà, je l'écris au tableau :\n[ARDOISE]Le chien court vite.[/ARDOISE]\nRecopie cette phrase sur ton cahier, lettre par lettre. Prends ton temps et écris-la complètement, puis tape-la ici.")]
        [InlineData("Je l'écris au tableau :\n[ARDOISE]Le chien court vite.[/ARDOISE]\nLis-la d'abord dans ta tête. Recopie cette phrase sur ton cahier, lettre par lettre, sans rien changer.")]
        [InlineData("D'accord ! J'écris une petite phrase au tableau :\n[ARDOISE]\nLe chien court vite.\n[/ARDOISE]\n✏️ Recopie cette phrase sur ton cahier, lettre par lettre, avec la majuscule et le point. Ensuite, écris-moi ta copie ici.")]
        [InlineData("Voici la petite phrase que j'ai choisie pour toi :\n[ARDOISE]Le chien court vite.[/ARDOISE]\nRecopie cette phrase sur ton cahier, lettre par lettre.")]
        [InlineData("[ARDOISE]Le chien court vite.[/ARDOISE]\nRecopie cette phrase sur ton cahier, lettre par lettre. Ne change rien, même pas le point !")]
        public void Scenario_Adam_retest_29_11_le_chien_court_vite(string prof)
        {
            // KO retest du 29/11 (prod c84624c) : copie sans majuscule ni point « bien copié ». Les consignes ordinaires
            // (« complètement », « sans rien changer », « que j'ai choisie ») ne coupent plus le juge.
            var v = Juger("le chien court vite", prof);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Contains(v.Ecarts, e => e.Contains("majuscule au début"));
            Assert.Contains(v.Ecarts, e => e.Contains("le point à la fin"));
            var juste = Juger("Le chien court vite.", prof);
            Assert.NotNull(juste);
            Assert.True(juste!.Juste);
        }

        // Message RÉEL du prof, mot pour mot (journal d'Adam, retest lot 3, f2/journal.txt l.10-11 ; verdict Ismail v5).
        private const string MessageExactAdam =
            "D'accord, on laisse cette dictée de côté. [ARDOISE]Le chien court vite.[/ARDOISE] Recopie cette phrase sur ton cahier, lettre par lettre.";

        [Theory]
        [InlineData(MessageExactAdam)]
        [InlineData("Bravo pour ta dictée ! [ARDOISE]Le chien court vite.[/ARDOISE] Recopie cette phrase sur ton cahier.")]
        [InlineData("La traduction est finie. On a fini de conjuguer. [ARDOISE]Le chien court vite.[/ARDOISE] Recopie cette phrase.")]
        public void Message_exact_d_Adam_une_dictee_terminee_ne_coupe_pas_le_juge(string prof)
        {
            var v = Juger("le chien court vite", prof);
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.Contains(v.Ecarts, e => e.Contains("majuscule au début"));
            Assert.Contains(v.Ecarts, e => e.Contains("le point à la fin"));
            var juste = Juger("Le chien court vite.", prof);
            Assert.NotNull(juste);
            Assert.True(juste!.Juste);
        }

        [Theory]
        // Contre-épreuve v5 : un ordre de transformation, avant ou après le verbe copier, coupe toujours le juge.
        [InlineData("Le chien court vite.", "Recopie cette phrase au passé : [ARDOISE]Le chien court vite.[/ARDOISE]")]
        [InlineData("Le chien court vite.", "Écris la dictée : [ARDOISE]Le chien court vite.[/ARDOISE] Recopie-la ensuite.")]
        [InlineData("Les chiens courent vite.", "Mets cette phrase au pluriel. [ARDOISE]Le chien court vite.[/ARDOISE] Recopie-la.")]
        [InlineData("Les chiens courent vite.", "Bravo, on laisse la dictée, mets la phrase au pluriel. [ARDOISE]Le chien court vite.[/ARDOISE] Recopie-la.")]
        [InlineData("Le chien court vite.", "On laisse ça. [ARDOISE]Le chien court vite.[/ARDOISE] Recopie cette phrase, puis traduis-la en anglais.")]
        public void Message_exact_d_Adam_contre_epreuves_de_transformation(string copie, string prof)
        {
            Assert.Null(Juger(copie, prof));
        }

        [Fact]
        public void Le_point_d_interrogation_de_la_consigne_ne_coupe_pas_le_juge()
        {
            var v = Juger("ou est le chat", "Recopie avec la majuscule et le point d'interrogation : [ARDOISE]Où est le chat ?[/ARDOISE]");
            Assert.NotNull(v);
            Assert.False(v!.Juste);
        }

        [Theory]
        // Contre-épreuve : les vrais ordres de transformation coupent toujours le juge.
        [InlineData("Le chien court vite.", "Complète la phrase et recopie-la : [ARDOISE]Le chien court vite.[/ARDOISE]")]
        [InlineData("Le chat court vite.", "Recopie la phrase en changeant le sujet : [ARDOISE]Le chien court vite.[/ARDOISE]")]
        [InlineData("Le chien court vite.", "Recopie cette phrase et change le verbe : « Le chien court vite. »")]
        [InlineData("Le chien ne court pas vite.", "Recopie la phrase à la forme négative : [ARDOISE]Le chien court vite.[/ARDOISE]")]
        [InlineData("Le chien court-il vite ?", "Recopie la phrase à la forme interrogative : [ARDOISE]Le chien court vite.[/ARDOISE]")]
        [InlineData("Le chien court vite.", "Choisissez la bonne phrase et recopiez-la : « Le chien court vite. »")]
        public void Les_vrais_ordres_de_transformation_coupent_toujours_le_juge(string copie, string prof)
        {
            Assert.Null(Juger(copie, prof));
        }

        [Fact]
        public void Une_copie_avec_un_nombre_est_jugee_comme_copie()
        {
            // Le builder n'ajoute alors PAS le rappel « SA RÉPONSE CONTIENT UN RÉSULTAT » (copieJugee).
            var v = Juger("J'ai 3 chat.", "Recopie : [ARDOISE]J'ai 3 chats.[/ARDOISE]");
            Assert.NotNull(v);
            Assert.False(v!.Juste);
            Assert.True(ReponseChiffree.Contient("J'ai 3 chat."));
        }
    }
}
