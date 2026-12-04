using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Retest #68 d'Adam (24/11/2026, KO 1, ligne de test 294) : « Je suis prêt. » juste après la question 1 et
    /// [DEBUT_EVALUATION] noté comme la réponse à la question 1 (« D'accord, c'est noté. Question 2. … »).
    /// Garantie du code : dans cet état, le code redonne la question 1 sans appeler le modèle. Voir MiseEnRouteEvaluation.
    /// </summary>
    public class EvaluationMiseEnRouteTests
    {
        // Message du professeur de 23:50:04 (captures 68-apres-clic-ordinateur / 68-pret-puis-q2), au format du fil.
        private const string Q1Adam =
            "Parfait, ça compte trois questions sur la cinétique.\n\n"
            + "Question 1. On a [A]0 = 0,80 mol/L et k = 0,025 s⁻¹ pour une réaction d'ordre 1. Calcule la concentration [A] à t = 40 s.\n\n"
            + "[ARDOISE]\nQuestion 1 :\n[A](t) = [A]0 × exp(-kt)\n\n[A]0 = 0,80 mol/L\nk = 0,025 s⁻¹\nt = 40 s\n\nCalcule [A](40 s).\n[/ARDOISE]\n\n"
            + "Dis-moi quand tu es prêt, ou réponds directement.\n[DEBUT_EVALUATION]";

        private static (string?, string?) P(string c) => ("assistant", c);
        private static (string?, string?) E(string c) => ("user", c);

        private static readonly (string?, string?)[] FilAdam =
        [
            P("Tu veux qu'on fasse une évaluation notée de trois questions sur la cinétique ? [SUPPORT_EVALUATION]"),
            E("[ÉVALUATION À L'ORDINATEUR — l'élève a cliqué sur « L'ordinateur ».]"),
            P(Q1Adam),
        ];

        // Le message du tour tel que l'agent le reçoit : le rappel du contrôle est joint par le builder.
        private static string Tour(string dit) => dit + "\n\n" + PromptsPedagogiques.MarqueurEvaluationEnCours();

        [Fact]
        public void Cause_le_rappel_du_controle_demande_d_enchainer_sur_la_question_suivante()
        {
            var rappel = PromptsPedagogiques.MarqueurEvaluationEnCours();
            Assert.Contains("c'est noté", rappel);
            Assert.Contains("poses la question suivante", rappel);
        }

        [Fact]
        public void Ko_adam_je_suis_pret_le_code_redonne_la_question_1()
        {
            var r = MiseEnRouteEvaluation.Reponse(FilAdam, Tour("Je suis prêt."));
            Assert.NotNull(r);
            Assert.StartsWith(MiseEnRouteEvaluation.Ouverture, r);
            Assert.Contains("Question 1. On a [A]0 = 0,80 mol/L et k = 0,025 s⁻¹", r);
            Assert.Contains("Calcule la concentration [A] à t = 40 s.", r);
            Assert.DoesNotContain("noté", r);
            Assert.DoesNotContain("Question 2", r);
            Assert.DoesNotContain("prêt", r);           // ni « Dis-moi quand tu es prêt » recopié, ni accord genré
            Assert.DoesNotContain("[", r.Replace("[A]", ""));  // aucune balise, aucun bloc d'écran recopié
        }

        [Theory]
        [InlineData("Je suis prêt.")]
        [InlineData("je suis prête")]
        [InlineData("Prêt !")]
        [InlineData("Ok")]
        [InlineData("ok c'est bon")]
        [InlineData("D'accord.")]
        [InlineData("Vas-y")]
        [InlineData("vas y")]
        [InlineData("Allez-y !")]
        [InlineData("C'est parti !")]
        [InlineData("Oui, je suis prêt.")]
        [InlineData("oui vas-y")]
        [InlineData("On commence")]
        [InlineData("tu peux commencer")]
        [InlineData("Go")]
        [InlineData("let's go")]
        [InlineData("I'm ready")]
        [InlineData("listo")]
        [InlineData("je suis pret")]                    // sans accent
        [InlineData("Je suis prêt 👍")]
        [InlineData("ok je t’écoute")]                   // apostrophe typographique
        public void Mises_en_route_reconnues(string dit)
        {
            Assert.True(MiseEnRouteEvaluation.EstMiseEnRoute(dit), dit);
            Assert.NotNull(MiseEnRouteEvaluation.Reponse(FilAdam, Tour(dit)));
        }

        [Theory]
        [InlineData("oui")]                              // peut répondre à un vrai/faux
        [InlineData("non")]
        [InlineData("c'est bon")]                        // politesse seule
        [InlineData("bon")]
        [InlineData("pas prêt")]
        [InlineData("je suis pas prêt")]
        [InlineData("Je ne suis pas prête, attends")]
        [InlineData("attends")]
        [InlineData("0,59 mol/L")]
        [InlineData("Je suis prêt, [A] = 0,59 mol/L")]   // la réponse dans le même message
        [InlineData("je suis prêt c'est 0,59")]          // sans ponctuation
        [InlineData("prêt ? c'est quoi k déjà")]
        [InlineData("je comprends pas la question")]
        [InlineData("ok mais je sais pas")]
        [InlineData("vas-y je pense que c'est 0,59 mol/L")]
        [InlineData("")]
        public void Pas_une_mise_en_route_le_modele_repond(string dit)
        {
            Assert.False(MiseEnRouteEvaluation.EstMiseEnRoute(dit), dit);
            Assert.Null(MiseEnRouteEvaluation.Reponse(FilAdam, Tour(dit)));
        }

        [Fact]
        public void Hors_controle_je_suis_pret_ne_touche_a_rien()
        {
            (string?, string?)[] fil = [P("Tu me dis quand tu es prêt et je lance le chrono.")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(fil, "Je suis prêt."));
            Assert.Null(MiseEnRouteEvaluation.Reponse([], "Je suis prêt."));
        }

        [Fact]
        public void Controle_ferme_ou_abandonne_rien()
        {
            (string?, string?)[] ferme = [.. FilAdam, E("0,59"), P("D'accord. [EVALUATION]note: 15[/EVALUATION]")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(ferme, "ok"));
            (string?, string?)[] abandon = [.. FilAdam, P("[EVALUATION_ABANDONNEE]")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(abandon, "ok"));
        }

        [Fact]
        public void Question_1_deja_repondue_rien()
        {
            // Après une vraie réponse, « ok » ne se rattache plus à la question 1 (le modèle répond comme d'habitude).
            (string?, string?)[] fil = [.. FilAdam, E("0,59 mol/L"), P("D'accord, c'est noté. Question 2. Calcule k.")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(fil, "ok"));
        }

        [Fact]
        public void Deuxieme_mise_en_route_apres_la_reponse_du_code_le_modele()
        {
            // CORRIGER Ismail (04/12) : le code n'intervient qu'UNE fois par évaluation.
            var code = MiseEnRouteEvaluation.Reponse(FilAdam, "Je suis prêt.")!;
            (string?, string?)[] fil = [.. FilAdam, E("Je suis prêt."), P(code)];
            Assert.Null(MiseEnRouteEvaluation.Reponse(fil, Tour("ok vas-y")));
            Assert.Null(MiseEnRouteEvaluation.Reponse(fil, Tour("Je suis prêt.")));
            // La vraie réponse ensuite : le modèle reprend la main.
            Assert.Null(MiseEnRouteEvaluation.Reponse(fil, Tour("0,59 mol/L")));
        }

        [Fact]
        public void Au_cahier_jamais()
        {
            // Clic « Mon cahier » : le top départ suit le « prêt », et le sujet entier est au tableau.
            (string?, string?)[] clic =
            [
                E("[ÉVALUATION AU CAHIER — l'élève a cliqué sur « Mon cahier ».]"),
                P("Le sujet est au tableau. [ARDOISE]1. Calcule k.\n2. Calcule t½.[/ARDOISE] Tu me dis quand tu es prêt."),
                E("Je suis prêt."),
                P("C'est parti, bon courage. Question 1 et question 2 au tableau. [DEBUT_EVALUATION]"),
            ];
            Assert.Null(MiseEnRouteEvaluation.Reponse(clic, "ok"));

            // Support dit par écrit, top départ qui nomme la question 1 seule : toujours rien au cahier.
            (string?, string?)[] dit =
            [
                P("Cahier ou ordinateur ? [SUPPORT_EVALUATION]"),
                E("Mon cahier"),
                P("C'est parti, commence par la question 1 au tableau, bon courage. [DEBUT_EVALUATION]"),
            ];
            Assert.Null(MiseEnRouteEvaluation.Reponse(dit, "ok"));

            // Cas qui ISOLE la garde du cahier : top départ qui pose la question 1 seule, comme à l'ordinateur.
            (string?, string?)[] isole =
            [
                E("[ÉVALUATION AU CAHIER — l'élève a cliqué sur « Mon cahier ».]"),
                P("Question 1 : calcule la constante k de la réaction. [DEBUT_EVALUATION]"),
            ];
            Assert.Null(MiseEnRouteEvaluation.Reponse(isole, "ok"));
            (string?, string?)[] isoleDit = [E("cahier"), P("Question 1 : calcule la constante k de la réaction. [DEBUT_EVALUATION]")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(isoleDit, "ok"));
            // Même top départ après le clic « L'ordinateur » : le code répond.
            (string?, string?)[] ordi =
            [
                E("[ÉVALUATION À L'ORDINATEUR — l'élève a cliqué sur « L'ordinateur ».]"),
                P("Question 1 : calcule la constante k de la réaction. [DEBUT_EVALUATION]"),
            ];
            Assert.NotNull(MiseEnRouteEvaluation.Reponse(ordi, "ok"));
        }

        [Fact]
        public void Top_depart_sans_question_1_rien()
        {
            (string?, string?)[] fil = [P("C'est parti, bon courage ! [DEBUT_EVALUATION]")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(fil, "ok"));
            (string?, string?)[] numeroSeul = [P("Question 1. [DEBUT_EVALUATION] Dis-moi quand tu es prêt.")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(numeroSeul, "ok"));
        }

        [Fact]
        public void Sujet_entier_dans_le_top_depart_rien()
        {
            (string?, string?)[] fil = [P("Question 1. Calcule k.\nQuestion 2. Calcule t½.\nDis-moi quand tu es prêt. [DEBUT_EVALUATION]")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(fil, "Je suis prêt."));
        }

        [Fact]
        public void Mot_de_mise_en_route_dans_la_question_1_rien()
        {
            // « I'm ready » peut être LA réponse attendue.
            (string?, string?)[] anglais = [P("Question 1: translate into English « je suis prêt ». [DEBUT_EVALUATION]")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(anglais, "I'm ready"));
            (string?, string?)[] traduis = [P("Question 1 : traduis en français « I am ready, let's go ». [DEBUT_EVALUATION]")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(traduis, "je suis prêt"));
            (string?, string?)[] ok = [P("Question 1 : quel mot anglais de deux lettres veut dire « d'accord » ? [DEBUT_EVALUATION]")];
            Assert.Null(MiseEnRouteEvaluation.Reponse(ok, "ok"));
        }

        [Fact]
        public void Question_1_au_tableau_seulement_reponse_courte_sans_recopie()
        {
            (string?, string?)[] fil = [P("C'est parti ! [ARDOISE]Question 1 : calcule 12 × 7.[/ARDOISE] Dis-moi quand tu es prête. [DEBUT_EVALUATION]")];
            var r = MiseEnRouteEvaluation.Reponse(fil, "prête");
            Assert.Equal(MiseEnRouteEvaluation.Ouverture + " J'attends ta réponse à la question 1, juste au-dessus.", r);
        }

        [Fact]
        public void Question_1_sans_tableau_recopiee()
        {
            (string?, string?)[] fil = [P("Première question : combien font 7 × 8 ? Tu peux répondre quand tu veux. [DEBUT_EVALUATION]")];
            var r = MiseEnRouteEvaluation.Reponse(fil, "c'est parti");
            Assert.Equal(MiseEnRouteEvaluation.Ouverture + " Voici la question 1, j'attends ta réponse :\n\nPremière question : combien font 7 × 8 ?", r);
        }

        [Fact]
        public void Faits_du_code_joints_ignores_mais_pas_le_texte_de_l_eleve()
        {
            Assert.Equal("Je suis prêt.", MiseEnRouteEvaluation.DitParLEleve("Je suis prêt.\n\n[CONTRÔLE EN COURS — …]\n[TEMPS : 6 min]"));
            Assert.Equal("Je suis prêt.\nC'est 0,59", MiseEnRouteEvaluation.DitParLEleve("Je suis prêt.\nC'est 0,59\n\n[CONTRÔLE EN COURS]"));
            Assert.False(MiseEnRouteEvaluation.EstMiseEnRoute(MiseEnRouteEvaluation.DitParLEleve("Je suis prêt.\nC'est 0,59")));
        }
    }
}
