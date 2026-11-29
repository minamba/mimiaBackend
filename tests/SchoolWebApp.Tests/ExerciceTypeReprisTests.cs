using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #93 (29/11/2026, bac blanc Terminale, Yann) : F5 pendant un exercice type → l'exercice revient au
    /// tableau, mot pour mot, au lieu d'un nouvel accueil et d'un autre exercice.
    /// </summary>
    public class ExerciceTypeReprisTests
    {
        private const string Gomme = "[TABLEAU_EFFACE]\n\n";

        private const string Enonce =
            "Exercice type — cinétique (5 points, 15 min)\n[A]0 = 0,40 mol/L ; [A] = 0,20 mol/L à t = 35 s.\n"
            + "1. Déterminer le temps de demi-réaction.\n2. En déduire k.\n3. Calculer [A] à t = 70 s.";

        private const string MessageExercice =
            "Voici ton deuxième exercice type.\n[ARDOISE]\n" + Enonce + "\n[/ARDOISE]\n"
            + "Fais-le sur ton cahier et envoie-moi la photo. [DEMANDE_DOCUMENT]";

        // Le message du worker de départ (rechargement = même chemin que « Quitter »).
        private const string Depart =
            "[FICHE]\nnotion: cinétique\n[/FICHE]\n[RAPPORT]Un dernier exercice a été proposé mais interrompu par le "
            + "départ d'Adam avant toute réponse.[/RAPPORT]\n[FIN_SEANCE]";

        private static (string?, string?, bool) P(string c) => ("assistant", c, false);
        private static (string?, string?, bool) E(string c, bool photo = false) => ("user", c, photo);

        private static string? Lire(params (string?, string?, bool)[] m) => ExerciceTypeRepris.TableauARemettre(m, Gomme);

        [Fact]
        public void Cas_d_Adam_F5_avant_de_repondre_l_exercice_revient_mot_pour_mot() =>
            Assert.Equal(Enonce, Lire(E("Un autre exercice type ?"), P(MessageExercice), P(Depart)));

        [Fact]
        public void Depart_ecrit_avant_l_exercice_n_y_change_rien() =>
            Assert.Equal(Enonce, Lire(P(Depart), E("oui"), P(MessageExercice)));

        [Fact]
        public void Reponse_tapee_sans_photo_l_exercice_reste_a_rendre() =>
            Assert.Equal(Enonce, Lire(P(MessageExercice), E("t1/2 = 35 s"),
                P("Fais-le sur ton cahier et envoie-moi la photo. [DEMANDE_DOCUMENT]"), P(Depart)));

        [Fact]
        public void Photo_envoyee_rien_a_reprendre() =>
            Assert.Null(Lire(P(MessageExercice), E("voilà", photo: true), P(Depart)));

        [Fact]
        public void Photo_envoyee_puis_correction_au_tableau_rien_a_reprendre() =>
            Assert.Null(Lire(P(MessageExercice), E("voilà", photo: true),
                P("Correction :\n[ARDOISE]\n1. t1/2 = 35 s ✓\n[/ARDOISE]"), P(Depart)));

        [Fact]
        public void Tableau_de_revision_ordinaire_sans_cahier_pas_de_reprise() =>
            Assert.Null(Lire(P("On révise la demi-vie.\n[ARDOISE]\nt1/2 = ln2 / k\n[/ARDOISE]\nTu me redis la formule ?"), P(Depart)));

        [Fact]
        public void Cahier_demande_dans_un_message_suivant_compte() =>
            Assert.Equal(Enonce, Lire(P("Voici l'énoncé :\n[ARDOISE]\n" + Enonce + "\n[/ARDOISE]"), E("ok"),
                P("Prends ton cahier, fais-le seul et envoie-moi une photo."), P(Depart)));

        [Fact]
        public void Seance_conclue_par_le_professeur_pas_de_reprise() =>
            Assert.Null(Lire(P(MessageExercice), P("Bravo pour aujourd'hui ! [RAPPORT]…[/RAPPORT] [FIN_SEANCE]")));

        [Fact]
        public void Deuxieme_F5_le_tableau_remis_par_l_application_revient_encore() =>
            Assert.Equal(Enonce, Lire(P(MessageExercice), P(Depart),
                P(Gomme + ExerciceTypeRepris.Bloc(Enonce) + "Tu retrouves ton exercice au tableau."), P(Depart)));

        [Fact]
        public void Tableau_remis_sans_exercice_cahier_plus_haut_pas_de_reprise() =>
            Assert.Null(Lire(P("[ARDOISE]\nt1/2 = ln2 / k\n[/ARDOISE]"),
                P(Gomme + ExerciceTypeRepris.Bloc("t1/2 = ln2 / k") + "Re !")));

        [Fact]
        public void Historique_vide_ou_sans_tableau() =>
            Assert.Null(Lire(E("bonjour"), P("Bonjour ! Fais-le sur ton cahier et envoie la photo.")));

        [Fact]
        public void Bloc_non_ferme_lu_jusqu_a_la_fin_comme_l_ecran() =>
            Assert.Equal("[A]0 = 0,40 mol/L\nFais-le sur ton cahier et envoie-moi la photo.",
                Lire(P("[ARDOISE]\n[A]0 = 0,40 mol/L\nFais-le sur ton cahier et envoie-moi la photo.")));
    }
}
