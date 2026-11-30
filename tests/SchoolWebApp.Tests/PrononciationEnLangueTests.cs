using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Min's, le 30/11/2026 : la prononciation d'un mot en langue étrangère se juge AU SON (« Bonne / Mauvaise prononciation »
    /// et le bruit du jeu), jamais sur la transcription écrite. Cas d'Adam : « Me llamo », « Tengo doce años », « el coche ».
    /// Aucun appel au vrai modèle : les réponses de l'oreille et des références sont simulées (JSON comme celui du fournisseur).
    /// </summary>
    public class PrononciationEnLangueTests
    {
        private const int Seconde = 24000 * 2;

        // ---------------------------------------------------------------- quand juger : la demande du professeur

        [Theory]
        [InlineData("¡Muy bien! Maintenant répète après moi : [ES]Me llamo[/ES]", "es", "Me llamo")]
        [InlineData("On continue. Dis : [ES]Tengo doce años.[/ES]", "es", "Tengo doce años")]
        [InlineData("[ES]El coche[/ES], c'est la voiture. À toi !", "es", "El coche")]
        [InlineData("Escucha bien. Repite: [ES]el coche[/ES]", "es", "el coche")]
        [InlineData("Tu peux prononcer « el coche » ?", "es", "el coche")]
        [InlineData("Écris-le au tableau puis lis : [ARDOISE]Me llamo[/ARDOISE] Répète-le !", "es", "Me llamo")]
        [InlineData("Sprich nach: [DE]Guten Morgen[/DE]", "de", "Guten Morgen")]
        [InlineData("Ripeti: [IT]la macchina[/IT]", "it", "la macchina")]
        [InlineData("Now say: [EN]I am twelve[/EN]", "en", "I am twelve")]
        public void Demande_de_dire_une_courte_phrase(string parole, string langue, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.CibleADire(parole, langue));

        [Theory]
        [InlineData("Comment dit-on la voiture en espagnol ?")]                        // une traduction
        [InlineData("Dis-le en espagnol : la voiture.")]                                // une traduction
        [InlineData("Dis-moi comment tu t'appelles, en une phrase.")]                   // une réponse libre
        [InlineData("[ES]Me llamo Ana[/ES] : ça veut dire quoi ?")]                     // une question de sens
        [InlineData("Réponds à ma question : [ES]¿Cuántos años tienes?[/ES]")]          // aucun ordre de dire
        [InlineData("Répète : [ES]Me llamo Ana y tengo doce años y vivo en Madrid[/ES]")] // trop long pour une « courte phrase »
        [InlineData("Qu'as-tu entendu ? Répète ce que tu as compris.")]                // l'écoute, pas la prononciation
        [InlineData("Très bien ! On passe au verbe ser.")]
        public void Pas_une_demande_de_prononciation(string parole) =>
            Assert.Null(PrononciationEnLangue.CibleADire(parole, "es"));

        [Fact]
        public void La_balise_d_une_autre_langue_ne_compte_pas() =>
            Assert.Null(PrononciationEnLangue.CibleADire("Sprich nach: [DE]Guten Morgen[/DE]", "es"));

        [Theory]
        [InlineData("es", "es")]
        [InlineData("EN", "en")]
        [InlineData("de", "de")]
        [InlineData("it", "it")]
        [InlineData("zh", null)] // jamais mesuré
        [InlineData("ar", null)]
        [InlineData("fr", null)]
        [InlineData(null, null)]
        public void Langues_concernees(string? code, string? attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.LangueDuCours(code));

        [Theory]
        [InlineData(2, "Tengo doce años", true)]
        [InlineData(1, "el coche", true)]
        [InlineData(10, "Tengo doce años", false)] // trop long : le son n'est pas gardé
        [InlineData(2, "Me llamo Ana y tengo doce años y vivo en Madrid con mi familia", false)]
        public void Tour_court(int secondes, string texte, bool attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.TourCourt(secondes * Seconde, texte));

        // ---------------------------------------------------------------- le jugement au son (réponses simulées)

        private static VerdictSon Juger(string cible, string langue, string references, string entendu) =>
            PrononciationEnLangue.Juger(
                $"{{\"ipa\":\"{entendu}\"}}", cible,
                PrononciationEnLangue.LireReferences($"{{\"ipa\":[{references}]}}", langue), langue);

        private const string MeLlamo = "\"me ˈʝamo\",\"me ˈʎamo\",\"me ˈʃamo\"";
        private const string TengoDoce = "\"ˈteŋɡo ˈdoθe ˈaɲos\",\"ˈteŋɡo ˈdose ˈaɲos\"";
        private const string ElCoche = "\"el ˈkotʃe\"";

        [Theory]
        [InlineData("meˈʝamo", true)]      // dit juste, collé
        [InlineData("me ʎaːmo", true)]     // longueur, variante
        [InlineData("mi ʝamo", true)]      // un son d'écart sur 6 : toléré
        [InlineData("me lamo", true)]      // « ll » à la française : un son d'écart, toléré (🟡 choix indulgent)
        [InlineData("le tʃamo", false)]    // deux sons d'écart
        [InlineData("me ʝamoɾa", false)]   // autre chose
        [InlineData("", false)]            // rien de clair
        public void Me_llamo(string entendu, bool juste) =>
            Assert.Equal(juste, Juger("Me llamo", "es", MeLlamo, entendu).Juste);

        [Theory]
        [InlineData("ˈteŋɡo ˈdoθe ˈaɲos", true)] // Espagne
        [InlineData("tenɡo dose aɲos", true)]    // Amérique latine
        [InlineData("tengo dose anos", true)]    // « ñ » dit « n » : un son sur 13, toléré
        [InlineData("tango dos anos", false)]    // trois sons d'écart
        [InlineData("teŋɡo doθe", false)]        // la moitié de la phrase
        public void Tengo_doce_anos(string entendu, bool juste) =>
            Assert.Equal(juste, Juger("Tengo doce años", "es", TengoDoce, entendu).Juste);

        [Theory]
        [InlineData("el ˈkotʃe", true)]
        [InlineData("ɛl kɔtʃe", true)]   // ouverture des voyelles
        [InlineData("el koʃe", true)]    // un son d'écart sur 6
        [InlineData("el koʃɔ̃", false)]   // « el cochon »
        [InlineData("la kotʃe", false)]  // « la coche » : deux sons d'écart
        public void El_coche(string entendu, bool juste) =>
            Assert.Equal(juste, Juger("el coche", "es", ElCoche, entendu).Juste);

        [Fact]
        public void Le_refus_garde_ce_que_l_oreille_a_entendu_pour_le_professeur()
        {
            var verdict = Juger("el coche", "es", ElCoche, "la kotʃe");
            Assert.False(verdict.Juste);
            Assert.Equal("/lakoCe/", verdict.Entendu);
        }

        [Fact]
        public void Reponse_illisible_vaut_refus_sans_entendu()
        {
            var verdict = PrononciationEnLangue.Juger("je ne sais pas", "el coche",
                PrononciationEnLangue.LireReferences("{\"ipa\":[\"el kotʃe\"]}", "es"), "es");
            Assert.False(verdict.Juste);
            Assert.Equal(string.Empty, verdict.Entendu);
        }

        [Theory]
        [InlineData("ˈɡatto", "it", "gato")]        // consonnes doubles
        [InlineData("ˈβaso", "es", "baso")]         // allophone
        [InlineData("ˈθjelo", "es", "sjelo")]       // seseo
        [InlineData("ɪç", "de", "ix")]              // ich / ach
        [InlineData("ˈaɲo", "es", "aɲo")]           // le « ñ » reste
        public void Normalisation(string ipa, string langue, string attendu) =>
            Assert.Equal(attendu, PrononciationEnLangue.Normaliser(ipa, langue));

        [Fact]
        public void Anglais_normalise_comme_au_primaire() =>
            Assert.Equal(RegleVerificationSon.NormaliserIpaAnglaise("aɪ æm ˈtwɛlv"), PrononciationEnLangue.Normaliser("aɪ æm ˈtwɛlv", "en"));

        // ---------------------------------------------------------------- ce que voient l'élève et le professeur

        [Fact]
        public void Texte_de_l_eleve_sans_transcription()
        {
            Assert.Equal("J'ai prononcé « Me llamo ».", PrononciationEnLangue.TexteDeLEleve(new VerdictSon("Me llamo", "", true)));
            Assert.Equal("J'ai essayé de prononcer « Me llamo ».", PrononciationEnLangue.TexteDeLEleve(new VerdictSon("Me llamo", "/lelamo/", false)));
        }

        [Fact]
        public void Fait_pour_le_professeur()
        {
            var juste = PrononciationEnLangue.FaitPourLeProfesseur(new VerdictSon("el coche", "", true), "es");
            Assert.Contains("Bonne prononciation", juste);
            Assert.Contains("ne le lui fais PAS redire", juste);

            var faux = PrononciationEnLangue.FaitPourLeProfesseur(new VerdictSon("el coche", "/lakoCe/", false), "es");
            Assert.Contains("Mauvaise prononciation", faux);
            Assert.Contains("[ES]el coche[/ES]", faux);
            Assert.Contains("/lakoCe/", faux);
            Assert.Contains("Ne parle jamais de cet outil", faux);
        }
    }
}
