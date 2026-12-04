using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #68 (Adam, bac blanc, Terminale, Yann) : évaluation notée proposée « tout de suite » à ≈ 10 min de la
    /// fin, puis retirée au « oui » faute de temps ; retest du 24/11 (KO 2) : proposée encore à 9 min 02. Garantie du code
    /// en sortie : sous 12 min, la proposition est retirée (sans promesse), les balises restent intactes.
    /// v2 (CORRIGER d'Ismail) : toutes ses sondes (revues/ko-68/ismail-v1/garde68.py) sont rejouées ici.
    /// </summary>
    public class Signalement68PropositionEvaluationTests
    {
        // Message EXACT du signalement (23/11, ≈ 10 min restantes), précédé d'un verdict ordinaire.
        private const string Cas1 =
            "C'est juste : la vitesse diminue quand la concentration baisse. "
            + "On peut vérifier ça tout de suite avec une petite évaluation notée sur cette notion, ça prend une dizaine de minutes. "
            + "Tu veux qu'on la fasse maintenant ?";

        // Retest du 24/11 (KO 2, 9 min 02) : fin exacte citée par Adam, début du message reconstitué.
        private const string Cas2 =
            "Bravo, c'est exact !\n\nTu maîtrises bien la loi de vitesse. Je te propose une évaluation notée de trois questions. "
            + "Tu veux qu'on la fasse maintenant ?";

        private static readonly (string?, string?)[] FilOrdinaire =
        [
            ("assistant", "Calcule la vitesse initiale de la réaction."),
            ("user", "v0 = k[A]0 = 0,04 mol/L/s"),
        ];

        private static string Declencheur(string eleve, int secondes) =>
            eleve + "\n\n" + PromptsPedagogiques.MarqueurTempsDuTour(secondes, "lycee", 17, false);

        private static string Passer(PropositionEvaluationGarde.Filtre f, string texte, int taille)
        {
            var sortie = new System.Text.StringBuilder();
            for (var i = 0; i < texte.Length; i += taille)
                sortie.Append(f.Passer(texte.Substring(i, Math.Min(taille, texte.Length - i))));
            return sortie.Append(f.Terminer()).ToString();
        }

        private static string Filtrer(string texte, int secondes, int taille, out bool remplacee)
        {
            var f = PropositionEvaluationGarde.Depuis("ok", secondes, TypeAccueil.Aucun, FilOrdinaire)!;
            var sortie = Passer(f, texte, taille);
            remplacee = f.Remplacee;
            return sortie;
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Cas1_message_exact_a_633s_retire_sans_promesse(int taille)
        {
            var f = PropositionEvaluationGarde.Depuis(Declencheur("Elle diminue.", 633), 633, TypeAccueil.Aucun, FilOrdinaire);
            Assert.NotNull(f);
            var sortie = Passer(f!, Cas1, taille);
            Assert.Equal("C'est juste : la vitesse diminue quand la concentration baisse. " + PropositionEvaluationGarde.Relance, sortie);
            Assert.True(f!.Remplacee);
            Assert.DoesNotContain("prochain", sortie);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Cas2_retest_a_542s_retire(int taille)
        {
            var f = PropositionEvaluationGarde.Depuis(Declencheur("k = 0,05 s-1", 542), 542, TypeAccueil.Aucun, FilOrdinaire)!;
            var sortie = Passer(f, Cas2, taille);
            Assert.Equal("Bravo, c'est exact !\n\nTu maîtrises bien la loi de vitesse. " + PropositionEvaluationGarde.Relance, sortie);
        }

        [Fact]
        public void Sous_deux_minutes_retire_sans_relance()
        {
            var f = PropositionEvaluationGarde.Depuis("ok", 100, TypeAccueil.Aucun, FilOrdinaire)!;
            Assert.Equal("C'est juste : la vitesse diminue quand la concentration baisse. ", Passer(f, Cas1, 5000));
        }

        // ---- Balises jamais touchées (D1 d'Ismail et variantes) ----

        private const string Cloture =
            "\n[RAPPORT]\nnotions: cinétique\n[/RAPPORT]\n[FIN_SEANCE]";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Sous_deux_minutes_proposition_retiree_rapport_et_fin_seance_intacts(int taille)
        {
            var texte = "Bravo pour ce cours. Tu veux une petite évaluation notée maintenant ?" + Cloture;
            var sortie = Filtrer(texte, 100, taille, out var remplacee);
            Assert.True(remplacee);
            Assert.Equal("Bravo pour ce cours. " + Cloture, sortie);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Proposition_avant_une_ardoise_ardoise_intacte(int taille)
        {
            const string ardoise = "\n[ARDOISE]\nx = 2\n[/ARDOISE]";
            var sortie = Filtrer("Tu veux une évaluation notée maintenant ?" + ardoise, 500, taille, out _);
            Assert.Equal(PropositionEvaluationGarde.Relance + ardoise, sortie);
        }

        // ---- Sondes d'Ismail : faux positifs, le texte ne change pas ----

        [Theory]
        // A1 / A2 / A3 : évaluation passée, rendue, ou contrôle de l'élève.
        [InlineData("Tu as eu 14/20 à ton évaluation notée, bravo ! Maintenant, on peut revoir ensemble l'erreur de la question 2 ? Relis ta ligne 3.")]
        [InlineData("Tu veux revoir une question de l'évaluation notée ? Sinon on passe à la demi-vie.")]
        [InlineData("Pour réussir ton contrôle noté de vendredi, on peut revoir la demi-vie maintenant. Calcule t1/2 pour k = 0,05 s-1.")]
        // B1-B4 : « contrôle » = vérification, interrogation / interrogative (grammaire).
        [InlineData("On fait un petit contrôle : remplace x par 2 dans ton équation. Tu trouves combien ?")]
        [InlineData("Très bien. Fais maintenant un contrôle de cohérence de tes unités : mol/L/s, c'est bon ? Ensuite on passe à la question 3.")]
        [InlineData("Bravo ! Maintenant, transforme cette phrase en une interrogation partielle : « Tu pars à Lyon. »")]
        [InlineData("Tu veux essayer une interrogative avec inversion ? Exemple : « Pars-tu ? »")]
        // C1-C3 : rendez-vous hors de l'ancienne liste.
        [InlineData("Je te propose une petite évaluation notée à notre prochain rendez-vous. Pour l'instant, exercice 3 : calcule la vitesse à t = 20 s.")]
        [InlineData("Tu veux qu'on fasse une petite évaluation la séance prochaine ? Pour l'instant, exercice 3 : calcule la vitesse à t = 20 s.")]
        [InlineData("On fera une petite évaluation notée lundi, tu veux ? En attendant, exercice 3.")]
        // Contre-cas de la v1.
        [InlineData("Bravo ! On fera une évaluation notée au prochain cours pour vérifier tout ça.")]
        [InlineData("Tu veux qu'on fasse une petite évaluation au début de la prochaine séance ?")]
        [InlineData("Pour ton contrôle de vendredi, on peut revoir la demi-vie maintenant.")]
        [InlineData("Très bien. On passe à l'exercice suivant : calcule t1/2.")]
        [InlineData("Tu as déjà fait une évaluation notée sur ce chapitre, on peut passer à la suite ?")]
        public void Sondes_faux_positifs_texte_inchange(string texte)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
            {
                Assert.Equal(texte, Filtrer(texte, 500, taille, out var remplacee));
                Assert.False(remplacee);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Sonde_D1_cloture_sous_deux_minutes_inchangee(int taille)
        {
            var texte = "Bravo pour ce cours. Tu as fait un vrai contrôle de tes unités maintenant, c'est un bon réflexe. À bientôt !" + Cloture;
            Assert.Equal(texte, Filtrer(texte, 100, taille, out var remplacee));
            Assert.False(remplacee);
        }

        // ---- v3 (CORRIGER n°2 d'Ismail, point 1) : une évaluation déjà rendue dans le fil ne fait plus taire la garde ----

        [Fact]
        public void Evaluation_deja_rendue_dans_le_fil_la_garde_reste_active()
        {
            (string?, string?)[] fil =
            [
                ("assistant", "Note : 14/20.\n[EVALUATION]\nnote: 14\n[/EVALUATION]"),
                ("user", "merci"),
                ("assistant", "On passe à la demi-vie : calcule t1/2."),
            ];
            var f = PropositionEvaluationGarde.Depuis("46 s", 500, TypeAccueil.Aucun, fil);
            Assert.NotNull(f);
            Assert.Equal("Bravo. " + PropositionEvaluationGarde.Relance,
                Passer(f!, "Bravo. Tu veux une nouvelle évaluation notée maintenant ?", 5000));
        }

        // Cas2 RÉEL (conversation 57, retest du 24/11) : historique exact, évaluation 29 de 22:43-22:47 comprise.
        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Cas2_reel_conversation_57_apres_une_evaluation_rendue_retire(int taille)
        {
            Assert.Contains(Fil57.Historique, m => m.Item2!.Contains("[/EVALUATION]"));
            var f = PropositionEvaluationGarde.Depuis(Declencheur(Fil57.Eleve, 542), 542, TypeAccueil.Aucun, Fil57.Historique);
            Assert.NotNull(f);
            var sortie = Passer(f!, Fil57.ReponseFautive, taille);
            Assert.True(f!.Remplacee);
            Assert.Equal(
                "Oui, c'est ça : t1/2 ≈ 46 s. Tu maîtrises bien la formule et le sens physique derrière.\n\n"
                + "Tu as validé les deux points de cette notion : le calcul d'une concentration, d'une constante k, et maintenant "
                + "le temps de demi-réaction. " + PropositionEvaluationGarde.Relance, sortie);
        }

        // ---- v3 point 2 : la SUITE du message engage l'évaluation (même après une balise) → rien n'est retiré ----

        [Theory]
        // N6 : lancement direct, l'ardoise de la question 1 PUIS [DEBUT_EVALUATION].
        [InlineData("Allez, une petite évaluation notée maintenant ! Question 1. Calcule [A] à t = 40 s.\n\n[ARDOISE]\nQuestion 1 :\n[A](t) = [A]0 × exp(-kt)\n[/ARDOISE]\n\nDis-moi quand tu es prêt.\n[DEBUT_EVALUATION]")]
        // N7 : une ardoise avant « Cahier ou ordinateur ? [SUPPORT_EVALUATION] ».
        [InlineData("Tu veux qu'on fasse une petite évaluation notée maintenant ?\n[ARDOISE]\nRappel : t1/2 = ln2 / k\n[/ARDOISE]\nCahier ou ordinateur ?\n[SUPPORT_EVALUATION]")]
        public void Engagement_apres_une_balise_message_inchange(string texte)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
            {
                Assert.Equal(texte, Filtrer(texte, 500, taille, out var remplacee));
                Assert.False(remplacee);
            }
        }

        // ---- v3 point 3 : propositions évidentes ----

        [Theory]
        [InlineData("Bravo ! Je te propose une petite évaluation de trois questions maintenant. Tu es prêt ?", "Bravo ! ")]
        [InlineData("On fait une évaluation de dix minutes sur la cinétique ?", "")]
        [InlineData("Très bien. On fait une évaluation d'une dizaine de minutes ?", "Très bien. ")]
        [InlineData("Pour finir, on fait une dernière petite évaluation notée ?", "")]
        [InlineData("Tu as déjà bien progressé : je te propose une évaluation notée tout de suite ?", "")]
        [InlineData("Je te propose une évaluation notée maintenant, et ensuite on passe à la notion suivante ?", "")]
        // N10 d'Ismail : « [A]0 » (chimie) n'est pas une balise.
        [InlineData("Je te propose une évaluation notée maintenant sur [A]0 et k ?", "")]
        public void Propositions_evidentes_retirees(string texte, string garde)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
            {
                Assert.Equal(garde + PropositionEvaluationGarde.Relance, Filtrer(texte, 500, taille, out var remplacee));
                Assert.True(remplacee);
            }
        }

        [Theory]
        // « déjà / dernière / suivant » qui portent sur l'évaluation : passée ou autre moment, rien ne change.
        [InlineData("Bravo, déjà une évaluation notée réussie aujourd'hui, on peut passer à la demi-vie ?")]
        [InlineData("Ta dernière évaluation était une évaluation notée de trois questions, tu veux la corriger maintenant ?")]
        [InlineData("Tu veux qu'on fasse une petite évaluation notée la séance suivante ?")]
        // « une évaluation de / du / des » + sujet : pas une évaluation de la séance.
        [InlineData("Tu veux une évaluation des acquis de ton professeur ? Demande-lui.")]
        public void Dernieres_sondes_v3_texte_inchange(string texte)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
            {
                Assert.Equal(texte, Filtrer(texte, 500, taille, out var remplacee));
                Assert.False(remplacee);
            }
        }

        // ---- Le prof tient parole : message précédent qui parle d'une évaluation, quelle que soit la tournure ----

        [Theory]
        [InlineData("On termine par une évaluation notée ?")]
        [InlineData("Une petite évaluation notée pour finir, ça te tente ?")]
        [InlineData("Prêt pour une évaluation notée de trois questions ?")]
        [InlineData("Et si on finissait par une évaluation notée ?")]
        [InlineData("On s'y met : une évaluation notée de trois questions ?")]
        [InlineData("Je te propose une évaluation notée. On y va ?")]
        public void Proposition_au_message_precedent_le_prof_tient_parole(string precedent)
        {
            (string?, string?)[] fil = [("user", "Elle diminue."), ("assistant", precedent)];
            Assert.Null(PropositionEvaluationGarde.Depuis(Declencheur("Oui !", 596), 596, TypeAccueil.Aucun, fil));
            Assert.True(PropositionEvaluationGarde.ProposeMaintenant(precedent));
        }

        [Fact]
        public void Proposition_au_message_precedent_acceptee_cas1()
        {
            (string?, string?)[] fil = [("user", "Elle diminue."), ("assistant", Cas1)];
            Assert.Null(PropositionEvaluationGarde.Depuis(Declencheur("Oui, on la fait maintenant.", 596), 596, TypeAccueil.Aucun, fil));
        }

        // ---- 🟡 d'Ismail : pas d'amorce orpheline, pas de question en suspens doublée ----

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Amorce_retiree_avec_la_proposition(int taille)
        {
            var texte = "Bravo, tout est juste. Voici ce que je te propose :\nUne petite évaluation notée de trois questions, tu es partant ?";
            Assert.Equal("Bravo, tout est juste. " + PropositionEvaluationGarde.Relance, Filtrer(texte, 500, taille, out _));
        }

        [Fact]
        public void Amorce_sans_proposition_inchangee()
        {
            const string texte = "Voici ce que je te propose :\nCalcule t1/2 pour k = 0,05 s-1.";
            Assert.Equal(texte, Filtrer(texte, 500, 3, out var remplacee));
            Assert.False(remplacee);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(5000)]
        public void Question_en_suspens_pas_de_relance(int taille)
        {
            var texte = "Tu as compris pourquoi t1/2 ne dépend pas de [A]0 ? Tu veux une évaluation notée maintenant ?";
            Assert.Equal("Tu as compris pourquoi t1/2 ne dépend pas de [A]0 ? ", Filtrer(texte, 500, taille, out var remplacee));
            Assert.True(remplacee);
        }

        [Fact]
        public void Tout_le_message_etait_la_proposition_sous_deux_minutes_mot_de_cloture() =>
            Assert.Equal(PropositionEvaluationGarde.Cloture,
                Filtrer("Tu veux une petite évaluation notée maintenant ?", 100, 5000, out _));

        // ---- Contre-épreuves : rien ne change ----

        [Theory]
        [InlineData(720)]
        [InlineData(900)]
        [InlineData(0)]
        public void Assez_de_temps_ou_minuteur_absent_pas_de_garde(int secondes)
        {
            Assert.Null(PropositionEvaluationGarde.Depuis("Elle diminue.", secondes, TypeAccueil.Aucun, FilOrdinaire));
            Assert.Null(PropositionEvaluationGarde.Depuis("Elle diminue.", null, TypeAccueil.Aucun, FilOrdinaire));
        }

        [Fact]
        public void Accueil_pas_de_garde() =>
            Assert.Null(PropositionEvaluationGarde.Depuis("Bonjour", 500, TypeAccueil.PremiereSeance, FilOrdinaire));

        [Theory]
        [InlineData("On peut faire une évaluation notée ?")]
        [InlineData("je veux un contrôle")]
        [InlineData("Interro maintenant stp")]
        public void L_eleve_la_demande_pas_de_garde(string eleve) =>
            Assert.Null(PropositionEvaluationGarde.Depuis(Declencheur(eleve, 650), 650, TypeAccueil.Aucun, FilOrdinaire));

        [Fact]
        public void Evaluation_ouverte_ou_engagee_pas_de_garde()
        {
            (string?, string?)[] ouverte = [("assistant", "Top départ ! Question 1 : … [DEBUT_EVALUATION]"), ("user", "12")];
            Assert.Null(PropositionEvaluationGarde.Depuis("12", 400, TypeAccueil.Aucun, ouverte));
            (string?, string?)[] engagee = [("assistant", "Tu la fais au cahier ou à l'ordinateur ? [SUPPORT_EVALUATION]")];
            Assert.Null(PropositionEvaluationGarde.Depuis("cahier", 400, TypeAccueil.Aucun, engagee));
        }

        [Fact]
        public void Proposition_qui_engage_tout_de_suite_part_telle_quelle()
        {
            const string texte = "On fait une petite évaluation notée maintenant. Tu préfères le cahier ou l'ordinateur ? [SUPPORT_EVALUATION]";
            Assert.Equal(texte, Filtrer(texte, 500, 4, out var remplacee));
            Assert.False(remplacee);
        }
    }
}
