using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #114 5e v2 (4 points orange d'Ismail sur ParStructure) : lien = sac de mots NEUTRES (liste fermée), annonce APRÈS sans
    /// compliment ni « ta phrase / tu as dit », pluriel et listes refusés. Sondes d'Ismail (revues/ko-114-lot15/ismail/sondes*.txt) :
    /// attendu = colonne proto_ismail, sauf L3 → null, R1/R2 → cible.
    /// </summary>
    public class Ko114Lot15V2Tests
    {
        [Theory]
        [InlineData("A1-fil", "[ARDOISE]\nHablo un poco espanol y frances.\n✗ « espanol » : il manque un signe sur une lettre\n[/ARDOISE]\n\nD'accord, on fait de la répétition orale ! Je te dirai une phrase, tu répètes.\n\nRépète after moi : [ES]Mi madre está cansada.[/ES]", null, "Mi madre está cansada")]
        [InlineData("A1-apres-garde", "[ARDOISE]\nHablo un poco espanol y frances.\n[/ARDOISE]\n\nD'accord, on fait de la répétition orale ! Je te dirai une phrase, tu répètes.\n\nRépète après moi : [ES]Mi madre está cansada.[/ES]", null, "Mi madre está cansada")]
        [InlineData("A2-fil", "Vamos a escuchar otra frase. [ES]Mi padre habla español y francés.[/ES]\n\nRepite, por favor.", null, "Mi padre habla español y francés")]
        [InlineData("A2-sans-annonce", "[ES]Mi padre habla español y francés.[/ES]\n\nRepite, por favor.", null, null)]
        [InlineData("A2-annonce-fr-phrase-avant", "Tu as bien écrit español, bravo !\n\n[ES]Mi padre habla español y francés.[/ES]\n\nRepite, por favor.", null, null)]
        [InlineData("A3-fil-relance", "C'est bien dit, Adam, bravo !\n\n\n\nPour l'instant, on continue la répétition orale qu'on avait commencée. Écoute bien :\n\n[ES]Mi padre habla español y francés.[/ES]\n\nRépète après moi, Adam.", null, "Mi padre habla español y francés")]
        [InlineData("A4-fil-question", "Mais ce n'est pas tout à fait la phrase.\n\nÉcoute à nouveau : [ES]Mi padre habla español y francés.[/ES]\n\nTu peux essayer de répéter cette phrase exactement, mot pour mot ?", null, null)]
        [InlineData("A5-fil-essaie", "Écoute encore une fois, tranquillement : [ES]Mi padre habla español y francés.[/ES]\n\nEssaie de répéter cette phrase-là, mot pour mot, en commençant par \"Mi padre\".", null, null)]
        [InlineData("P1", "Écoute bien : [ES]Mi hermano es alto.[/ES]\n\nRépète-la !", null, "Mi hermano es alto")]
        [InlineData("P2", "[ES]Mi hermano es alto.[/ES]\n\nRepite, por favor.", null, null)]
        [InlineData("P3", "Escucha esta frase: [ES]Hace frío hoy.[/ES] Ahora, repítela tú, por favor.", null, "Hace frío hoy")]
        [InlineData("P4", "Répète bien après moi, Adam : [ES]Tengo doce años.[/ES]", null, "Tengo doce años")]
        [InlineData("P5", "Allez, on continue. Répète après moi : [ES]Me gusta la pizza.[/ES]", null, "Me gusta la pizza")]
        [InlineData("P6", "Répète after me : [ES]Buenos días.[/ES]", null, "Buenos días")]
        [InlineData("F1", "Répète avec ton prénom : [ES]Me llamo Lucía.[/ES]", null, null)]
        [InlineData("F2", "Écoute : [ES]Tengo doce años.[/ES]\n\nRépète avec ton âge.", null, null)]
        [InlineData("F3", "Repite con tu nombre: [ES]Me llamo Lucía.[/ES]", null, null)]
        [InlineData("F4", "Répète, mais avec « nosotros » : [ES]Yo hablo español.[/ES]", null, null)]
        [InlineData("F5", "Écoute la phrase : [ES]Yo hablo español.[/ES]\n\nRépète-la avec ella.", null, null)]
        [InlineData("F6", "Redis-moi ton âge comme ça : [ES]Tengo doce años.[/ES]", null, null)]
        [InlineData("F7", "Répète pour toi : [ES]Me gusta el fútbol.[/ES]", null, null)]
        [InlineData("F8", "Écoute : [ES]Mi madre está cansada.[/ES]\n\nRépète en parlant de ton père.", null, null)]
        [InlineData("F9", "Répète à la forme nosotros : [ES]Yo como pan.[/ES]", null, null)]
        [InlineData("F10", "Voici la phrase : [ES]Yo tengo un perro.[/ES]\n\nRépète-la avec tu.", null, null)]
        [InlineData("F11", "Répète, mais pour ta sœur : [ES]Mi hermano es alto.[/ES]", null, null)]
        [InlineData("F12", "Répète en mettant ton prénom : [ES]Me llamo Lucía.[/ES]", null, null)]
        [InlineData("C1", "Très bonne prononciation ! [ES]¡Perfecto![/ES]\n\nRépète-le encore une fois.", null, null)]
        [InlineData("C2", "Bonne prononciation, Adam ! [ES]¡Muy bien dicho![/ES] Répète-la encore pour t'entraîner.", null, null)]
        [InlineData("C3", "Écoute ce que tu as dit : [ES]Mi madre esta cansado.[/ES]\n\nRépète-la correctement.", null, null)]
        [InlineData("C4", "La phrase était [ES]Mi madre está cansada.[/ES]\n\nRepite, por favor.", null, "Mi madre está cansada")]
        [InlineData("C5", "Le mot du jour : [ES]¡Hola![/ES] Repite conmigo.", null, "Hola")]
        [InlineData("C6", "[ES]¡Muy bien![/ES] [ES]Repite, por favor.[/ES]", null, null)]
        [InlineData("C7", "Tu as dit [ES]Mi madre está cansado[/ES]. Répète-la.", null, "Mi madre está cansado")]
        [InlineData("C8", "Écoute ta phrase : [ES]Yo soy cansado.[/ES] Répète-la en corrigeant.", null, null)]
        [InlineData("C9", "Écoute ta phrase : [ES]Yo soy cansado.[/ES] Répète-la sans l'erreur.", null, null)]
        [InlineData("S1", "[ES]Hoy vamos a trabajar los verbos.[/ES]\n\nRepite, por favor.", null, null)]
        [InlineData("S2", "[ES]Mi madre está cansada.[/ES] Repite.", null, "Mi madre está cansada")]
        [InlineData("S3", "[ES]Mi madre está cansada.[/ES]\n\nRépète-la.", null, "Mi madre está cansada")]
        [InlineData("Q1", "Repite: [ES]¿Cómo te llamas?[/ES]", null, null)]
        [InlineData("Q2", "Par exemple : [ES]Tengo un perro negro.[/ES] Répète avec ton animal.", null, null)]
        [InlineData("Q3", "Voici un exemple de phrase : [ES]Yo vivo en París.[/ES]\n\nRépète-la en changeant la ville.", null, null)]
        [InlineData("Q4", "Voici un exemple de phrase : [ES]Yo vivo en París.[/ES]\n\nRépète-la avec ta ville.", null, null)]
        [InlineData("Q5", "Répète la réponse : [ES]Me llamo Adam[/ES]", null, null)]
        [InlineData("Q6", "Répète en entier : [ES]Yo ___ español.[/ES]", null, null)]
        [InlineData("Q7", "Répète la phrase avec le bon verbe : [ES]Mi madre es cansada.[/ES]", null, null)]
        [InlineData("Q8", "Répète la phrase avec l'article : [ES]perro[/ES]", null, null)]
        [InlineData("Q9", "Repite añadiendo un adjetivo: [ES]Tengo un gato.[/ES]", null, null)]
        [InlineData("Q10", "Repite la frase con otro sujeto: [ES]Yo como pan.[/ES]", null, null)]
        [InlineData("R1", "Écoute bien le r : [ES]perro[/ES]\n\nRépète en roulant le r.", null, "perro")]
        [InlineData("R2", "Répète en marcando la erre : [ES]carro[/ES]", null, "carro")]
        [InlineData("R3", "Prononce bien la jota : [ES]Juan[/ES]", null, "Juan")]
        [InlineData("R4", "Repite despacio, Adam: [ES]Mi padre es alto.[/ES]", null, "Mi padre es alto")]
        [InlineData("L1", "Répète après moi : [ES]uno[/ES], [ES]dos[/ES], [ES]tres[/ES].", null, "uno")]
        [InlineData("L2", "Répète : [ES]rojo[/ES], [ES]verde[/ES]", null, "rojo")]
        [InlineData("L3", "Écoute les couleurs : [ES]rojo[/ES], [ES]verde[/ES], [ES]azul[/ES]. Répète-les.", null, null)]
        [InlineData("L4", "Répète les jours : [ES]lunes[/ES] [ES]martes[/ES]", null, null)]
        public void Sondes_d_Ismail(string cas, string parole, string? avant, string? attendu)
        {
            _ = cas;
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es", avant));
        }

        // Contre-cas inventÃ©s de chaque cÃ´tÃ© (rÃ¨gle : au moins 4).
        [Theory]
        [InlineData("Écoute bien : [ES]Hola, buenos días.[/ES] Répète-la encore une fois, Adam !", "Hola buenos días")]
        [InlineData("Repite otra vez, por favor: [ES]el perro[/ES]", "el perro")]
        [InlineData("Répète bien la jota, doucement : [ES]Juan[/ES]", "Juan")]
        [InlineData("Écoute : [ES]Buenas noches.[/ES]\n\nRépète-le lentement.", "Buenas noches")]
        [InlineData("Répète avec ta voix de robot : [ES]Hola.[/ES]", null)]
        [InlineData("Écoute : [ES]la casa[/ES]. Répète en ajoutant un adjectif.", null)]
        [InlineData("Écoute : [ES]uno[/ES] y [ES]dos[/ES]. Répète-les.", null)]
        [InlineData("Tu as dit : [ES]Yo soy cansado.[/ES] Répète-la sans l'erreur.", null)]
        [InlineData("Écoute les jours : [ES]lunes[/ES] [ES]martes[/ES] [ES]miércoles[/ES]. Répète, s'il te plaît.", null)]
        public void Contre_cas(string parole, string? attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, "es"));
    }
}
