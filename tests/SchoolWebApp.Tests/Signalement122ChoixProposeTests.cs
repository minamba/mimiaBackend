using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #122 (Adam, CE1, lot 16) : « Dis-moi, Léa, c'est un garçon ou une fille ? » → « une fille » refusée
    /// (« ne dit pas le nom »). La réponse qui reprend un des choix de la question reçoit un fait du code.
    /// </summary>
    public class Signalement122ChoixProposeTests
    {
        private const string Tableau =
            "On va lire une petite histoire ensemble.\n\n[ARDOISE]\nLe chat de Léa\n\nLéa a un petit chat.\nIl est noir et blanc.\n"
            + "Le chat dort sur le lit.\n[/ARDOISE]\n\nLis-moi la première phrase au tableau.";
        private const string Question = "Dis-moi, Léa, c'est un garçon ou une fille ?";

        [Fact]
        public void Ko122_fil_exact_une_fille_est_un_des_choix()
        {
            // Le fait #80 ne partait pas (pas une question de nom) : rien ne guidait le modèle.
            Assert.Null(ReponseCourte.FaitNomDuTexte("une fille", Question, [Tableau, Question]));
            var fait = ReponseCourte.FaitChoixPropose("une fille", Question);
            Assert.NotNull(fait);
            Assert.Contains("« un garçon » ou « une fille »", fait);
            Assert.Contains("est l'un d'eux", fait);
            Assert.Contains("ne lui reproche pas de ne pas donner un nom", fait);
        }

        [Theory]
        [InlineData("une fille")]
        [InlineData("Une fille.")]
        [InlineData("fille")]
        [InlineData("un garçon")]
        [InlineData("garcon")]
        public void Chaque_choix_avec_ou_sans_article(string reponse) =>
            Assert.NotNull(ReponseCourte.FaitChoixPropose(reponse, Question));

        [Theory]
        [InlineData("Est-ce que le chat dort sur le lit ou sur le tapis ?", "sur le lit")]
        [InlineData("Le chat est noir ou blanc ?", "blanc")]
        [InlineData("Dis-moi, est-ce que « estudiante » c'est une identité durable ou un état passager ?", "un état passager")]
        public void Autres_questions_fermees(string question, string reponse) =>
            Assert.NotNull(ReponseCourte.FaitChoixPropose(reponse, question));

        [Theory]
        [InlineData("Léa")]                 // autre chose qu'un des choix
        [InlineData("une fille je crois")]  // le choix + autre chose : le code ne tranche pas
        [InlineData("un chat")]
        public void Reponse_qui_n_est_pas_un_choix(string reponse) =>
            Assert.Null(ReponseCourte.FaitChoixPropose(reponse, Question));

        [Theory]
        [InlineData("Comment s'appelle la petite fille ?", "une fille")]   // question ouverte : pas de choix
        [InlineData("C'est juste, oui ou non ?", "oui")]                    // oui/non : #72, rien à ajouter
        [InlineData("Il est noir ou blanc. Et il dort où ?", "blanc")]      // la DERNIÈRE question n'est pas un choix
        [InlineData("Lis la phrase.", "une fille")]                         // pas de question
        // Corpus : questions sur le choix de l'élève lui-même (pas de bonne réponse).
        [InlineData("Tu l'écris sur ton cahier ou au clavier ?", "au clavier")]
        [InlineData("Tu veux une dictée de mots ou une dictée de phrases ?", "une dictée de mots")]
        [InlineData("Tu préfères lire ou écrire ?", "lire")]
        // CORRIGER d'Ismail : les choix d'activité restent exclus (corpus122).
        [InlineData("Tu veux continuer l'histoire, ou faire autre chose ?", "faire autre chose")]
        [InlineData("On continue avec les solides, ou tu veux faire autre chose ?", "tu veux faire autre chose")]
        [InlineData("Tu veux essayer avec tes doigts ou des petits objets ?", "des petits objets")]
        [InlineData("Tu les écris sur ton cahier ou au clavier ?", "au clavier")]
        [InlineData("Vous voulez une dictée de mots ou une dictée de phrases ?", "une dictée de phrases")]
        [InlineData("Ça te dit de lire ou d'écrire ?", "lire")]
        [InlineData("Tu as envie de jouer ou de lire ?", "jouer")]
        [InlineData("On passe à un jeu ou à une dictée ?", "une dictée")]
        public void Pas_de_fait(string question, string reponse) =>
            Assert.Null(ReponseCourte.FaitChoixPropose(reponse, question));

        // CORRIGER d'Ismail (#122) : « à ton avis / selon toi / d'après toi / ça te dit » devant une question de
        // CONNAISSANCE ne l'excluent plus (cas exacts du corpus122 + variantes).
        [Theory]
        [InlineData("Un ballon de foot, à ton avis, il est dur ou mou ?", "mou")]
        [InlineData("Pour l'instant, dis-moi : une pierre, à ton avis, elle est dure ou molle ?", "molle")]
        [InlineData("À ton avis, à travers une vitre, est-ce qu'on voit ou pas ?", "pas")]
        [InlineData("Qu'est-ce que ça te dit sur le verbe à utiliser, ser ou estar ?", "estar")]
        [InlineData("Quand tu le prononces, sur quelle syllabe ta voix insiste le plus fort, la première ou la dernière ?", "la dernière")]
        [InlineData("Selon toi, le chat est noir ou blanc ?", "blanc")]
        [InlineData("D'après toi, il est content ou triste ?", "triste")]
        [InlineData("À votre avis, c'est vivant ou pas vivant ?", "pas vivant")]
        public void Question_de_connaissance_avec_tu_ton_te(string question, string reponse) =>
            Assert.NotNull(ReponseCourte.FaitChoixPropose(reponse, question));

        [Fact]
        public void Le_choix_ecrit_au_tableau_ne_compte_pas()
        {
            var prof = "[ARDOISE]\nUn garçon ou une fille ?\n[/ARDOISE]\nLis-moi la phrase.";
            Assert.Null(ReponseCourte.FaitChoixPropose("une fille", prof));
        }
    }
}
