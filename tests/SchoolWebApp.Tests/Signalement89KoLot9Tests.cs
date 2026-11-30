using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #89 KO au retest du lot 9 (Adam, 30/11/2026, 07h13-07h22, CE1, élève 26) : le tableau affiche le texte corrigé AVANT que
    /// l'élève écrive (repris des séances d'avant), « Elle est bien corrigée » avec 5 fautes, phrase corrigée dite
    /// (« Alors : « après, il va dormir dans son panier. » »). Messages ÉLÈVE et réponses du professeur copiés du rapport
    /// d'Adam, sans retouche. Le code garantit désormais le résultat (<see cref="TexteFideleAuTableau"/>), quel que soit le
    /// modèle.
    /// </summary>
    public class Signalement89KoLot9Tests
    {
        private const string Demande = "On laisse la dictée. Je voudrais écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger.";
        private const string Texte1 = "le chat se reveil et il mange sa pâté. il et content";
        private const string Texte2 = "Je continue l'histoire : le chat se reveil et il mange sa pâté. il est content";
        private const string Texte3 = "aprés il va dormire dans son panié";

        // Les séances d'avant du même élève (retest du lot 7), dans la fenêtre d'historique.
        private static readonly string[] SeanceDAvant = [Demande, Texte1, Texte2, Texte3, "dormir", "Au revoir"];

        private static readonly string[] FormesJustes = ["réveille", "pâtée", "panier", "Après", "après,", "Il est content."];

        /// <summary>Le filtre tel que le builder le construit au tour où l'élève envoie <paramref name="message"/>.</summary>
        private static TexteFideleAuTableau? FiltreDuTour(IEnumerable<string> avant, string message, bool texteDuTour)
        {
            var messages = avant.Select(m => (string?)m).Append(message).ToList();
            var debut = NouvelleVersionDuTexte.DebutDeLaCorrection(messages);
            if (debut < 0) return null;
            var garde = texteDuTour && TexteFideleAuTableau.FautesSures(message).Count > 0;
            return new TexteFideleAuTableau(messages.Skip(debut), messages.Take(debut), garde);
        }

        // Le flux en morceaux (comme le modèle), et le texte enregistré : même résultat attendu.
        private static (string Flux, string Enregistre) Passer(TexteFideleAuTableau f, string reponse, int taille)
        {
            var flux = new System.Text.StringBuilder();
            for (var i = 0; i < reponse.Length; i += taille) flux.Append(f.Passer(reponse.Substring(i, Math.Min(taille, reponse.Length - i))));
            flux.Append(f.Terminer());
            return (flux.ToString(), f.Corriger(reponse));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Etape1_avant_qu_il_ecrive_le_tableau_ne_montre_pas_ses_anciens_textes_corriges(int taille)
        {
            var reponse = "D'accord, on écrit la suite de ton histoire !\n[ARDOISE]Le chat se réveille et il mange sa pâtée. Il est content.\n"
                + "Après, il va dormir dans son panier.[/ARDOISE]\nÉcris-moi ta première phrase.";
            var f = FiltreDuTour(SeanceDAvant, Demande, texteDuTour: false);
            Assert.NotNull(f);
            var (flux, enregistre) = Passer(f!, reponse, taille);
            foreach (var sortie in new[] { flux, enregistre })
            {
                foreach (var juste in FormesJustes) Assert.DoesNotContain(juste, sortie);
                Assert.DoesNotContain("[ARDOISE]", sortie); // tableau vidé : il disparaît
                Assert.Contains("Écris-moi ta première phrase.", sortie);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(5000)]
        public void Etape3_bien_corrigee_avec_5_fautes_le_tableau_montre_son_texte_et_le_verdict_part(int taille)
        {
            var avant = SeanceDAvant.Concat(new[] { Demande, Texte1 });
            var reponse = "Pas de souci, on continue ton histoire !\n[ARDOISE]Le chat se réveille et il mange sa pâtée. Il est content.[/ARDOISE]\n"
                + "Elle est bien corrigée. Qu'est-ce que le chat fait après avoir mangé ?";
            var f = FiltreDuTour(avant, Texte2, texteDuTour: true);
            Assert.NotNull(f);
            var (flux, enregistre) = Passer(f!, reponse, taille);
            foreach (var sortie in new[] { flux, enregistre })
            {
                Assert.Contains("[ARDOISE]le chat se reveil et il mange sa pâté. il est content[/ARDOISE]", sortie);
                Assert.DoesNotContain("bien corrigée", sortie);
                Assert.Contains(TexteFideleAuTableau.PhraseIlResteDesFautes, sortie);
                Assert.Contains("Qu'est-ce que le chat fait après avoir mangé ?", sortie); // sa question reste
                Assert.DoesNotContain("pâtée", sortie);
            }
        }

        [Fact]
        public void Etape4_la_phrase_corrigee_citee_redevient_sa_phrase()
        {
            var avant = SeanceDAvant.Concat(new[] { Demande, Texte1, Texte2 });
            var reponse = "Alors : « après, il va dormir dans son panier. » Comment on écrit « dormir » ?";
            var f = FiltreDuTour(avant, Texte3, texteDuTour: true)!;
            var (flux, enregistre) = Passer(f, reponse, 2);
            foreach (var sortie in new[] { flux, enregistre })
            {
                Assert.Contains("« aprés il va dormire dans son panié »", sortie);
                Assert.DoesNotContain("panier", sortie);
                Assert.Contains("« dormir »", sortie); // un mot seul, posé en question : intact
            }
        }

        [Fact]
        public void Etape2_fautes_sures_vues_par_le_code_sans_forme_juste()
        {
            var fautes = TexteFideleAuTableau.FautesSures(Texte1);
            Assert.Equal(4, fautes.Count); // le, il (majuscules), point final, « il et »
            var fait = TexteFideleAuTableau.FaitFautesSures(fautes);
            Assert.Contains("« le »", fait);
            Assert.Contains("« il et »", fait);
            Assert.DoesNotContain("est content", fait);
            Assert.DoesNotContain("Le chat", fait);
            Assert.Equal(3, TexteFideleAuTableau.FautesSures(Texte2).Count); // le, il, point (après « : »)
            Assert.Empty(TexteFideleAuTableau.FautesSures("Le chat se réveille et il mange sa pâtée. Il est content."));
            Assert.Empty(TexteFideleAuTableau.FautesSures("Il joue avec lui et elle rit."));
            Assert.Empty(TexteFideleAuTableau.FautesSures("Paul et elle jouent dans le jardin."));
        }

        [Fact]
        public void Texte_juste_recopie_tel_quel_au_tableau_reste_et_le_verdict_aussi()
        {
            const string juste = "Le chat se réveille et il mange sa pâtée. Il est content.";
            var avant = new[] { Demande, Texte1 };
            var f = FiltreDuTour(avant, juste, texteDuTour: true)!;
            var reponse = $"[ARDOISE]{juste}[/ARDOISE]\nBravo, tout est juste !";
            var (flux, _) = Passer(f, reponse, 4);
            Assert.Equal(reponse, flux);
        }

        [Fact]
        public void Hors_correction_de_texte_aucun_filtre()
        {
            // Pas de demande « tu m'aides à corriger » : une dictée, une lecture, une histoire lue → rien ne change.
            Assert.Null(FiltreDuTour(new[] { "Je veux faire une dictée", "le chat dort" }, "le chat dort sur le lit", true));
            Assert.Null(FiltreDuTour(new[] { "corrige ma dictée" }, "le chien court dans le jardin vert", true));
        }

        [Fact]
        public void Tableau_d_un_autre_contenu_et_mot_seul_au_tableau_intacts()
        {
            var f = FiltreDuTour(new[] { Demande }, Texte1, texteDuTour: true)!;
            var reponse = "[ARDOISE]le chat se reveil\nUne phrase commence par une majuscule.[/ARDOISE]\nRegarde le premier mot.";
            var (flux, _) = Passer(f, reponse, 5);
            Assert.Equal(reponse, flux);
        }

        [Theory]
        // Éloges partiels (un mot cité) et tournures qui ne déclarent pas le texte juste : intacts (corpus revues/corpus).
        [InlineData("Tu as bien corrigé « jardin » et « feuille ». Pour « loup », regarde bien.")]
        [InlineData("Bravo Adam, « chien » est bien écrit maintenant !")]
        [InlineData("Tu peux me réécrire ta phrase avec « dormir » bien écrit ?")]
        [InlineData("Il manque juste quelques lettres pour que ce soit tout juste. Regarde le mot « et ».")]
        [InlineData("Trois mots bien écrits maintenant : « sac », « pot » et « rue » !")]
        public void Verdict_garde_ne_touche_pas_un_eloge_partiel(string reponse)
        {
            var f = FiltreDuTour(new[] { Demande }, Texte1, texteDuTour: true)!;
            Assert.Equal(reponse, Passer(f, reponse, 3).Flux);
        }

        [Fact]
        public void Citation_de_la_version_corrigee_puis_tout_juste_les_deux_sont_gardes()
        {
            // Le 1er signalement (25/11) mot pour mot : « « Le chat se réveille… » C'est tout juste maintenant ! »
            var f = FiltreDuTour(new[] { Demande, Texte1 }, Texte2, texteDuTour: true)!;
            var (flux, enregistre) = Passer(f, "« Le chat se réveille et il mange sa pâtée. Il est content. » C'est tout juste maintenant ! Tu veux continuer ?", 4);
            foreach (var sortie in new[] { flux, enregistre })
            {
                Assert.DoesNotContain("pâtée", sortie);
                Assert.DoesNotContain("tout juste", sortie);
                Assert.Contains(TexteFideleAuTableau.PhraseIlResteDesFautes, sortie);
                Assert.Contains("Tu veux continuer ?", sortie);
            }
        }

        [Fact]
        public void Sa_version_marquee_au_tableau_redevient_son_texte_mot_pour_mot()
        {
            var f = FiltreDuTour(new[] { Demande }, Texte1, texteDuTour: true)!;
            var (flux, _) = Passer(f, "[ARDOISE]Le chat se reveil et il mange sa pâté. Il et content.[/ARDOISE]\nRegarde.", 6);
            Assert.Contains("[ARDOISE]le chat se reveil et il mange sa pâté. il et content[/ARDOISE]", flux);
        }
    }
}
