using SchoolWebApp.Api.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #125 (Adam, CE1, 30/11/2026, lot 16) : la reprise de la dictée 12 (« riz, lit, pain ») se ferme par
    /// un bloc [DICTEE_CORRIGEE] ; le serveur créait une dictée 14 EN DOUBLE (titre de la 12, texte et copie de la 13).
    /// Pendant une reprise par numéro, le bloc ferme la dictée reprise : aucune nouvelle ligne.
    /// </summary>
    public class Signalement125RepriseDicteeTests
    {
        // Accueil tel que persisté : gomme + tableau remis par l'application (DicteeEnAttente → [DICTEE_AU_TABLEAU]12) + réponse.
        private const string Accueil =
            "[TABLEAU_EFFACE]\n[DICTEE_AU_TABLEAU]12[/DICTEE_AU_TABLEAU]\n"
            + "On corrige la dictée qui attendait : erreur n°1, tu avais écrit « ri » pour « riz ». "
            + "Écoute bien la fin du mot, et réécris-le.";

        // Réponse du professeur après « riz » (bloc de clôture, titre de la dictée 12).
        private const string Cloture =
            "Bravo, « riz » est juste ! Ta dictée est maintenant entièrement juste.\n"
            + "[DICTEE_CORRIGEE]\ntitre: Dictée de mots riz, lit, pain\netat: corrigee\ndicte:\ncopie:\n"
            + "remarque: Test Adam a corrigé seul « riz » après un rappel sur les lettres muettes. "
            + "Il avait déjà bien écrit « lit » et « pain ». La dictée est maintenant entièrement juste.\n"
            + "[/DICTEE_CORRIGEE]";

        // La dictée 13 (« dos. pot. nid. ») plus tôt dans la même conversation 58.
        private const string Dictee13 =
            "[DICTEE]dos. pot. nid.[/DICTEE]";
        private const string Cloture13 =
            "[DICTEE_CORRIGEE]\ntitre: Dictée de mots dos, pot, nid\netat: corrigee\ndicte:\ncopie:\nremarque: juste.\n[/DICTEE_CORRIGEE]";

        [Fact]
        public void Ko125_fil_exact_le_bloc_de_cloture_de_la_reprise_ne_cree_pas_de_dictee()
        {
            var etat = LecteurDictee.EtatCorrection([Dictee13, Cloture13, Accueil]);
            Assert.True(etat.Ouverte);
            Assert.Equal(12, etat.DicteeId);
            Assert.NotNull(LecteurDictee.Lire(Cloture)); // le bloc était bien lu → nouvelle ligne avant le correctif
            Assert.True(LecteurDictee.BlocDeLaReprise(etat));
        }

        [Fact]
        public void Cloture_ecrite_au_tour_meme_de_l_accueil_est_aussi_celle_de_la_reprise()
        {
            // L'en-tête remis par l'application, lu seul (le bloc est dans la réponse qui suit).
            var enTete = "[TABLEAU_EFFACE]\n[DICTEE_AU_TABLEAU]12[/DICTEE_AU_TABLEAU]\n";
            Assert.True(LecteurDictee.BlocDeLaReprise(LecteurDictee.EtatCorrection([enTete])));
            Assert.False(LecteurDictee.BlocDeLaReprise(LecteurDictee.EtatCorrection(["[TABLEAU_EFFACE]"])));
            Assert.False(LecteurDictee.BlocDeLaReprise(LecteurDictee.EtatCorrection([string.Empty])));
        }

        [Fact]
        public void Nouvelle_dictee_apres_la_reprise_s_archive_normalement()
        {
            // Reprise de la 12, puis le professeur dicte une NOUVELLE dictée : [DICTEE] ferme la reprise.
            var etat = LecteurDictee.EtatCorrection([Accueil, "Très bien ! Nouvelle dictée : [DICTEE]le chat dort.[/DICTEE]"]);
            Assert.False(LecteurDictee.BlocDeLaReprise(etat));
        }

        [Fact]
        public void Dictee_de_la_seance_corrigee_au_tableau_de_comparaison_s_archive_normalement()
        {
            var tableau = LecteurDictee.TableauDeComparaison("dos. pot. nid.", "do pot ni");
            var etat = LecteurDictee.EtatCorrection([Dictee13, tableau]);
            Assert.True(etat.Ouverte);
            Assert.Null(etat.DicteeId);
            Assert.False(LecteurDictee.BlocDeLaReprise(etat));
        }

        [Fact]
        public void Sans_correction_en_cours_rien_ne_change()
        {
            Assert.False(LecteurDictee.BlocDeLaReprise(CorrectionDictee.Fermee));
            Assert.False(LecteurDictee.BlocDeLaReprise(LecteurDictee.EtatCorrection([Dictee13])));
            // Reprise déjà fermée par un bloc précédent : une dictée suivante n'est pas « la reprise ».
            Assert.False(LecteurDictee.BlocDeLaReprise(LecteurDictee.EtatCorrection([Accueil, Cloture])));
        }
    }
}
