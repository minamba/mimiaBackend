using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #114 KO lot 15 (4e réouverture, 5e) — CAUSE PROFONDE : la demande de redire était reconnue FORMULE PAR FORMULE.
    /// <see cref="PrononciationEnLangue.CibleADire"/> reconnaît désormais la STRUCTURE (modèle [ES] + verbe de répétition qui
    /// ouvre la phrase d'avant ou d'après). + #119 : « Répète after moi » corrigé en sortie (<see cref="ConsigneSansAnglaisGarde"/>).
    /// </summary>
    public class Ko114Lot15Tests
    {
        // Les deux messages EXACTS d'Adam (retest lot 15, élève 31, 5e).
        [Theory]
        [InlineData("D'accord, on fait de la répétition orale ! Je te dirai une phrase, tu répètes.\n\nRépète after moi : [ES]Mi madre está cansada.[/ES]", "Mi madre está cansada")]
        [InlineData("Vamos a escuchar otra frase. [ES]Mi padre habla español y francés.[/ES]\n\nRepite, por favor.", "Mi padre habla español y francés")]
        public void Messages_exacts_d_Adam(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Même famille : ordre avant / après le modèle, FR / ES / EN, dans la même balise ou non.
        [Theory]
        [InlineData("Répète après moi doucement : [ES]Tengo doce años.[/ES]", "Tengo doce años")]
        [InlineData("Allez, répète bien fort : [ES]el perro[/ES]", "el perro")]
        [InlineData("Escucha bien. [ES]Vivo en París.[/ES] [ES]¡Repite conmigo![/ES]", "Vivo en París")]
        [InlineData("Prononce bien le r : [ES]carro[/ES]", "carro")]
        [InlineData("Vale, Adam, repite: [ES]Hace calor hoy.[/ES]", "Hace calor hoy")]
        [InlineData("Écoute bien : [ES]Mi hermano es alto.[/ES]\n\nRépète-la, s'il te plaît !", "Mi hermano es alto")]
        [InlineData("Voici la phrase : [ES]Tengo un gato negro.[/ES]\nRepeat it, please!", "Tengo un gato negro")]
        [InlineData("Escucha. [ES]la casa roja[/ES]. Répète-la doucement.", "la casa roja")]
        [InlineData("Otra frase: [ES]Me gusta el chocolate.[/ES]\n\n[ES]Repítela en voz alta, por favor.[/ES]", "Me gusta el chocolate")]
        public void Meme_famille(string parole, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));

        // Pas des demandes de redire : transformation, production, question, autre personne, liste, choix, parole du prof.
        [Theory]
        [InlineData("Je te dirai une phrase, tu répètes : [ES]hola[/ES] et moi je la corrige ?")]
        [InlineData("Répète la phrase au pluriel : [ES]El gato come.[/ES]")]
        [InlineData("[ES]Mi madre está cansada.[/ES]\n\nRépète-la puis traduis-la.")]
        [InlineData("[ES]Mi padre habla español.[/ES]\n\nRepite, ¿qué significa?")]
        [InlineData("[ES]Yo como pan.[/ES]\n\nRepítela en pasado.")]
        [InlineData("Répète en remplaçant le sujet par nosotros : [ES]Yo como pan.[/ES]")]
        [InlineData("Tu répètes souvent [ES]pero[/ES] au lieu de [ES]perro[/ES].")]
        [InlineData("[ES]Tengo doce años.[/ES]\n\nRépète avec ton âge à toi.")]
        [InlineData("Répète après moi la question : [ES]¿Cómo te llamas?[/ES]")]
        [InlineData("[ES]El perro es grande.[/ES]\n\nRépète-la, puis écris-la dans ton cahier.")]
        [InlineData("Voici un exemple : [ES]Tengo doce años.[/ES] À toi de dire ton âge.")]
        [InlineData("Répète la consigne : [ES]Escribe tres frases sobre tu familia.[/ES]")]
        [InlineData("[ES]Mi madre está cansada.[/ES]\n\nRépète-la mais au négatif.")]
        [InlineData("Répète les mots de vocabulaire de la leçon : [ES]casa[/ES], [ES]perro[/ES], [ES]gato[/ES].")]
        [InlineData("[ES]Hablo español.[/ES]\n\nRepítela cambiando el verbo.")]
        [InlineData("[ES]¡Muy bien, Adam![/ES]\n\nRepite, por favor.")]
        [InlineData("Super ! [ES]Gracias por tu respuesta.[/ES] Répète-la maintenant.")]
        [InlineData("Écoute : [ES]perro[/ES], [ES]carro[/ES]. Repítelas tú.")]
        [InlineData("Écoute : [ES]Yo como pan.[/ES]\n\nRepítela haciendo una pregunta.")]
        [InlineData("[ES]perro[/ES] [ES]Repítela y tradúcela al francés.[/ES]")]
        [InlineData("[ES]Repite la palabra correcta:[/ES] [ES]soy[/ES] o [ES]estoy[/ES]")]
        [InlineData("[ES]Muy bien.[/ES] [ES]Repítelo otra vez.[/ES]")]
        [InlineData("[ES]Gracias, Adam.[/ES]\nRépète-le à voix haute.")]
        public void Pas_une_demande_de_redire(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        // #119 : la consigne française ne garde pas « after », même coupée entre deux morceaux du flux.
        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(7)]
        [InlineData(5000)]
        public void After_moi_devient_apres_moi(int taille)
        {
            const string brut = "D'accord, on fait de la répétition orale ! Je te dirai une phrase, tu répètes.\n\nRépète after moi : [ES]Mi madre está cansada.[/ES]";
            var garde = ConsigneSansAnglaisGarde.Depuis("agent-espagnol")!;
            var sortie = "";
            for (var i = 0; i < brut.Length; i += taille) sortie += garde.Passer(brut.Substring(i, Math.Min(taille, brut.Length - i)));
            sortie += garde.Terminer();
            Assert.Equal(brut.Replace("after moi", "après moi"), sortie);
            Assert.Equal(1, garde.Remplacements);
        }

        [Fact]
        public void Repete_after_me_aussi_mais_pas_le_cours_d_anglais()
        {
            Assert.Equal("Répétez après moi : [ES]hola[/ES]", ConsigneSansAnglaisGarde.Depuis("agent-espagnol")!.Corriger("Répétez after me : [ES]hola[/ES]"));
            Assert.Equal("[ES]Rafael[/ES] es mi amigo, viene after school.", ConsigneSansAnglaisGarde.Depuis("agent-espagnol")!.Corriger("[ES]Rafael[/ES] es mi amigo, viene after school."));
            Assert.Null(ConsigneSansAnglaisGarde.Depuis("agent-anglais"));
            Assert.Null(ConsigneSansAnglaisGarde.Depuis("agent-maths"));
        }
    }
}
