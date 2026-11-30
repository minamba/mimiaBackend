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
        public void Ouvertures_de_compliment_retirees(string sortie, string attendu)
        {
            foreach (var taille in new[] { 1, 7, 5000 }) // #118 v3 : même retrait quel que soit le découpage du flux
                Assert.Equal(attendu.Trim(), Garder(sortie, taille: taille).Trim());
        }

        // #118 v3 (🟠 d'Ismail) : réplique modèle SANS « gracias » : une balise de langue ouverte au milieu d'une phrase
        // n'est pas un début de phrase, et « après ? » se juge pareil en flux (1, 7) et d'un coup (5000).
        public static TheoryData<string, int> V3RepliqueModele()
        {
            var cas = new[]
            {
                "Pour répondre à [ES]¿Qué tal?[/ES], on dit [ES]Bien.[/ES]",
                "[ES]¿Qué tal? Muy bien.[/ES] À toi de répondre.",
                "[ES]¿Cómo estás? ¡Muy bien![/ES]",
                "[ES]Si te pregunto «¿Qué tal?», puedes decir: «Bien». ¿Qué tal? Bien. Ahora tú.[/ES]",
                "Pour dire « très bien », on dit [ES]¡Muy bien![/ES]",
                "[ES]—¿Qué tal estás? —Muy bien. —¡Genial![/ES]",
                "[ES]¿Lo ves? ¡Muy bien! Pero mira…[/ES]", // compliment après « ? » : gardé, de façon stable (🟡 accepté)
                "On dit [ES]Bien[/ES]. [ES]¿Qué tal?[/ES] [ES]Muy bien.[/ES]",
            };
            var data = new TheoryData<string, int>();
            foreach (var c in cas) foreach (var t in new[] { 1, 7, 5000 }) data.Add(c, t);
            return data;
        }

        [Theory]
        [MemberData(nameof(V3RepliqueModele))]
        public void V3_replique_modele_sans_gracias_intacte(string sortie, int taille)
        {
            var garde = OuvertureSansComplimentGarde.Depuis(Agent, "Hola Lucia, como estas?", accueil: false)!;
            var (rendu, retraits) = Passer(garde, sortie, taille);
            Assert.Equal(sortie, rendu);
            Assert.Equal(0, retraits);
        }

        [Theory]
        [InlineData("Très bien, regarde ta phrase. [ES]¡Muy bien! Mira tu frase.[/ES]", "Regarde ta phrase. [ES]Mira tu frase.[/ES]")]
        [InlineData("[ES]¡Perfecto![/ES] Regarde le tableau.", "Regarde le tableau.")]
        [InlineData("[ARDOISE]x ✗ « sabado »[/ARDOISE] [ES]¡Bravo! Mira.[/ES]", "[ARDOISE]x ✗ « sabado »[/ARDOISE] [ES]Mira.[/ES]")]
        [InlineData("[ES]Mira tu frase.[/ES] [ES]¡Muy bien! Pero falta un acento.[/ES]", "[ES]Mira tu frase.[/ES] [ES]Pero falta un acento.[/ES]")]
        public void V3_ouvertures_toujours_retirees_quel_que_soit_le_decoupage(string sortie, string attendu)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
                Assert.Equal(attendu.Trim(), Garder(sortie, taille: taille).Trim());
        }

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

        // #118 v2 (🟠 d'Ismail) : l'espagnol MODÈLE donné par la prof (réplique, salutation, texte d'écoute) reste intact,
        // en morceaux de 1, 7 et 5000 caractères.
        public static TheoryData<string, int> EspagnolModele()
        {
            var cas = new[]
            {
                "[ES]¡Hola! Bien, gracias, ¿y tú?[/ES]",
                "[ES]Si te preguntan «¿Qué tal?», respondes: Bien, gracias.[/ES]",
                "[ES]¿Cómo estás? Bien, gracias. Ahora mira tu frase.[/ES]",
                "[COMPREHENSION_ORALE][ES]¿Qué tal? Bien, gracias.[/ES][/COMPREHENSION_ORALE]",
                "[ES]Genial, la película. Pero mira la palabra.[/ES]",
                "[ES]Muy bien, gracias. ¿Y tú?[/ES]",
                "[ES]¿Qué tal? —Bien.[/ES]",
                "[ES]Bien, ¿y usted?[/ES]",
                "[ES]Él dice «Bien.» y se va.[/ES]",
                "[CONTROLE_NOTIONS]¡Muy bien! Bien.[/CONTROLE_NOTIONS]",
                "[EVALUATION]Bravo. Muy bien.[/EVALUATION]",
                "[RELECTURE]¡Perfecto! Bien.[/RELECTURE]",
            };
            var data = new TheoryData<string, int>();
            foreach (var c in cas) foreach (var t in new[] { 1, 7, 5000 }) data.Add(c, t);
            return data;
        }

        [Theory]
        [MemberData(nameof(EspagnolModele))]
        public void V2_espagnol_modele_et_blocs_techniques_intacts(string sortie, int taille)
        {
            var garde = OuvertureSansComplimentGarde.Depuis(Agent, MessageAdam, accueil: false)!;
            var (rendu, retraits) = Passer(garde, sortie, taille);
            Assert.Equal(sortie, rendu);
            Assert.Equal(0, retraits);
        }

        [Theory]
        // Toujours retirés en v2 : adjectifs suivis de « ! » ou de « , » + prénom ; compliment avant un bloc technique ou
        // après une balise seule ; le compliment hors bloc à côté d'un bloc technique.
        [InlineData("[ES]¡Genial! Mira la palabra.[/ES]", "[ES]Mira la palabra.[/ES]")]
        [InlineData("[ES]Genial, Adam. Mira la palabra.[/ES]", "[ES]Mira la palabra.[/ES]")]
        [InlineData("[ES]¡Fantástico! Pero mira.[/ES]", "[ES]Pero mira.[/ES]")]
        [InlineData("[TABLEAU_EFFACE]\n\n[ES]¡Muy bien! Mira tu frase.[/ES]", "[TABLEAU_EFFACE]\n\n[ES]Mira tu frase.[/ES]")]
        [InlineData("[ES]¡Muy bien! Escucha.[/ES] [COMPREHENSION_ORALE]Bien, gracias.[/COMPREHENSION_ORALE]", "[ES]Escucha.[/ES] [COMPREHENSION_ORALE]Bien, gracias.[/COMPREHENSION_ORALE]")]
        [InlineData("[ES]¡Hola, Adam! Muy bien, mira tu frase.[/ES]", "[ES]¡Hola, Adam! Mira tu frase.[/ES]")]
        public void V2_ouvertures_toujours_retirees(string sortie, string attendu)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
                Assert.Equal(attendu.Trim(), Garder(sortie, taille: taille).Trim());
        }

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
