using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #114 KO partiel au retest du lot 14 (Adam, 30/11, 3e, élève de test) : Lucía donne la consigne EN ESPAGNOL, une phrase
    /// par balise : « [ES]…Escucha esta palabra.[/ES] ↵ [ES]perro[/ES] ↵ [ES]Ahora repítela tú, despacio.[/ES] ». L'ordre
    /// est dans une AUTRE balise que le mot (avant ou après) : aucune des formes de la v3 ne le voyait → sonJuste null, 0/2.
    /// </summary>
    public class Ko114Lot14Tests
    {
        private const string MessageExact =
            "[ES]¡Muy bien, Adam! Vamos a practicar la pronunciación. Escucha esta palabra.[/ES]\n[ES]perro[/ES]\n[ES]Ahora repítela tú, despacio.[/ES]";

        [Fact]
        public void Message_exact_du_retest_3e() =>
            Assert.Equal("perro", PrononciationEnLangue.CibleADire(MessageExact, "es"));

        [Fact]
        public void Message_exact_par_CibleDuFil_chemin_du_relais() =>
            Assert.Equal("perro", PrononciationEnLangue.CibleDuFil(["Hola, Adam. ¿Qué prefieres practicar hoy?", MessageExact], "es"));

        // Mot seul dans sa balise, ordre dans une balise séparée (après ou avant), consigne en espagnol ou en français.
        [Theory]
        [InlineData("[ES]No estoy segura de lo que ha captado el micrófono.[/ES] [ES]perro[/ES] [ES]Repítela otra vez, despacio.[/ES]", "perro")]
        [InlineData("[ES]Escucha.[/ES] [ES]carro[/ES] [ES]Repítelo tú.[/ES]", "carro")]
        [InlineData("[ES]Muy bien.[/ES]\n[ES]el perro[/ES]\n[ES]Ahora, repítelo conmigo.[/ES]", "el perro")]
        [InlineData("[ES]Vale.[/ES] [ES]jirafa[/ES] [ES]¡Pronúnciala tú![/ES]", "jirafa")]
        [InlineData("[ES]Repite esta palabra:[/ES] [ES]perro[/ES]", "perro")]
        [InlineData("[ES]Escucha y repite conmigo.[/ES]\n[ES]carro[/ES]", "carro")]
        [InlineData("Écoute ce mot : [ES]perro[/ES]\nMaintenant, répète-le doucement.", "perro")]
        [InlineData("Écoute bien : [ES]perro[/ES] [ES]Ahora repítela tú.[/ES]", "perro")]
        [InlineData("[ES]Escucha esta palabra.[/ES]\n[ES]perro[/ES]\n[ES]¡Ahora tú![/ES]", "perro")]
        [InlineData("[ES]Escucha bien.[/ES] [ES]carro[/ES] [ES]¡Te toca![/ES]", "carro")]
        public void Ordre_dans_une_balise_separee(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Consignes de production ou d'exercice avec la même mise en page : jamais une prononciation (contre-cas inventés).
        [Theory]
        [InlineData("[ES]Escucha esta frase.[/ES] [ES]Me gusta el fútbol.[/ES] [ES]Ahora tú.[/ES]")]               // modèle à imiter
        [InlineData("[ES]Escucha:[/ES] [ES]Tengo doce años.[/ES] [ES]Ahora tú, preséntate.[/ES]")]                // présentation
        [InlineData("[ES]perro[/ES] [ES]Ahora úsala en una frase.[/ES]")]                                          // phrase à inventer
        [InlineData("[ES]perro[/ES] [ES]Repítela y tradúcela al francés.[/ES]")]                                   // traduction
        [InlineData("[ES]perro[/ES] [ES]Ahora ponlo en plural.[/ES]")]                                             // transformation
        [InlineData("[ES]Escucha esta palabra.[/ES] [ES]perro[/ES]")]                                              // écoute sans ordre
        [InlineData("[ES]¿Cómo te llamas?[/ES] [ES]Ahora repítelo tú.[/ES]")]                                      // une question
        [InlineData("[ES]Repite el pretérito:[/ES] [ES]yo como[/ES]")]                                             // consigne d'exercice
        [InlineData("[ES]Repite la palabra correcta:[/ES] [ES]soy[/ES] o [ES]estoy[/ES]")]                         // un choix
        [InlineData("Tu répètes souvent [ES]perro[/ES]. [ES]Ahora escribe la frase.[/ES]")]                        // écrire
        [InlineData("[ES]Lee la palabra.[/ES] [ES]perro[/ES] [ES]Ahora tú, escríbela.[/ES]")]                      // « ahora tú » + écrire
        [InlineData("[ES]Tu respuesta:[/ES] [ES]perro[/ES] [ES]¡Te toca![/ES]")]                                   // aucune écoute avant
        public void Meme_mise_en_page_pas_une_prononciation(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));
    }
}
