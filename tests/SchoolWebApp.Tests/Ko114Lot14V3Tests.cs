using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #114 KO lot 14 v3 (recontrôle d'Ismail, 30/11) : une balise AJOUTÉE après l'ordre ne devient pas la cible quand le
    /// mot seul est juste AVANT ce même ordre (« [ES]perro[/ES] [ES]Repítela tú.[/ES] [ES]Te escucho.[/ES] » → perro).
    /// Sinon la demande la plus tardive l'emporte (« …Ahora repite: [ES]gato[/ES] » → gato).
    /// </summary>
    public class Ko114Lot14V3Tests
    {
        // Les 8 sondes fautives d'Ismail (v2s.txt V1–V7, V10) : la balise après l'ordre était prise.
        [Theory]
        [InlineData("[ES]Escucha.[/ES] [ES]perro[/ES] [ES]Ahora repítela tú.[/ES] [ES]Luego, escríbela.[/ES]", "perro")]
        [InlineData("[ES]Escucha.[/ES] [ES]perro[/ES] [ES]Ahora repítela tú.[/ES]\n[ES]Después la usamos en una frase.[/ES]", "perro")]
        [InlineData("[ES]perro[/ES]\n[ES]Repítela tú.[/ES]\n[ES]¡Muy bien![/ES]", "perro")]
        [InlineData("[ES]Escucha esta palabra.[/ES]\n[ES]perro[/ES]\n[ES]Repítela tú, despacio.[/ES]\n[ES]Te escucho.[/ES]", "perro")]
        [InlineData("[ES]perro[/ES] [ES]Repítela tú.[/ES] [ES]Vamos a ver.[/ES]", "perro")]
        [InlineData("[ES]perro[/ES] [ES]Repítela otra vez.[/ES] [ES]Venga.[/ES]", "perro")]
        [InlineData("[ES]Escucha.[/ES] [ES]carro[/ES] [ES]Repítelo despacio.[/ES] [ES]Fíjate en la erre.[/ES]", "carro")]
        [InlineData("[ES]perro[/ES] [ES]Repítela tú.[/ES] [ES]Cuando acabes, dime qué significa.[/ES]", "perro")]
        public void Balise_apres_l_ordre_n_est_pas_la_cible(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Cas à garder : Y8 (l'ordre est explicite, la question après n'est pas le mot), W2 (le « : » annonce la balise
        // suivante), W1 (la demande la plus tardive l'emporte).
        [Theory]
        [InlineData("[ES]perro[/ES]\n[ES]Repítelo.[/ES]\n[ES]¿Qué significa?[/ES]", "perro")]
        [InlineData("[ES]perro[/ES] [ES]Repite después de mí:[/ES] [ES]el perro[/ES]", "el perro")]
        [InlineData("[ES]perro[/ES] [ES]Repítela tú.[/ES]\nMuy bien. Ahora repite: [ES]gato[/ES]", "gato")]
        public void Cas_a_garder(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));
    }
}
