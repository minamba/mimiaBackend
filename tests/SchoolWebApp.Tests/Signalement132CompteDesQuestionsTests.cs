using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #132 (Adam, 04/12/2026, conversation 57) : évaluation annoncée de quatre questions, « Je suis prêt »
    /// → question 1 redonnée par le code, puis réponses aux questions 1, 2, 3 → « Voilà la note : 4 sur 4 » avec 3
    /// questions. Garantie : pendant le contrôle, le serveur compte les questions annoncées et les numéros déjà posés
    /// (une question redonnée ne compte qu'une fois). Voir CompteDesQuestions.
    /// </summary>
    public class Signalement132CompteDesQuestionsTests
    {
        private static (string?, string?) P(string c) => ("assistant", c);
        private static (string?, string?) E(string c) => ("user", c);

        // Messages exacts du fil joint au signalement (fil-68-conv57.txt).
        private const string Q1 =
            "Parfait, c'est une évaluation de quatre questions sur la cinétique chimique.\n\n"
            + "Question 1. On a [A]0 = 0,80 mol/L et k = 0,030 s⁻¹ pour une réaction d'ordre 1. Calcule [A] à t = 20 s.\n\n"
            + "[ARDOISE]\nQuestion 1 :\n[A](t) = [A]0 × exp(-kt)\n\n[A]0 = 0,80 mol/L\nk = 0,030 s⁻¹\nt = 20 s\n\nCalcule [A](20 s).\n[/ARDOISE]\n\n"
            + "Réponds quand tu es prêt.\n\n[DEBUT_EVALUATION]";

        private const string Q1Redonnee =
            "D'accord, c'est parti ! Voici la question 1, j'attends ta réponse :\n\n"
            + "Question 1. On a [A]0 = 0,80 mol/L et k = 0,030 s⁻¹ pour une réaction d'ordre 1. Calcule [A] à t = 20 s.";

        private const string Q2 =
            "D'accord, c'est noté.\n\nQuestion 2. On a [A]0 = 0,25 mol/L et t1/2 = 15 s pour une réaction d'ordre 1. Calcule la constante de vitesse k.\n\n"
            + "[ARDOISE]\nQuestion 2 :\nt1/2 = ln2 / k\n\n[A]0 = 0,25 mol/L\nt1/2 = 15 s\n\nCalcule k.\n[/ARDOISE]";

        private const string Q3 =
            "D'accord, c'est noté.\n\nQuestion 3. On a une réaction d'ordre 1 avec k = 0,025 s⁻¹. Calcule la vitesse volumique de disparition du réactif A quand [A] = 0,60 mol/L.\n\n"
            + "[ARDOISE]\nQuestion 3 :\nv = k × [A]\n\nk = 0,025 s⁻¹\n[A] = 0,60 mol/L\n\nCalcule v.\n[/ARDOISE]";

        private static readonly (string?, string?)[] Fil57 =
        [
            P("[TABLEAU_EFFACE]\n\nBonjour Adam. Ta cinétique chimique reste validée à 97 %, c'est du solide pour ton bac blanc dans 11 jours."),
            E("Je préfère faire une évaluation notée sur la cinétique maintenant, s'il te plaît."),
            P(Q1),
            E("Je suis prêt"),
            P(Q1Redonnee),
            E("[A] = 0,80 × exp(-0,030 × 20) = 0,80 × exp(-0,6) ≈ 0,44 mol/L"),
            P(Q2),
            E("k = ln2 / t1/2 = 0,693 / 15 ≈ 0,046 s⁻¹"),
            P(Q3),
        ];

        [Fact]
        public void Fil57_apres_la_question_3_le_fait_demande_la_question_4()
        {
            var fait = CompteDesQuestions.Fait(Fil57);
            Assert.NotNull(fait);
            Assert.Contains("tu en as annoncé 4", fait);
            Assert.Contains("Déjà posées : 1, 2, 3", fait);
            Assert.Contains("Il en reste 1 à poser : la prochaine est la question 4", fait);
            Assert.Contains("Pas de note avant sa réponse à la question 4", fait);
        }

        [Fact]
        public void La_question_1_redonnee_ne_compte_qu_une_fois()
        {
            var etat = CompteDesQuestions.Lire(Fil57[..5]);
            Assert.NotNull(etat);
            Assert.Equal(4, etat!.Value.Annoncees);
            Assert.Equal([1], etat.Value.Posees);
        }

        [Fact]
        public void Toutes_les_questions_posees_aucun_fait()
        {
            (string?, string?)[] fil = [.. Fil57, E("v = 0,015 mol·L⁻¹·s⁻¹"), P("D'accord, c'est noté.\n\nQuestion 4. Calcule t1/2 pour k = 0,050 s⁻¹.")];
            Assert.Null(CompteDesQuestions.Fait(fil));
        }

        [Fact]
        public void Controle_ferme_aucun_fait()
        {
            (string?, string?)[] fil = [.. Fil57, E("0,015"), P("Voilà la note.\n[EVALUATION]\nnote: 20\n[/EVALUATION]")];
            Assert.Null(CompteDesQuestions.Fait(fil));
        }

        [Fact]
        public void Sans_annonce_du_nombre_aucun_fait()
        {
            (string?, string?)[] fil = [E("On fait l'évaluation."), P("Question 1. Calcule 3 × 4.\n[DEBUT_EVALUATION]")];
            Assert.Null(CompteDesQuestions.Fait(fil));
        }

        [Fact]
        public void Message_sans_numero_on_ne_sait_plus_compter_aucun_fait()
        {
            (string?, string?)[] fil = [.. Fil57[..7], E("0,046"), P("D'accord, c'est noté. Question suivante : calcule v pour k = 0,025 s⁻¹.")];
            Assert.Null(CompteDesQuestions.Fait(fil));
        }

        [Fact]
        public void Annonce_dans_la_proposition_et_sur_N_et_ordinaux()
        {
            (string?, string?)[] fil =
            [
                P("On fait une évaluation en 3 questions ? [SUPPORT_EVALUATION]"),
                E("[ÉVALUATION À L'ORDINATEUR — l'élève a cliqué sur « L'ordinateur ».]"),
                P("Première question : combien font 7 × 8 ?\n[DEBUT_EVALUATION]"),
            ];
            Assert.Contains("tu en as annoncé 3", CompteDesQuestions.Fait(fil));
            Assert.Contains("la prochaine est la question 2", CompteDesQuestions.Fait(fil));

            (string?, string?)[] surN = [P("Question 1 (sur 5) : combien font 6 × 7 ?\n[DEBUT_EVALUATION]")];
            Assert.Equal(5, CompteDesQuestions.Lire(surN)!.Value.Annoncees);
        }

        [Fact]
        public void L_annonce_d_une_evaluation_precedente_ne_compte_pas()
        {
            (string?, string?)[] fil =
            [
                P("Une évaluation de cinq questions.\nQuestion 1. 2 + 2 ?\n[DEBUT_EVALUATION]"),
                E("4"),
                P("Voilà la note.\n[EVALUATION]\nnote: 20\n[/EVALUATION]"),
                E("On en refait une."),
                P("Question 1. Calcule 9 × 9.\n[DEBUT_EVALUATION]"),
            ];
            Assert.Null(CompteDesQuestions.Fait(fil));
        }

        // CORRIGER Ismail (point 3) : un numéro posé plus grand que le nombre annoncé = le compte n'est plus sûr → silence.
        [Fact]
        public void Numero_superieur_a_l_annonce_aucun_fait()
        {
            (string?, string?)[] fil =
            [
                P("C'est une évaluation de trois questions.\nQuestion 1. Calcule 6 × 7.\n[DEBUT_EVALUATION]"),
                E("42"),
                P("C'est noté.\nQuestion 4. Calcule 8 × 9."),
            ];
            Assert.Null(CompteDesQuestions.Fait(fil));
        }
    }
}
