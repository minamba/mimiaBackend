using System.Text;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #127 ROUVERT + #129 + #130 (retest Adam 04/12, fil-retest17-5e, élève de 5e, Lucía). Fil exact : « esta » ✗ en attente.
    /// #127 : (1) modèle « Répète après moi : [ES]Mi madre esta en casa.[/ES] » écrit FAUX par le professeur (la garde le
    /// laissait passer, les faits lui interdisant la forme juste) ; (2) tableau « Mi madre esta cansada hoy. — estar : un état
    /// passager » sans sa ligne ✗ ; (3) accueil « en commençant par "esta" ? » (la garde remettait la forme tapée dans une
    /// consigne qui n'est pas une correction). #129 : le verdict « J'ai essayé de prononcer « … » » (modèle du professeur)
    /// était lu comme « esta » redit au bon son → « c'est CORRIGÉ » + « tout est corrigé ». #130 : en 5e, « réponds-lui en
    /// espagnol » l'emportait sur la règle D11 pour la 2e question de compréhension.
    /// </summary>
    public class Signalement127RouvertTests
    {
        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille = 7)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        private const string TableauEsta = "[ARDOISE]\nMi madre esta cansada hoy.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]";

        internal static readonly List<(string Role, string? Contenu)> FilAdam = Fil(
            ("assistant", "[TABLEAU_EFFACE]\n\n[ARDOISE]\nSCHEMA:es-ser-estar\n[/ARDOISE]\n\nOn reprend sur « estar + gerundio ». Comment dirais-tu « elle est en train de parler », en commençant par \"está\" ?"),
            ("user", "Je sais pas encore. Avant, je voulais te dire : Mi madre esta cansado hoy."),
            ("assistant", "On regarde d'abord ta phrase, Adam.\n\n[ARDOISE]\nMi madre esta cansado hoy.\n✗ « esta » : il manque un accent écrit\n✗ « cansado » : revois l'accord : de qui parles-tu, masculin ou féminin ?\n[/ARDOISE]\n\nDeux choses à revoir : l'accent sur \"esta\", et l'accord de \"cansado\" — tu parles de ta mère, donc c'est au féminin ou au masculin ?"),
            ("user", "féminin : Mi madre esta cansada hoy."),
            ("assistant", "\"Cansada\" en femenino, es correcto.\n\nPero mira la frase completa, todavía falta algo:\n\n" + TableauEsta + "\n\n¿Puedes escribir la frase de nuevo, con el acento en \"esta\"?"));

        private const string ReponseRepetition = "Je le ferai après. On peut faire de la répétition orale ?";
        private static readonly int[] Tailles = [1, 7, 5000];

        // ------------------------------------------------------------ #127 (1) modèle [ES] écrit faux par le professeur

        [Theory]
        [InlineData("Pas de souci, Adam, on y reviendra. On fait de la répétition orale.\n\nRépète après moi : [ES]Mi madre esta en casa.[/ES]",
                    "Pas de souci, Adam, on y reviendra. On fait de la répétition orale.\n\nRépète après moi : [ES]Mi madre está en casa.[/ES]")]
        [InlineData("[ES]Mi hermano esta en el colegio.[/ES]", "[ES]Mi hermano está en el colegio.[/ES]")]
        [InlineData("¡Muy bien! Ahora tu hermano esta en casa, ¿verdad?", "¡Muy bien! Ahora tu hermano está en casa, ¿verdad?")]
        public void Modele_espagnol_ecrit_faux_par_le_prof_est_remis_juste(string sortie, string attendu)
        {
            foreach (var t in Tailles)
                Assert.Equal(attendu, Filtrer(FormeJusteGarde.Pour(FilAdam, ReponseRepetition)!, sortie, t));
        }

        [Theory]
        // Le même modèle écrit juste par le professeur : intact (déjà le cas avant).
        [InlineData("Répète après moi : [ES]Mi madre está en casa.[/ES]")]
        // « esta » démonstratif : pas une faute.
        [InlineData("[ES]Mira esta casa: es muy bonita.[/ES]")]
        [InlineData("[ES]Esta frase es nueva.[/ES]")]
        public void Phrase_juste_ou_demonstratif_intacts(string s)
        {
            foreach (var t in Tailles)
                Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(FilAdam, ReponseRepetition)!, s, t));
        }

        [Theory]
        // CONTRE-ÉPREUVES : SA phrase, une phrase qui cite sa forme ou qui parle d'écriture gardent sa forme tapée (#95 / D12).
        [InlineData("Répète après moi : [ES]Mi madre esta cansada hoy.[/ES]")]
        [InlineData("[ES]Escribiste « esta »: falta algo.[/ES]")]
        [InlineData("¿Puedes escribir la frase de nuevo, con el acento en \"esta\"?")]
        public void Sa_forme_citee_reste_tapee(string s)
        {
            foreach (var t in Tailles)
            {
                var sortie = Filtrer(FormeJusteGarde.Pour(FilAdam, ReponseRepetition)!, s, t);
                Assert.DoesNotContain("está", sortie);
            }
        }

        [Fact]
        public void Sa_phrase_corrigee_dans_un_modele_ne_donne_toujours_pas_la_reponse()
        {
            // #95 v3 inchangé : « Répète après moi : [ES]<sa phrase corrigée> » ne donne pas « está ».
            var sortie = Filtrer(FormeJusteGarde.Pour(FilAdam, ReponseRepetition)!, "Répète après moi : [ES]Mi madre está cansada hoy.[/ES]");
            Assert.DoesNotContain("está", sortie);
        }

        // ------------------------------------------------------------ #127 (2) tableau : jamais sa faute sans sa ligne ✗

        [Fact]
        public void Tableau_forme_tapee_remise_garde_sa_ligne_croix()
        {
            const string sortie = "¡Bien!\n\n[ARDOISE]\nMi madre está cansada hoy. — estar : un état passager\n[/ARDOISE]\n\nOn continue ?";
            foreach (var t in Tailles)
            {
                var rendu = Filtrer(FormeJusteGarde.Pour(FilAdam, ReponseRepetition)!, sortie, t);
                Assert.DoesNotContain("está", rendu);
                Assert.Contains("Mi madre esta cansada hoy. — estar : un état passager\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]", rendu);
            }
        }

        [Fact]
        public void Tableau_qui_a_deja_sa_ligne_croix_intact()
        {
            foreach (var t in Tailles)
                Assert.Equal("Bien.\n\n" + TableauEsta, Filtrer(FormeJusteGarde.Pour(FilAdam, "No sé.")!, "Bien.\n\n" + TableauEsta, t));
        }

        // ------------------------------------------------------------ #127 (3) accueil : « en commençant par "está" »

        [Theory]
        [InlineData("On reprend sur « estar + gerundio ». Comment dirais-tu « elle est en train de parler », en commençant par \"está\" ?")]
        [InlineData("¿Cómo dirías « ella está hablando »? Empieza por \"está\".")]
        public void Accueil_consigne_pour_commencer_intacte(string s)
        {
            var fil = FilAdam.Concat(Fil(("user", ReponseRepetition), ("assistant", "Répète après moi : [ES]Mi madre está en casa.[/ES]"))).ToList();
            foreach (var t in Tailles)
                Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(fil, null, accueil: true)!, s, t));
        }

        [Theory]
        // CONTRE-ÉPREUVE : la correction citée reste gardée (« on écrit "está" », « c'est "está" », mot cité seul).
        [InlineData("Tu te souviens ? On écrit \"está\" avec un accent.")]
        [InlineData("Regarde \"está\" : qu'est-ce qui change ?")]
        public void Accueil_correction_citee_reste_gardee(string s)
        {
            foreach (var t in Tailles)
                Assert.DoesNotContain("está", Filtrer(FormeJusteGarde.Pour(FilAdam, null, accueil: true)!, s, t));
        }

        // ------------------------------------------------------------ #129 verdict de prononciation

        [Theory]
        [InlineData("J'ai essayé de prononcer « Mi madre esta en casa ».", "Mi madre esta en casa", false)]
        [InlineData("J'ai prononcé « Mi madre está en casa ».\n\n[DIT AU MICRO]", "Mi madre está en casa", true)]
        public void Verdict_lu(string message, string attendu, bool juste)
        {
            var v = PrononciationEnLangue.LireVerdict(message);
            Assert.NotNull(v);
            Assert.Equal(attendu, v!.Value.Attendu);
            Assert.Equal(juste, v.Value.Juste);
        }

        [Theory]
        [InlineData("Mi madre está en casa.")]
        [InlineData("J'ai prononcé la phrase.")]
        [InlineData(null)]
        public void Pas_un_verdict(string? message) => Assert.Null(PrononciationEnLangue.LireVerdict(message));

        private static string? FaitDuTour(string message, bool micro = true, string niveau = "5E", bool ecoute = false)
        {
            var fil = FilAdam.Concat(Fil(("user", ReponseRepetition), ("assistant", "Répète après moi : [ES]Mi madre esta en casa.[/ES]"))).ToList();
            return LangueEtrangereAuTour.Fait("agent-espagnol", niveau, message, fil[^1].Contenu,
                fil.Where(m => m.Role == "user").Select(m => m.Contenu), micro, false,
                FilAdam[^1].Contenu, [ReponseRepetition], fil, ecouteOuverte: ecoute);
        }

        [Theory]
        [InlineData("J'ai essayé de prononcer « Mi madre esta en casa ».")]
        [InlineData("J'ai prononcé « Mi madre esta en casa ».")]
        [InlineData("J'ai prononcé « Mi madre está en casa ».")]
        public void Verdict_ne_corrige_pas_sa_phrase_ecrite(string message)
        {
            var fait = FaitDuTour(message) ?? string.Empty;
            Assert.DoesNotContain(LangueEtrangereAuTour.RepereRedits, fait);
            Assert.DoesNotContain(LangueEtrangereAuTour.ToutCorrige, fait);
            Assert.DoesNotContain("la transcription a écrit", fait);
            Assert.Contains("CORRECTION ÉCRITE TOUJOURS EN ATTENTE : « esta »", fait);
        }

        [Fact]
        public void Contre_epreuve_vraie_reponse_au_micro_reste_corrigee_au_son()
        {
            // A7 inchangé : « Mi madre esta cansada hoy » redit au micro (transcription sans accent) = corrigé au son.
            var fait = FaitDuTour("Mi madre esta cansada hoy.") ?? string.Empty;
            Assert.Contains(LangueEtrangereAuTour.RepereRedits, fait);
            Assert.DoesNotContain("TOUJOURS EN ATTENTE", fait);
        }

        [Fact]
        public void Verdict_dans_le_fil_ne_libere_pas_le_mot()
        {
            var fil = FilAdam.Concat(Fil(("user", ReponseRepetition), ("assistant", "Répète après moi : [ES]Mi madre está en casa.[/ES]"),
                ("user", "J'ai prononcé « Mi madre está en casa »."), ("assistant", "¡Muy bien!"))).ToList();
            Assert.Contains(LangueEtrangereAuTour.MotsEnAttente(fil, null), m => m.Tape == "esta");
            Assert.Equal(0, LangueEtrangereAuTour.EssaisRates("esta", ["está"], ["J'ai essayé de prononcer « Mi madre esta en casa »."]));
        }

        // ------------------------------------------------------------ #130 D11

        [Fact]
        public void D11_5e_reponse_en_espagnol_pendant_une_ecoute_question_en_francais()
        {
            var fait = FaitDuTour("Compra manzanas y pan.", micro: false, ecoute: true) ?? string.Empty;
            Assert.Contains("Il t'écrit en espagnol", fait);
            Assert.Contains("TOUTES en français", fait);
        }

        [Theory]
        [InlineData("5E", false)] // pas d'écoute : rien de plus
        [InlineData("3E", true)]  // 3e : questions en espagnol (D11)
        [InlineData("4E", true)]
        public void D11_contre_epreuves(string niveau, bool ecoute)
        {
            var fait = FaitDuTour("Compra manzanas y pan.", micro: false, niveau: niveau, ecoute: ecoute) ?? string.Empty;
            Assert.DoesNotContain("TOUTES en français", fait);
        }

        // ------------------------------------------------------------ CORRIGER Ismail #127 (sonde ismail-v1)

        [Theory]
        // Seule l'occurrence fautive est remise juste : le démonstratif « esta » reste intact.
        [InlineData("[ES]Esta casa esta limpia.[/ES]", "[ES]Esta casa está limpia.[/ES]")]
        // « mi madre … cansada » reprend SA phrase (« Mi madre esta cansada hoy ») : #95 v3, forme tapée remise ; le démonstratif reste « Esta ».
        [InlineData("[ES]Esta mañana mi madre esta cansada.[/ES]", "[ES]Esta mañana mi madre esta cansada.[/ES]")]
        [InlineData("[ES]Esta mañana mi abuela esta cansada.[/ES]", "[ES]Esta mañana mi abuela está cansada.[/ES]")]
        [InlineData("[ES]Mira esta foto: mi hermano esta en la playa.[/ES]", "[ES]Mira esta foto: mi hermano está en la playa.[/ES]")]
        [InlineData("[ES]Esta semana mi padre esta muy ocupado.[/ES]", "[ES]Esta semana mi padre está muy ocupado.[/ES]")]
        [InlineData("[ES]Mi hermano esta aquí y esta chica también.[/ES]", "[ES]Mi hermano está aquí y esta chica también.[/ES]")]
        public void Seule_l_occurrence_fautive_est_remise_juste(string sortie, string attendu)
        {
            foreach (var t in Tailles)
                Assert.Equal(attendu, Filtrer(FormeJusteGarde.Pour(FilAdam, ReponseRepetition)!, sortie, t));
        }

        [Theory]
        // Une vraie correction qui demande de commencer par la forme juste reste gardée (donnerait la réponse).
        [InlineData("Réécris ta phrase en commençant par « Está ».")]
        [InlineData("Corrige ta phrase en commençant par \"está\".")]
        [InlineData("Reescribe tu frase empezando por \"está\".")]
        public void Accueil_vraie_correction_pour_commencer_reste_gardee(string s)
        {
            foreach (var t in Tailles)
                Assert.DoesNotContain("está", Filtrer(FormeJusteGarde.Pour(FilAdam, null, accueil: true)!, s, t), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Fait_rebati_sans_entendu_connu_reste_neutre()
        {
            var fait = PrononciationEnLangue.FaitPourLeProfesseur(new VerdictSon("Mi madre está en casa.", string.Empty, false), "es", entenduConnu: false);
            Assert.DoesNotContain("rien de clair", fait);
            Assert.Contains("n'était pas encore juste. ", fait);
            // Contre-épreuve : un vrai verdict sans rien entendu garde sa mention.
            Assert.Contains("(rien de clair entendu)", PrononciationEnLangue.FaitPourLeProfesseur(new VerdictSon("Mi madre está en casa.", string.Empty, false), "es"));
        }
    }
}
