using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #107 (Adam, CE1, 30/11/2026) : dictée « sac. pot. rue. nez. chat. », copie « sac pot ru / ne cha ».
    /// (1) « il manque la lettre « e » dans « ne », pour écrire « nez » » ; (2) à la séance suivante, la reprise repart
    /// de « Erreur n°1 … « ru » » alors que « rue » et « nez » ont été réécrits juste.
    /// </summary>
    public class Signalement107DicteeRepriseTests
    {
        private const string Dicte = "sac. pot. rue. nez. chat.";
        private const string Copie = "sac pot ru\nne cha";

        [Fact]
        public void Le_tableau_dit_la_lettre_qui_manque_a_chaque_numero()
        {
            var m = EcartsDictee.Marqueur(Dicte, Copie)!;
            Assert.Contains("n°1 — dictée « rue. » / sa copie « ru » (il manque la lettre « e » à la fin)", m);
            Assert.Contains("n°2 — dictée « nez. » / sa copie « ne » (il manque la lettre « z » à la fin)", m);
            Assert.Contains("n°3 — dictée « chat. » / sa copie « cha » (il manque la lettre « t » à la fin)", m);
        }

        [Theory]
        [InlineData("maison", "maion", "il manque la lettre « s »")]
        [InlineData("temps", "tem", "il manque les lettres « ps » à la fin")]
        [InlineData("chat", "chas", null)]          // lettre remplacée : rien de sûr à dire
        [InlineData("été", "ete", null)]            // accents : rien
        [InlineData("le chat", "le cha", null)]     // plusieurs mots : rien
        [InlineData("chat", "chatt", null)]         // lettre en trop : rien
        public void Lettres_manquantes_seulement_les_cas_surs(string dicte, string copie, string? attendu)
        {
            Assert.Equal(attendu, EcartsDictee.LettresManquantes(new EcartDictee(1, dicte, copie)));
        }

        [Fact]
        public void Reprise_d_Adam_rue_et_nez_deja_corriges_on_reprend_au_n3()
        {
            var messages = new[] { "[DICTÉE AU CLAVIER] sac pot ru\nne cha", "rue", "nez" };
            var fait = EcartsDictee.FaitDejaCorriges(Dicte, Copie, messages)!;
            Assert.Contains("n°1 (« rue »), n°2 (« nez »)", fait);
            Assert.Contains("Reprends au n°3", fait);
        }

        [Fact]
        public void J_ai_deja_corrige_rue_compte()
        {
            var fait = EcartsDictee.FaitDejaCorriges(Dicte, Copie, new[] { "J'ai déjà corrigé rue" })!;
            Assert.Contains("n°1 (« rue »)", fait);
            Assert.Contains("Reprends au n°2", fait);
        }

        [Fact]
        public void Tout_corrige_il_n_en_reste_aucun()
        {
            var fait = EcartsDictee.FaitDejaCorriges(Dicte, Copie, new[] { "rue", "Nez.", "chat" })!;
            Assert.Contains("Il n'en reste aucun", fait);
        }

        [Theory]
        [InlineData("[DICTÉE AU CLAVIER] sac pot rue nez chat")] // une copie rendue, pas une correction
        [InlineData("c'est rue ?")]                             // question
        [InlineData("est-ce que ça s'écrit rue")]               // question sans « ? »
        [InlineData("Le chat de la rue dort sur le nez.")]      // phrase recopiée : trop longue
        [InlineData("ru ou rue")]                               // hésitation : la forme fautive est là
        [InlineData("je sais pas écrire rue")]                  // négation
        [InlineData("ru")]                                      // toujours faux
        [InlineData("")]
        public void Ne_compte_pas_pour_corrige(string message)
        {
            Assert.Null(EcartsDictee.FaitDejaCorriges(Dicte, Copie, new[] { message }));
        }

        [Fact]
        public void Sans_message_ni_numeros_rien()
        {
            Assert.Null(EcartsDictee.FaitDejaCorriges(Dicte, Copie, []));
            Assert.Null(EcartsDictee.FaitDejaCorriges(Dicte, "au clavier", new[] { "rue" })); // pas de numéros au tableau
        }
    }
}
