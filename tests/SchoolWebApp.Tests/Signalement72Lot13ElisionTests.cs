using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// 🟡 d'Ismail (#72 lot 13) : le message du code disait « Quel est le contraire de « ajouter » ? ». En CE1, la forme juste
    /// est « d'« ajouter » » (voyelle ou h muet) ; « de « haut » » (h aspiré), « de « oui » », « de « onze » » restent.
    /// </summary>
    public class Signalement72Lot13ElisionTests
    {
        [Theory]
        [InlineData("ajouter", "Quel est le contraire d'« ajouter » ?")]
        [InlineData("heureux", "Quel est le contraire d'« heureux » ?")]
        [InlineData("ouvert", "Quel est le contraire d'« ouvert » ?")]
        [InlineData("Alto", "Quel est le contraire d'« alto » ?")]
        [InlineData("énorme", "Quel est le contraire d'« énorme » ?")]
        [InlineData("intérieur", "Quel est le contraire d'« intérieur » ?")]
        [InlineData("utile", "Quel est le contraire d'« utile » ?")]
        [InlineData("habillé", "Quel est le contraire d'« habillé » ?")]
        [InlineData("humide", "Quel est le contraire d'« humide » ?")]
        [InlineData("honnête", "Quel est le contraire d'« honnête » ?")]
        [InlineData("horizontal", "Quel est le contraire d'« horizontal » ?")]
        [InlineData("hiver", "Quel est le contraire d'« hiver » ?")]
        [InlineData("haut", "Quel est le contraire de « haut » ?")]
        [InlineData("hardi", "Quel est le contraire de « hardi » ?")]
        [InlineData("honteux", "Quel est le contraire de « honteux » ?")]
        [InlineData("oui", "Quel est le contraire de « oui » ?")]
        [InlineData("onze", "Quel est le contraire de « onze » ?")]
        [InlineData("chaud", "Quel est le contraire de « chaud » ?")]
        [InlineData("rapide", "Quel est le contraire de « rapide » ?")]
        [InlineData("yaourt", "Quel est le contraire de « yaourt » ?")]
        // Ismail v2 (lot 14) : 🟠 « haïr » aspiré ; 🟡 « hier » muet (mot exact, « hiérarchie » reste aspiré) ; 🟡 « œuf » (œ = voyelle).
        [InlineData("haïr", "Quel est le contraire de « haïr » ?")]
        [InlineData("haine", "Quel est le contraire de « haine » ?")]
        [InlineData("hier", "Quel est le contraire d'« hier » ?")]
        [InlineData("hiérarchie", "Quel est le contraire de « hiérarchie » ?")]
        [InlineData("œuf", "Quel est le contraire d'« œuf » ?")]
        public void Question_contraires_elision(string mot, string attendu) =>
            Assert.Equal(attendu, OuiSansReponseGarde.Question(mot, contraires: true));

        [Fact]
        public void Message_du_code_avec_elision()
        {
            Assert.Equal("« Oui », ce n'est pas encore une réponse pour « ajouter ». Quel est le contraire d'« ajouter » ?",
                OuiSansReponseGarde.MessageDuCode("oui", "ajouter", contraires: true));
            Assert.Equal("« Ouais », ce n'est pas encore une réponse pour « heureux ». Quel est le contraire d'« heureux » ?",
                OuiSansReponseGarde.MessageDuCode("ouais", "heureux", contraires: true));
        }

        [Fact]
        public void Hors_contraires_inchange() =>
            Assert.Equal("Quelle est ta réponse pour « ouvert » ?", OuiSansReponseGarde.Question("ouvert", contraires: false));

        [Fact]
        public void Bout_en_bout_garde_contraire_d_ajouter()
        {
            // Sonde d'Ismail : « Le contraire d'ajouter, c'est quoi ? » en maths, « oui » → relance du code avec élision.
            var garde = OuiSansReponseGarde.Depuis("oui", new string?[] { "Le contraire d'ajouter, c'est quoi ?" });
            Assert.NotNull(garde);
            Assert.Equal("« Oui », ce n'est pas encore une réponse pour « ajouter ». Quel est le contraire d'« ajouter » ?",
                garde!.Passer("Oui, le contraire d'ajouter, c'est enlever !") + garde.Terminer());
        }
    }
}
