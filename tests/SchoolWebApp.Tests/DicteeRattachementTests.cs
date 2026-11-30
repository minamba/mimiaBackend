using SchoolWebApp.Dal.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #105 (Adam, 30/11/2026) : la copie d'une NOUVELLE dictée remplaçait la copie d'une ancienne dictée
    /// restée en attente, dans la MÊME conversation (une conversation par matière, qui vit des mois).
    /// CP : « chat. chou. char. chien. » (22/11, en attente) a reçu la copie « ri ni li / sac » de « riz. nid. lit. sac. ».
    /// CE1 : « chat, noir, grand, petit, lit » a perdu sa copie (« peti », « li »).
    /// </summary>
    public class DicteeRattachementTests
    {
        private const int Conversation = 7;
        private static readonly DateTime Le22 = new(2026, 11, 22, 18, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime Le30 = new(2026, 11, 30, 0, 1, 0, DateTimeKind.Utc);

        private static List<(int, string?, int, DateTime?)> EnAttente(string texte, DateTime creeeLe, int conv = Conversation) =>
            [(42, texte, conv, creeeLe)];

        [Fact]
        public void Cp_nouvelle_dictee_sans_mot_commun_n_ecrase_pas_l_ancienne()
        {
            var id = DicteeRepository.DicteeARattacher(
                EnAttente("chat. chou. char. chien.", Le22), "riz. nid. lit. sac.", Conversation, true, Le30);

            Assert.Null(id);
        }

        [Fact]
        public void Ce1_nouvelle_dictee_qui_partage_des_mots_n_ecrase_pas_l_ancienne()
        {
            // Avant #105 : 4 mots pleins communs sur 5 → Correspondance non nulle → l'ancienne était réécrite.
            Assert.NotNull(DicteeRepository.Correspondance("chat. noir. grand. petit. lit.", "Le petit chat noir dort sur le lit."));

            var id = DicteeRepository.DicteeARattacher(
                EnAttente("chat. noir. grand. petit. lit.", Le22), "Le petit chat noir dort sur le lit.",
                Conversation, true, Le30);

            Assert.Null(id);
        }

        [Fact]
        public void Redictee_avec_les_memes_mots_pleins_reste_rattachee()
        {
            var id = DicteeRepository.DicteeARattacher(
                EnAttente("Les arbres sont plantés.", Le22), "Les arbres sont planté.", Conversation, true, Le30);

            Assert.Equal(42, id);
        }

        [Fact]
        public void Meme_texte_exact_reste_rattache()
        {
            var id = DicteeRepository.DicteeARattacher(
                EnAttente("chat. chou. char. chien.", Le22), "chat. chou. char. chien.", Conversation, true, Le30);

            Assert.Equal(42, id);
        }

        [Fact]
        public void Archivee_au_depart_apres_sa_dictee_puis_corrigee_au_cours_suivant_reste_rattachee()
        {
            // Dictée à 18 h, archivée « en attente » au départ à 18 h 20, corrigée au cours suivant sans nouvelle dictée :
            // la dernière dictée du cours est AVANT l'archivage → règle d'origine (« planté » pour « plantés »).
            var dicteeA18h = Le22;
            var id = DicteeRepository.DicteeARattacher(
                EnAttente("Les petits arbres sont plantés dans le jardin.", Le22.AddMinutes(20)),
                "Les petits arbres sont planté dans le jardin du voisin.", Conversation, true, dicteeA18h);

            Assert.Equal(42, id);
        }

        [Fact]
        public void Sans_date_connue_regle_d_avant_inchangee()
        {
            var id = DicteeRepository.DicteeARattacher(
                EnAttente("Les petits arbres sont plantés dans le jardin.", Le22),
                "Les petits arbres sont planté dans le jardin du voisin.", Conversation, true);

            Assert.Equal(42, id);
        }
    }
}
