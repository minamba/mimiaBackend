using SchoolWebApp.Dal.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #109 (Adam, 3e, 30/11/2026) : 3 séances d'espagnol (rapports 01h20, 01h58, 03h23)
    /// et 1 d'anglais (03h50) ; le bilan hebdo disait « 2 séances », Espagnol « 1 séance » :
    /// il comptait les conversations (une par matière), pas les séances (un compte rendu chacune).
    /// </summary>
    public class BilanHebdoNombreSeancesTests
    {
        private static readonly DateTime Jour = new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void Trois_comptes_rendus_d_espagnol_font_trois_seances()
        {
            var rapports = new[] { Jour.AddHours(1).AddMinutes(20), Jour.AddHours(1).AddMinutes(58), Jour.AddHours(3).AddMinutes(23) };

            // Dernier message = l'au revoir, écrit dans la foulée du dernier compte rendu.
            Assert.Equal(3, BilanRepository.CompterSeances(rapports, Jour.AddHours(3).AddMinutes(23).AddSeconds(20)));
        }

        [Fact]
        public void Le_cas_d_Adam_donne_quatre_seances_au_total()
        {
            var espagnol = BilanRepository.CompterSeances(
                new[] { Jour.AddHours(1).AddMinutes(20), Jour.AddHours(1).AddMinutes(58), Jour.AddHours(3).AddMinutes(23) },
                Jour.AddHours(3).AddMinutes(23));
            var anglais = BilanRepository.CompterSeances(new[] { Jour.AddHours(3).AddMinutes(50) }, Jour.AddHours(3).AddMinutes(50));

            Assert.Equal(3, espagnol);
            Assert.Equal(1, anglais);
            Assert.Equal(4, espagnol + anglais);
        }

        [Fact]
        public void Une_seance_en_cours_sans_compte_rendu_compte_pour_une()
        {
            Assert.Equal(1, BilanRepository.CompterSeances(Array.Empty<DateTime>(), Jour.AddHours(9)));
        }

        [Fact]
        public void Une_seance_en_cours_apres_des_seances_conclues_s_ajoute()
        {
            var rapports = new[] { Jour.AddHours(1), Jour.AddHours(2) };

            Assert.Equal(3, BilanRepository.CompterSeances(rapports, Jour.AddHours(5)));
        }

        [Fact]
        public void L_au_revoir_ecrit_juste_apres_le_compte_rendu_n_ouvre_pas_de_seance()
        {
            var rapports = new[] { Jour.AddHours(1) };

            Assert.Equal(1, BilanRepository.CompterSeances(rapports, Jour.AddHours(1).AddSeconds(90)));
        }

        /// <summary>
        /// Contrôle d'Ismail : le bilan groupe les comptes rendus par ConversationId puis fait
        /// ToDictionary ; une clé null le ferait planter pour tout le lot (mail du lundi compris).
        /// Un compte rendu sans conversation est impossible : ConversationId est un int (entité)
        /// et la colonne est NOT NULL avec clé étrangère obligatoire (migration AjoutFichesEtRapports).
        /// Si quelqu'un le rend nullable un jour, ce test casse : ajouter alors
        /// « && r.ConversationId != null » au filtre des rapports dans BilanRepository.
        /// </summary>
        [Fact]
        public void Un_compte_rendu_a_toujours_une_conversation_donc_le_bilan_ne_plante_pas()
        {
            var type = typeof(SchoolWebApp.Dal.Entities.RapportSeance)
                .GetProperty(nameof(SchoolWebApp.Dal.Entities.RapportSeance.ConversationId))!
                .PropertyType;

            Assert.Equal(typeof(int), type);
        }
    }
}
