using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #118 (audit espagnol 2, D8, retest lot 15) : phrase longue tapée avec 2 fautes d'accent → les ✗ sont posés, MAIS
    /// « [ES]Muy bien contado, me gusta tu fin de semana. Pero hay dos palabras… » : un compliment global en ouverture sur
    /// une phrase fausse. Garantie de sortie : <see cref="OuvertureSansComplimentGarde"/>.
    /// </summary>
    public class Signalement118D8Tests
    {
        private const string Agent = "agent-espagnol";

        // Message EXACT d'Adam (fil du lot 15).
        private const string MessageAdam =
            "Lo veo después. Te cuento mi fin de semana: El sabado fui al cine y vi una pelicula con mis amigos.";

        // Sortie EXACTE du modèle citée par Adam (le contenu du tableau est abrégé par Adam : « … »).
        private const string SortieAdam =
            "[ES]Adam, antes de seguir con tu fin de semana, mira tu frase.[/ES] [ARDOISE]El sabado fui al cine y vi una "
            + "pelicula con mis amigos.\n✗ « sabado » : il manque un accent écrit\n✗ « pelicula » : il manque un accent "
            + "écrit[/ARDOISE] [ES]Muy bien contado, me gusta tu fin de semana. Pero hay dos palabras con un acento que "
            + "falta… ¿Sabes dónde va el acento en cada una?[/ES]";

        private const string AttenduAdam =
            "[ES]Adam, antes de seguir con tu fin de semana, mira tu frase.[/ES] [ARDOISE]El sabado fui al cine y vi una "
            + "pelicula con mis amigos.\n✗ « sabado » : il manque un accent écrit\n✗ « pelicula » : il manque un accent "
            + "écrit[/ARDOISE] [ES]Me gusta tu fin de semana. Pero hay dos palabras con un acento que "
            + "falta… ¿Sabes dónde va el acento en cada una?[/ES]";

        private static (string Sortie, int Retraits) Passer(OuvertureSansComplimentGarde garde, string texte, int taille)
        {
            var sortie = "";
            for (var i = 0; i < texte.Length; i += taille)
                sortie += garde.Passer(texte.Substring(i, Math.Min(taille, texte.Length - i)));
            return (sortie + garde.Terminer(), garde.Retraits);
        }

        private static string Garder(string sortie, string message = MessageAdam, int taille = 7)
        {
            var garde = OuvertureSansComplimentGarde.Depuis(Agent, message, accueil: false);
            Assert.NotNull(garde);
            return Passer(garde!, sortie, taille).Sortie;
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(40)]
        [InlineData(5000)]
        public void Cas_exact_d_Adam_l_ouverture_Muy_bien_contado_part_le_compliment_cible_reste(int taille)
        {
            var garde = OuvertureSansComplimentGarde.Depuis(Agent, MessageAdam + "\n\n[ÉCRIT DE L'ÉLÈVE : …]", accueil: false);
            Assert.NotNull(garde);
            var (sortie, retraits) = Passer(garde!, SortieAdam, taille);
            Assert.Equal(AttenduAdam, sortie);
            Assert.Equal(1, retraits);
            Assert.DoesNotContain("Muy bien", sortie);
        }

        [Theory]
        [InlineData("[ES]¡Muy bien, Léa![/ES] [ES]Pero mira tu frase.[/ES]", "[ES]Pero mira tu frase.[/ES]")]
        [InlineData("¡Muy bien, Léa! La frase tiene buen sentido, pero mira: hay dos acentos.", "La frase tiene buen sentido, pero mira: hay dos acentos.")]
        [InlineData("[ES]¡Bien! ¡Bravo! Mira la palabra.[/ES]", "[ES]Mira la palabra.[/ES]")]
        [InlineData("[ES]¡Muy bien contado, me gusta tu fin de semana![/ES]", "[ES]¡Me gusta tu fin de semana![/ES]")]
        [InlineData("Très bien, regarde ta phrase au tableau.", "Regarde ta phrase au tableau.")]
        [InlineData("Bravo Adam ! Il reste deux accents.", "Bravo Adam ! Il reste deux accents.")] // prénom sans virgule : hors forme, gardé (défaut connu 🟡)
        [InlineData("Parfait ! Il reste deux accents.", "Il reste deux accents.")]
        [InlineData("[ES]Perfecto.[/ES] [ES]Ahora mira.[/ES]", "[ES]Ahora mira.[/ES]")]
        public void Ouvertures_de_compliment_retirees(string sortie, string attendu) =>
            Assert.Equal(attendu.Trim(), Garder(sortie).Trim());

        [Theory]
        // Compliment au milieu, question, « bien » suivi d'autre chose qu'une ponctuation : intacts.
        [InlineData("[ES]Tu idea está muy bien, pero mira dos palabras.[/ES]")]
        [InlineData("[ES]¿Muy bien? Mira otra vez.[/ES]")]
        [InlineData("[ES]Muy bien que preguntes. Mira la palabra.[/ES]")]
        [InlineData("Bien que ta phrase soit longue, il reste deux accents.")]
        [InlineData("[ES]Bienvenido, Adam.[/ES]")]
        [InlineData("[ES]Bien... mira tu frase.[/ES]")]
        // Blocs gardés : tableau, dictée, fiche.
        [InlineData("[ARDOISE]¡Muy bien! ✗ « sabado »[/ARDOISE]")]
        [InlineData("[DICTEE]Bien, dijo el niño. Muy bien.[/DICTEE]")]
        public void Hors_ouverture_ou_dans_un_bloc_garde_rien_ne_change(string sortie) =>
            Assert.Equal(sortie, Garder(sortie));

        [Theory]
        // Pas de faute tapée vue par le code, accueil, micro, autre matière : pas de garde.
        [InlineData(Agent, "El sábado fui al cine y vi una película con mis amigos.", false)]
        [InlineData(Agent, MessageAdam, true)]
        [InlineData(Agent, MessageAdam + "\n\n[DIT AU MICRO]", false)]
        [InlineData("agent-maths", MessageAdam, false)]
        [InlineData("agent-anglais", MessageAdam, false)]
        public void Garde_eteinte_sans_faute_tapee(string agent, string message, bool accueil) =>
            Assert.Null(OuvertureSansComplimentGarde.Depuis(agent, message, accueil));

        [Fact]
        public void Garde_allumee_sur_le_message_d_Adam() =>
            Assert.NotNull(OuvertureSansComplimentGarde.Depuis(Agent, MessageAdam, accueil: false));

        [Fact]
        public void Sans_compliment_la_sortie_est_identique_octet_pour_octet()
        {
            var sortie = "[ES]Adam, mira tu frase.[/ES] [ARDOISE]x\n✗ « sabado »[/ARDOISE] [ES]Hay dos palabras… ¿Sabes dónde?[/ES]";
            Assert.Equal(sortie, Garder(sortie, taille: 3));
        }
    }
}
