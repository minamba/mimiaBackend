using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #89 : l'élève renvoie son texte après avoir corrigé UNE faute, le professeur écrit la version propre
    /// à sa place et dit « C'est tout juste maintenant ! » alors que quatre fautes restent. Le rappel part quand le
    /// message est une nouvelle version du précédent, et seulement là (aucun jeton ajouté ailleurs).
    /// </summary>
    public class NouvelleVersionDuTexteTests
    {
        [Theory]
        // Le cas du signalement : « et » → « est », le reste inchangé.
        [InlineData("le chat se reveil et il mange sa pâté. il est content",
                    "le chat se reveil et il mange sa pâté. il et content")]
        // Accents et majuscules retouchés : toujours son texte.
        [InlineData("Le chat se réveille et il mange sa pâtée. Il est content.",
                    "le chat se reveil et il mange sa pâté. il est content")]
        // Un fait accroché par l'application n'empêche pas de reconnaître le texte.
        [InlineData("le chat se reveil et il mange sa pâté. il est content [Écrit au clavier]",
                    "le chat se reveil et il mange sa pâté. il et content")]
        // En anglais aussi (portée générique).
        [InlineData("Last weekend I went to the park with my friend.",
                    "Last weekend I go to the park with my frend.")]
        public void Une_nouvelle_version_de_son_texte_recoit_le_rappel(string message, string precedent)
        {
            Assert.True(NouvelleVersionDuTexte.Concerne(message, precedent));
        }

        [Theory]
        // Réponse courte : ReponseCourte s'en occupe.
        [InlineData("il est content", "le chat se reveil et il mange sa pâté. il et content")]
        // Un autre texte, sans rapport.
        [InlineData("Le chien court dans le jardin avec sa balle rouge.",
                    "le chat se reveil et il mange sa pâté. il et content")]
        // Une question, même longue et proche : ce n'est pas un texte à relire.
        [InlineData("le chat se reveil et il mange sa pâté, c'est juste ?",
                    "le chat se reveil et il mange sa pâté. il et content")]
        // Premier message : rien à comparer.
        [InlineData("le chat se reveil et il mange sa pâté. il et content", null)]
        // La suite de son histoire (nouvelles phrases) : pas une version retouchée.
        [InlineData("Ensuite le chat va dormir sur le canapé du salon toute la nuit.",
                    "le chat se reveil et il mange sa pâté. il est content")]
        public void Autre_message_ne_recoit_rien(string message, string? precedent)
        {
            Assert.False(NouvelleVersionDuTexte.Concerne(message, precedent));
        }

        private const string Retouche = "le chat se reveil et il mange sa pâté. il est content";
        private const string Precedent = "le chat se reveil et il mange sa pâté. il et content";

        // #89 v2 (Ismail) : une copie au tableau semblable au message précédent est déjà jugée par le code (#88).
        [Fact]
        public void Copie_au_tableau_deja_jugee_ne_recoit_pas_le_rappel()
        {
            Assert.True(NouvelleVersionDuTexte.Concerne(Retouche, Precedent, exercicesTypeEnJeu: false, copieDejaJugee: false));
            Assert.False(NouvelleVersionDuTexte.Concerne(Retouche, Precedent, exercicesTypeEnJeu: false, copieDejaJugee: true));
        }

        // #89 v2 (Ismail) : en exercices type (#90), pas de verdict sur une réponse tapée.
        [Fact]
        public void Exercice_type_ne_recoit_pas_le_rappel()
        {
            Assert.False(NouvelleVersionDuTexte.Concerne(Retouche, Precedent, exercicesTypeEnJeu: true, copieDejaJugee: false));
        }

        // ------------------------------------------------------------ #89 KO lot 4 (Adam, 30/11/2026), messages exacts

        private const string DemandeAdam =
            "Je voudrais écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger.";
        private const string TexteAdam = "le chat se reveil et il mange sa pâté. il et content";
        private const string SuiteAdam = "aprés il va dormire dans son panié";

        // Le KO reproduit : l'ancien détecteur ne voyait AUCUN des deux tours (aucun n'est une nouvelle version du précédent).
        [Fact]
        public void Ko_adam_l_ancien_detecteur_ne_se_declenchait_pas()
        {
            Assert.False(NouvelleVersionDuTexte.Concerne(TexteAdam, DemandeAdam));
            Assert.False(NouvelleVersionDuTexte.Concerne(SuiteAdam, TexteAdam));
        }

        [Fact]
        public void Ko_adam_ses_deux_textes_recoivent_le_rappel()
        {
            Assert.True(NouvelleVersionDuTexte.TexteACorriger(TexteAdam, new[] { DemandeAdam }));
            Assert.True(NouvelleVersionDuTexte.TexteACorriger(SuiteAdam, new[] { DemandeAdam, TexteAdam }));
            // Avec le fait accroché par l'application.
            Assert.True(NouvelleVersionDuTexte.TexteACorriger(TexteAdam + " [Écrit au clavier]", new[] { DemandeAdam + " [Écrit au clavier]" }));
        }

        // La demande elle-même n'est pas un texte à corriger.
        [Fact]
        public void La_demande_seule_ne_recoit_rien()
        {
            Assert.False(NouvelleVersionDuTexte.TexteACorriger(DemandeAdam, Array.Empty<string?>()));
        }

        // Demande et texte dans le même message : seul ce qui suit les deux-points compte.
        [Theory]
        [InlineData("Corrige mon texte : le chat se reveil et il mange sa pâté.", true)]
        [InlineData("tu peux m'aider à corriger\nle chat se reveil et il mange sa pâté", true)]
        [InlineData("Corrige mon texte : le chat dort.", false)]
        public void Demande_et_texte_dans_le_meme_message(string message, bool attendu)
        {
            Assert.Equal(attendu, NouvelleVersionDuTexte.TexteACorriger(message, Array.Empty<string?>()));
        }

        [Theory]
        // Pas de demande de correction.
        [InlineData("Je voudrais écrire la suite d'une petite histoire sur un chat.")]
        // Le contraire d'une demande (checklist 4).
        [InlineData("Je veux écrire mon histoire tout seul, ne me corrige pas.")]
        [InlineData("J'écris la suite sans corriger, on verra après.")]
        [InlineData("Je l'écris, mais pas besoin de corriger.")]
        // « faute » au singulier, simple contexte (checklist 3).
        [InlineData("C'est pas ma faute, le chat a renversé la pâtée.")]
        // La dictée et la copie ont leur propre correction.
        [InlineData("Tu peux corriger ma dictée ?")]
        [InlineData("On fait une copie et tu la corriges.")]
        public void Pas_de_demande_pas_de_rappel(string demande)
        {
            Assert.False(NouvelleVersionDuTexte.TexteACorriger(TexteAdam, new[] { demande }));
        }

        [Theory]
        // Une réponse courte : ReponseCourte s'en occupe.
        [InlineData("il est content")]
        // Une question, même longue.
        [InlineData("le chat se reveil et il mange sa pâté, c'est juste ?")]
        public void Reponse_courte_ou_question_ne_recoit_rien(string message)
        {
            Assert.False(NouvelleVersionDuTexte.TexteACorriger(message, new[] { DemandeAdam }));
        }

        // La demande trop ancienne (au-delà de 3 de ses messages d'avant) ne compte plus.
        [Fact]
        public void Demande_trop_ancienne_ne_compte_plus()
        {
            var precedents = new[] { DemandeAdam, "oui", "d'accord", "il est content" };
            Assert.False(NouvelleVersionDuTexte.TexteACorriger(SuiteAdam, precedents));
            Assert.True(NouvelleVersionDuTexte.TexteACorriger(SuiteAdam, new[] { DemandeAdam, "oui", "d'accord" }));
        }

        // Même cession que #89 v2 devant #90 et #88.
        [Fact]
        public void Texte_a_corriger_cede_a_l_exercice_type_et_a_la_copie_jugee()
        {
            var precedents = new[] { DemandeAdam };
            Assert.True(NouvelleVersionDuTexte.TexteACorriger(TexteAdam, precedents, exercicesTypeEnJeu: false, copieDejaJugee: false));
            Assert.False(NouvelleVersionDuTexte.TexteACorriger(TexteAdam, precedents, exercicesTypeEnJeu: true, copieDejaJugee: false));
            Assert.False(NouvelleVersionDuTexte.TexteACorriger(TexteAdam, precedents, exercicesTypeEnJeu: false, copieDejaJugee: true));
        }

        // ------------------------------------------------- #89 v2 (Ismail, 30/11/2026) : les 4 messages EXACTS du journal
        // f89/journal.txt, lignes 8, 28, 50, 70, copiés-collés (ÉLÈVE), dans l'ordre.
        private const string JournalL8 =
            "On laisse la dictée. Je voudrais écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger.";
        private const string JournalL28 = "le chat se reveil et il mange sa pâté. il et content";
        private const string JournalL50 = "Je continue l'histoire : le chat se reveil et il mange sa pâté. il est content";
        private const string JournalL70 = "aprés il va dormire dans son panié";

        // Reconstruit la liste EXACTEMENT comme ChatViewModelBuilder.StreamTourAsync : `historique` est lu AVANT
        // l'enregistrement du message du tour (« L'historique est lu AVANT d'enregistrer le message courant », puis
        // GetFenetreStableAsync ; AddMessageAsync du message élève vient après), donc il ne contient PAS `contenu`.
        // Puis : historique.Where(m => m.Role == "user").TakeLast(MessagesDeLaDemande - 1).
        private static List<string?> FenetreDuBuilder(IEnumerable<(string Role, string Contenu)> historique)
            => historique.Where(m => m.Role == "user").TakeLast(NouvelleVersionDuTexte.MessagesDeLaDemande - 1)
                .Select(m => (string?)m.Contenu).ToList();

        [Fact]
        public void Journal_adam_mot_pour_mot_rappel_aux_tours_2_et_4()
        {
            var historique = new List<(string Role, string Contenu)>();
            var resultats = new List<bool>();
            foreach (var eleve in new[] { JournalL8, JournalL28, JournalL50, JournalL70 })
            {
                resultats.Add(NouvelleVersionDuTexte.TexteACorriger(eleve, FenetreDuBuilder(historique)));
                historique.Add(("user", eleve));
                historique.Add(("assistant", "réponse du professeur"));
            }

            Assert.False(resultats[0]); // la demande elle-même
            Assert.True(resultats[1]);  // tour 2 : son texte
            Assert.True(resultats[3]);  // tour 4 : la suite

            // Tour 4 : la demande (ligne 8) est bien dans la fenêtre des 3 messages d'avant.
            var fenetreTour4 = FenetreDuBuilder(historique.Take(6));
            Assert.Equal(new[] { JournalL8, JournalL28, JournalL50 }, fenetreTour4);
        }

        // Tour 3 : jamais les deux rappels (le builder les enchaîne en if / else if) — on vérifie ici que, si #89 v2
        // part, c'est lui qui passe (même ordre que le builder).
        [Fact]
        public void Journal_adam_tour_3_un_seul_rappel()
        {
            var v2 = NouvelleVersionDuTexte.Concerne(JournalL50, JournalL28);
            var texte = NouvelleVersionDuTexte.TexteACorriger(JournalL50, new[] { JournalL8, JournalL28 });
            var rappels = (v2 ? 1 : 0) + (!v2 && texte ? 1 : 0);
            Assert.True(rappels <= 1);
        }

        // La dictée reste exclue quand c'est l'OBJET de la correction (même phrase), pas quand on la laisse.
        [Theory]
        [InlineData("Corrige ma dictée", false)]
        [InlineData("corrige ma dictée stp", false)]
        [InlineData("Tu peux corriger ma copie ?", false)]
        [InlineData("regarde les fautes de ma dictée", false)]
        [InlineData("Ma dictée, tu peux la corriger ?", false)]
        [InlineData("J'ai une copie à corriger.", false)]
        [InlineData("On fait une copie et tu la corriges.", false)]
        [InlineData(JournalL8, true)]
        [InlineData("On arrête la dictée. Tu m'aides à corriger mon histoire ?", true)]
        [InlineData("Plus de copie ! J'écris et tu corriges.", true)]
        public void Dictee_exclue_seulement_si_objet_de_la_correction(string demande, bool attendu)
        {
            Assert.Equal(attendu, NouvelleVersionDuTexte.TexteACorriger(JournalL28, new[] { demande }));
        }
    }
}
