using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #114 KO lot 14 v2 (contrôle d'Ismail, 30/11) : (1) dans « une phrase par balise », la cible est 1 ou 2 mots SANS
    /// ponctuation — un compliment, une consigne ou une phrase qui précède l'ordre n'est jamais le mot à dire ; « tú » est
    /// une liaison (« [ES]Repítela tú.[/ES] [ES]perro[/ES] ») ; (2) la relance réelle de Lucía avec un complément de manière
    /// (« Repítela otra vez, marcando bien la erre, como si vibrara. ») est jugée au son.
    /// </summary>
    public class Ko114Lot14V2Tests
    {
        // Message n° 2 d'Adam, tel qu'il est dans le fil (tiret cadratin, lignes vides) et dans le journal (sauts simples).
        private const string Message2Fil =
            "[ES]Adam, no estoy segura de lo que ha captado el micrófono entre \"pero\" y \"perro\" — es justo el sonido más difícil de esa palabra, la erre fuerte.[/ES]\n\nJe ne peux pas juger la différence à l'oreille là-dessus, donc on refait une fois, tranquillement :\n\n[ES]perro[/ES]\n\n[ES]Repítela otra vez, marcando bien la erre, como si vibrara.[/ES]";
        private const string Message2Journal =
            "[ES]Adam, no estoy segura de lo que ha captado el micrófono entre \"pero\" y \"perro\", es justo el sonido más difícil de esa palabra, la erre fuerte.[/ES]\nJe ne peux pas juger la différence à l'oreille là-dessus, donc on refait une fois, tranquillement :\n[ES]perro[/ES]\n[ES]Repítela otra vez, marcando bien la erre, como si vibrara.[/ES]";

        [Theory]
        [InlineData(Message2Fil)]
        [InlineData(Message2Journal)]
        public void Message_exact_n2_relance_avec_complement_de_maniere(string parole) =>
            Assert.Equal("perro", PrononciationEnLangue.CibleADire(parole, "es"));

        [Fact]
        public void Message_exact_n2_par_CibleDuFil() =>
            Assert.Equal("perro", PrononciationEnLangue.CibleDuFil(["[ES]perro[/ES] [ES]Ahora repítela tú, despacio.[/ES]", Message2Fil], "es"));

        [Theory]
        [InlineData("[ES]Escucha esta palabra.[/ES] [ES]Repítela tú.[/ES] [ES]perro[/ES]", "perro")]       // miroir : ordre AVANT le mot
        [InlineData("[ES]¡Muy bien![/ES] [ES]Ahora repítelo tú.[/ES] [ES]carro[/ES]", "carro")]
        [InlineData("[ES]¡Perfecto![/ES] [ES]Ahora repite tú.[/ES]\n[ES]la jirafa[/ES]", "la jirafa")]
        [InlineData("[ES]Vamos.[/ES] [ES]Pronuncia tú:[/ES] [ES]jirafa[/ES]", "jirafa")]
        [InlineData("[ES]Muy bien, Adam.[/ES]\n\n[ES]Repite tú, despacio.[/ES]\n\n[ES]perro[/ES]", "perro")]   // 🟡 6 d'Ismail (virgule après tú)
        [InlineData("[ES]Repite, tú, otra vez, despacio:[/ES] [ES]carro[/ES]", "carro")]
        [InlineData("[ES]Casi.[/ES] [ES]perro[/ES] [ES]Repítela otra vez, marcando bien la erre.[/ES]", "perro")]
        [InlineData("[ES]perro[/ES] [ES]Repítela, como si vibrara la lengua.[/ES]", "perro")]
        [InlineData("[ES]el perro[/ES] [ES]Repítelo, fijándote en la erre.[/ES]", "el perro")]
        [InlineData("[ES]Bien.[/ES] [ES]carro[/ES] [ES]Repítelo, haciendo vibrar la lengua.[/ES]", "carro")]
        public void Cible_juste(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Régression de 793f785 : la balise qui précède l'ordre était prise comme mot à dire (compliment, consigne, phrase).
        [Theory]
        [InlineData("[ES]¡Muy bien, Adam![/ES]\n[ES]Ahora repítelo tú.[/ES]")]
        [InlineData("[ES]No es «soy», es «estoy».[/ES]\n[ES]Repítelo.[/ES]")]
        [InlineData("[ES]Hoy vamos a trabajar los animales.[/ES]\n[ES]Repite conmigo.[/ES]")]
        [InlineData("[ES]Muy bien.[/ES] [ES]Repítelo otra vez.[/ES]")]
        [InlineData("[ES]Escucha la frase.[/ES] [ES]Ana tiene un perro grande.[/ES] [ES]Ahora repítela tú.[/ES]")]
        [InlineData("[ES]Mira la pizarra.[/ES]\n[ES]Repite tú.[/ES]")]
        [InlineData("[ES]Escucha el diálogo.[/ES]\n[ES]—Hola, ¿qué tal?[/ES]\n[ES]—Bien, gracias.[/ES]\n[ES]Ahora repítelo tú.[/ES]")]
        [InlineData("[ES]La respuesta es «está».[/ES]\n[ES]Pronúncialo tú.[/ES]")]
        [InlineData("Très bien ! [ES]¡Genial![/ES]\nMaintenant, répète.")]
        [InlineData("[ES]Gracias, Adam.[/ES]\nRépète-le à voix haute.")]
        public void Balise_avant_l_ordre_qui_n_est_pas_le_mot(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // Complément de manière : une suite qui change d'exercice (accents compris) reste refusée.
        [Theory]
        [InlineData("[ES]perro[/ES] [ES]Repítela, marcando bien la erre, y luego escríbela.[/ES]")]
        [InlineData("[ES]perro[/ES] [ES]Repítela tú, pronunciando bien la jota y tradúcela.[/ES]")]
        [InlineData("[ES]perro[/ES] [ES]Repítela, haciendo una frase con ella.[/ES]")]
        [InlineData("[ES]perro[/ES] [ES]Repítela, marcando la erre, y después úsala en una frase.[/ES]")]
        [InlineData("[ES]perro[/ES] [ES]Repítela, marcando bien la erre, y escríbela en plural.[/ES]")]
        [InlineData("[ES]perro[/ES] [ES]Repítela, como si respondieras a una pregunta.[/ES]")]
        public void Complement_qui_change_d_exercice(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // D7 (audit espagnol 2) : la liaison « después de mí » reste lue après l'alignement des lignes de Liaison.
        [Theory]
        [InlineData("Repite después de mí: [ES]Mi hermano tiene quince años.[/ES]", "Mi hermano tiene quince años")]
        [InlineData("[ES]Muy bien. Repite después de mí:[/ES] [ES]Mi hermano tiene quince años.[/ES]", "Mi hermano tiene quince años")]
        public void D7_despues_de_mi_toujours_lu(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));
    }
}
