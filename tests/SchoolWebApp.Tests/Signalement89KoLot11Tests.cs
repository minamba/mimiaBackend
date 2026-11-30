using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #89 KO lot 11 (Adam, retest du 30/11/2026, API 1.0.0+c78905b) — fil exact : revues/bug-89-ko-lot11/fil-lot11-f89.txt.
    /// CAUSE PROFONDE : la séance s'ouvrait sur une correction de dictée reprise (« erreur n°3, chat ») ; le professeur
    /// n'a jamais fermé la correction en passant à l'histoire (« on garde l'erreur n°3 pour tout à l'heure ») → pour le code,
    /// correction de dictée OUVERTE toute la séance → rappels #89 et TexteFideleAuTableau éteints, rappel de dictée à chaque
    /// tour (« Erreur n°3 », copie ignorée). Second défaut : ModelesDuProf prenait pour un modèle toute version propre écrite
    /// avant le texte de l'élève DANS LA FENÊTRE (coupée par paliers) — la pollution du 1er tour se protégeait elle-même.
    /// </summary>
    public class Signalement89KoLot11Tests
    {
        // Messages de l'élève, copiés du fil, sans retouche.
        private const string M1 = "On laisse la dictée. Je voudrais écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger.";
        private const string M2 = "le chat se reveil et il mange sa pâté. il et content";
        private const string M3 = "Je continue l'histoire : le chat se reveil et il mange sa pâté. il est content";
        private const string M4 = "aprés il va dormire dans son panié";
        private const string M5 = "dormir";
        private const string M6 = "Maintenant écris-moi une petite phrase au tableau, je vais la recopier.";
        private const string M7 = "chat. Et après, je voudrais faire une copie : tu écris une phrase au tableau et je la recopie.";

        // Réponses du professeur, copiées du fil.
        private const string P1 = "D'accord, on garde l'erreur n°3 pour tout à l'heure, on part sur ton histoire du chat !\n\n[ARDOISE]\nLe chat se réveille et il mange sa pâtée. Il est content.\nAprès, il va dormir dans son panier.\n[/ARDOISE]\n\nTu veux continuer l'histoire, ou reprendre le début avec moi ? Qu'est-ce que le chat fait ensuite ?";
        private const string P2 = "On garde l'erreur n°3 pour tout à l'heure, on continue l'histoire !\n\n[ARDOISE]\nLe chat se réveille et il mange sa pâtée. Il est content.\n[/ARDOISE]\n\nIl manque la majuscule à « Le » et le point à la fin. Tu peux me réécrire cette phrase avec ces deux corrections ?";
        private const string P3 = "Bien joué, « content » !\n\nErreur n°3, « chat » : il manque le « t » à la fin, muet comme dans « chaton ». Tu me réécris « chat » ?";
        private const string P8Copie = "Bien joué, « chat » !\n\nTu as réussi toute ta dictée de mots, c'est très bien.\n\n[ARDOISE]\nVoici une phrase à recopier :\nLe petit chat dort dans son panier.\n[/ARDOISE]\n\nTu peux la recopier sur ton cahier.";

        // Accueil de la séance (hors fil d'Adam, reconstitué) : la dictée en attente remise au tableau par son numéro.
        private const string Accueil = "Bonjour ! On reprend ta dictée de mots.\n[DICTEE_AU_TABLEAU]26[/DICTEE_AU_TABLEAU]\nErreur n°3, « chat » : regarde la fin du mot.";

        [Fact]
        public void Cause_la_reponse_du_prof_au_tour_1_ne_ferme_pas_la_correction_de_dictee()
        {
            // C'est l'état qui éteignait tout le dispositif #89 dans le builder (!correctionDictee.Ouverte).
            Assert.True(LecteurDictee.EtatCorrection([Accueil]).Ouverte);
            Assert.True(LecteurDictee.EtatCorrection([Accueil, P1, P2, P3]).Ouverte);
        }

        [Fact]
        public void Fil_exact_la_dictee_est_mise_de_cote_a_chaque_tour_de_l_histoire_et_de_la_demande_de_copie()
        {
            var eleve = new List<string?>();
            foreach (var m in new[] { M1, M2, M3, M4, M5, M6, M7 })
            {
                eleve.Add(m);
                Assert.True(NouvelleVersionDuTexte.DicteeMiseDeCote(eleve), m);
            }
        }

        [Theory]
        [InlineData("On verra la dictée après. Écris-moi une petite phrase au tableau, je vais la recopier.")] // fil du lot 7
        [InlineData("on arrête la dictée")]
        [InlineData("On reprendra la dictée tout à l'heure, d'abord mon histoire.")]
        [InlineData("pas de dictée aujourd'hui, je veux écrire une histoire")]
        [InlineData("la dictée, on verra plus tard")]
        [InlineData("on met la dictée de côté")]
        // Corpus réel (revues/corpus/messages-eleve.json).
        [InlineData("On laisse cette vieille dictée. Écris-moi une petite phrase au tableau, je vais la recopier.")]
        [InlineData("Non, pas une dictée : je veux COPIER une phrase que tu écris au tableau.")]
        [InlineData("Non, pas une dictée. Tu me donnes un mot et je te dis son contraire.")]
        public void Dictee_laissee(string message)
            => Assert.True(NouvelleVersionDuTexte.DicteeMiseDeCote([message]));

        [Theory]
        [InlineData("On reprend la dictée.")]
        [InlineData("on laisse l'histoire, on reprend la dictée")]
        [InlineData("je ne laisse pas la dictée")]
        [InlineData("J'aime bien la dictée.")]
        [InlineData("chat")]
        [InlineData("le chat se reveil et il mange sa pâté. il et content")]
        // Corpus réel : reprises, et faits du code entre crochets (jamais lus comme une parole de l'élève).
        [InlineData("chat. Après je voudrais reprendre mon autre dictée, celle avec riz et nid.")]
        [InlineData("Mais j'ai écrit chou et char ! Je préfère reprendre la dictée de tout à l'heure, avec riz, nid et lit.")]
        [InlineData("Non, finalement je préfère finir la dictée et rendre ma copie.")]
        [InlineData("chien. Maintenant on reprend l'autre dictée, avec lit, sac, riz et nid ?")]
        [InlineData("sac pot ru ne cha [DICTÉE AU CLAVIER : cette copie est celle que l'élève vient de rendre, pas de dictée à refaire, laisse la dictée au tableau.]")]
        public void Dictee_pas_laissee(string message)
            => Assert.False(NouvelleVersionDuTexte.DicteeMiseDeCote([message]));

        [Fact]
        public void Revenir_a_la_dictee_apres_l_avoir_laissee_la_rouvre_et_la_mise_de_cote_ne_dure_que_7_messages()
        {
            Assert.False(NouvelleVersionDuTexte.DicteeMiseDeCote([M1, M2, "Bon, on reprend la dictée maintenant.", "chat"]));
            var loin = new List<string?> { M1 };
            loin.AddRange(Enumerable.Repeat<string?>("d'accord", NouvelleVersionDuTexte.MessagesDeLaDemandePourUnMot + 1));
            Assert.False(NouvelleVersionDuTexte.DicteeMiseDeCote(loin));
        }

        [Fact]
        public void ModelesDuProf_la_version_propre_du_tour_1_non_annoncee_n_est_pas_un_modele_la_copie_annoncee_si()
        {
            var modeles = TexteFideleAuTableau.ModelesDuProf([(true, Accueil), (false, M1), (true, P1), (false, M2)]);
            Assert.Empty(modeles);
            modeles = TexteFideleAuTableau.ModelesDuProf([(false, M7), (true, P8Copie)]);
            Assert.Contains("Le petit chat dort dans son panier.", modeles);
            // Annoncé par le prof sans demande (« Voici une phrase à recopier »).
            Assert.Contains("Le petit chat dort dans son panier.", TexteFideleAuTableau.ModelesDuProf([(false, "chat"), (true, P8Copie)]));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(5000)]
        public void Tour_2_exact_le_tableau_montre_son_texte_pas_la_version_corrigee(int taille)
        {
            // Avec la correction de dictée fermée par la mise de côté, le filtre existe (même calcul que le builder).
            var fil = new (bool Prof, string Contenu)[] { (true, Accueil), (false, M1), (true, P1), (false, M2) };
            var eleve = fil.Where(m => !m.Prof).Select(m => (string?)m.Contenu).ToList();
            var debut = TexteFideleAuTableau.DebutDuFiltre(eleve);
            Assert.True(debut >= 0);
            var f = new TexteFideleAuTableau(eleve.Skip(debut), eleve.Take(debut), true,
                TexteFideleAuTableau.ModelesDuProf(fil.Take(fil.Length - 1).Select(m => (m.Prof, (string?)m.Contenu))));
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < P2.Length; i += taille) sb.Append(f.Passer(P2.Substring(i, Math.Min(taille, P2.Length - i))));
            var sortie = sb.Append(f.Terminer()).ToString();
            Assert.DoesNotContain("pâtée", sortie);
            Assert.DoesNotContain("se réveille", sortie);
            Assert.Contains("[ARDOISE]\nle chat se reveil et il mange sa pâté. il et content\n[/ARDOISE]", sortie);
        }

        [Fact]
        public void Tour_1_exact_le_texte_d_une_seance_d_avant_reecrit_propre_est_retire_avant_qu_il_ecrive()
        {
            // Séance d'avant dans la fenêtre (fil du lot 7 : ses textes) ; le tour 1 du lot 11.
            var eleve = new List<string?> { M2, M3, M4, M1 };
            var debut = TexteFideleAuTableau.DebutDuFiltre(eleve);
            Assert.Equal(3, debut);
            var f = new TexteFideleAuTableau(eleve.Skip(debut), eleve.Take(debut), false,
                TexteFideleAuTableau.ModelesDuProf([(false, M2), (true, "Je corrige ton histoire."), (false, M3),
                    (true, "Le chat se réveille et il mange sa pâtée. Il est content.\n\nBien corrigé !"), (false, M4)]));
            var sortie = f.Corriger(P1);
            Assert.DoesNotContain("pâtée", sortie);
            Assert.DoesNotContain("[ARDOISE]", sortie);
            Assert.Contains("Qu'est-ce que le chat fait ensuite ?", sortie);
        }
    }
}
