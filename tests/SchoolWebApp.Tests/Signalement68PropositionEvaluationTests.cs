using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #68 (Adam, bac blanc, Terminale, Yann) : évaluation notée proposée « tout de suite » à ≈ 10 min de la
    /// fin, puis retirée au « oui » faute de temps ; retest du 24/11 (KO 2) : proposée encore à 9 min 02. Garantie du code
    /// en sortie : sous 12 min, la proposition est remplacée par un rendez-vous au prochain cours.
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

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Cas1_message_exact_a_633s_remplace(int taille)
        {
            var f = PropositionEvaluationGarde.Depuis(Declencheur("Elle diminue.", 633), 633, TypeAccueil.Aucun, FilOrdinaire);
            Assert.NotNull(f);
            var sortie = Passer(f!, Cas1, taille);
            Assert.Equal("C'est juste : la vitesse diminue quand la concentration baisse. " + PropositionEvaluationGarde.Relance, sortie);
            Assert.True(f!.Remplacee);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(5000)]
        public void Cas2_retest_a_542s_remplace(int taille)
        {
            var f = PropositionEvaluationGarde.Depuis(Declencheur("k = 0,05 s-1", 542), 542, TypeAccueil.Aucun, FilOrdinaire)!;
            var sortie = Passer(f, Cas2, taille);
            Assert.Equal("Bravo, c'est exact !\n\nTu maîtrises bien la loi de vitesse. " + PropositionEvaluationGarde.Relance, sortie);
        }

        [Fact]
        public void Sous_deux_minutes_rendez_vous_sans_relance()
        {
            var f = PropositionEvaluationGarde.Depuis("ok", 100, TypeAccueil.Aucun, FilOrdinaire)!;
            Assert.EndsWith(PropositionEvaluationGarde.RendezVous, Passer(f, Cas1, 5000));
        }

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
        public void Proposition_au_message_precedent_acceptee_le_prof_tient_parole()
        {
            (string?, string?)[] fil = [("user", "Elle diminue."), ("assistant", Cas1)];
            Assert.Null(PropositionEvaluationGarde.Depuis(Declencheur("Oui, on la fait maintenant.", 596), 596, TypeAccueil.Aucun, fil));
        }

        [Fact]
        public void Evaluation_ouverte_ou_engagee_pas_de_garde()
        {
            (string?, string?)[] ouverte = [("assistant", "Top départ ! Question 1 : … [DEBUT_EVALUATION]"), ("user", "12")];
            Assert.Null(PropositionEvaluationGarde.Depuis("12", 400, TypeAccueil.Aucun, ouverte));
            (string?, string?)[] engagee = [("assistant", "Tu la fais au cahier ou à l'ordinateur ? [SUPPORT_EVALUATION]")];
            Assert.Null(PropositionEvaluationGarde.Depuis("cahier", 400, TypeAccueil.Aucun, engagee));
        }

        [Theory]
        [InlineData("Bravo ! On fera une évaluation notée au prochain cours pour vérifier tout ça.")]
        [InlineData("Tu veux qu'on fasse une petite évaluation au début de la prochaine séance ?")]
        [InlineData("Pour ton contrôle de vendredi, on peut revoir la demi-vie maintenant.")]
        [InlineData("Très bien. On passe à l'exercice suivant : calcule t1/2.")]
        public void Pas_une_proposition_pour_maintenant_texte_inchange(string texte)
        {
            var f = PropositionEvaluationGarde.Depuis("ok", 500, TypeAccueil.Aucun, FilOrdinaire)!;
            Assert.Equal(texte, Passer(f, texte, 3));
            Assert.False(f.Remplacee);
        }

        [Fact]
        public void Proposition_qui_engage_tout_de_suite_part_telle_quelle()
        {
            const string texte = "On fait une petite évaluation notée maintenant. Tu préfères le cahier ou l'ordinateur ? [SUPPORT_EVALUATION]";
            var f = PropositionEvaluationGarde.Depuis("ok", 500, TypeAccueil.Aucun, FilOrdinaire)!;
            Assert.Equal(texte, Passer(f, texte, 4));
            Assert.False(f.Remplacee);
        }
    }
}
