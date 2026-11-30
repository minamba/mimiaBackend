using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;
using SchoolWebApp.Dal.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #104 KO au retest du lot 6 (Adam, 30/11/2026), ESPAGNOL seulement (l'anglais marche), messages EXACTS du
    /// commentaire 85 ; + commentaire 88 du #107 (CP, « dis » / « sak »).
    /// </summary>
    public class Signalement104KoLot6Tests
    {
        private static string Section(string agent)
        {
            var s = PromptsPedagogiques.Specialite(agent);
            var debut = s.IndexOf("## Le tableau suit le cours", StringComparison.Ordinal);
            return s[debut..s.IndexOf("## Une question sur un mot", debut, StringComparison.Ordinal)];
        }

        // ------------------------------------------------ cause propre à l'espagnol : « l'ardoise OU la balise [ES] »

        [Fact]
        public void Espagnol_l_ardoise_par_defaut_comme_l_anglais_es_n_est_plus_au_choix()
        {
            Assert.DoesNotContain("dans l'ardoise ou dans la balise [ES]", PromptsEspagnol.Specialite);
            Assert.Contains("une phrase corrigée, une conjugaison, un exercice\n  vont à l'ardoise",
                PromptsEspagnol.Specialite.Replace("\r\n", "\n").Replace("              ", "  "));
            Assert.Contains("Écris l'espagnol dans l'ardoise, jamais en clair", PromptsPedagogiques.Specialite("agent-espagnol"));
        }

        // ------------------------------------------------ règles communes du tableau des langues

        [Theory]
        [InlineData("agent-espagnol")]
        [InlineData("agent-anglais")]
        [InlineData("agent-llcer-espagnol")]
        public void Une_ligne_x_par_faute_texte_de_l_eleve_au_tableau_et_un_seul_bloc(string agent)
        {
            var section = Section(agent);
            // « Mi madre esta cansado hoy. » : 2 fautes citées, aucune ligne ✗.
            Assert.Contains("Une ligne ✗ par faute que tu lui signales", section);
            Assert.Contains("Une phrase fausse n'est jamais au tableau sans sa ligne ✗", section);
            // Seconde : texte corrigé, tableau resté sur l'ancien exercice.
            Assert.Contains("Un texte qu'il t'envoie à corriger va au tableau tel qu'il l'a", section);
            // 3e : forme juste remplacée DANS LE MÊME MESSAGE par l'ancien exercice « Yo ___ estudiante. ».
            Assert.Contains("UN SEUL bloc [ARDOISE] par message", section);
            Assert.Contains("Ne réécris\n  jamais un ancien exercice", section.Replace("\r\n", "\n").Replace("              ", "  "));
        }

        // ------------------------------------------------ fait « trous » du lot 7 : il figeait le tableau

        private const string ProfSeconde =
            "Exacto, « fui » ! [ARDOISE]\nAyer yo hice mis deberes y fui al cine.\nNosotros _____ a Madrid. (ir)\n[/ARDOISE]";

        private static string? Fait(string message, string? prof = ProfSeconde) =>
            LangueEtrangereAuTour.Fait("agent-espagnol", "SECONDE", message, prof, null, false);

        /// <summary>Message EXACT de la Seconde du #104 (es2de/journal.txt l.71), entier.</summary>
        private const string SecondeNouveauTexte =
            "Fui. Te escribo un pequeño texto, corrígelo por favor: El verano pasado mis padres y yo fuimos a Madrid. "
            + "La ciudad es muy bonito y la gente son simpáticos. Como se llama tu ciudad favorita?";

        /// <summary>Tableau et message EXACTS du cas Seconde de #95 (retest lot 5, es2/journal.txt l.6) : 18 mots.</summary>
        private const string ProfSeconde95 = "[ARDOISE]\nAyer yo _____ mis deberes y _____ al cine.\n[/ARDOISE]";
        private const string MessageSeconde95 =
            "Hola Lucía. Estoy en segunda. Quiero practicar el pretérito indefinido, por favor. Ayer yo hable con mi amigo.";

        private const string NeRemplisAucunTrou = "Ne remplis aucun trou toi-même";
        private const string TableauSuit = "le tableau suit ce nouveau travail";

        [Fact]
        public void Seconde_message_exact_d_adam_nouveau_texte_le_tableau_suit_et_les_trous_restent_a_lui()
        {
            var f = Fait(SecondeNouveauTexte);
            Assert.Contains(TableauSuit, f);
            Assert.Contains(NeRemplisAucunTrou, f);
            Assert.DoesNotContain("Recopie l'exercice AVEC SES TROUS", f);
        }

        /// <summary>#104 v2 (Ismail) : régression de #95 — la consigne « ne remplis aucun trou » reste à chaque tour.</summary>
        [Fact]
        public void Message_exact_95_seconde_18_mots_la_consigne_des_trous_reste()
        {
            var f = Fait(MessageSeconde95, ProfSeconde95);
            Assert.Contains(NeRemplisAucunTrou, f);
            Assert.DoesNotContain(TableauSuit, f);
        }

        [Theory]
        [InlineData("Je comprends pas, tu peux m'expliquer ?")]
        [InlineData("Je sais pas comment on conjugue ir.")]
        [InlineData("Je n'ai pas d'autre idée.")]
        [InlineData("Explícame la conjugación de ir, por favor.")]
        [InlineData("Ayer fui al parque con mis amigos y después comimos una pizza muy buena en casa de Pablo.")]
        public void Eleve_bloque_ou_longue_reponse_la_consigne_des_trous_reste(string message)
        {
            var f = Fait(message);
            Assert.Contains(NeRemplisAucunTrou, f);
            Assert.DoesNotContain(TableauSuit, f);
        }

        [Theory]
        [InlineData("On passe à un autre exercice ?")]
        [InlineData("¿Podemos hacer otro ejercicio?")]
        [InlineData("Tu peux me donner un nouvel exercice ?")]
        public void Demande_explicite_de_nouveau_travail_le_tableau_suit(string message)
        {
            var f = Fait(message);
            Assert.Contains(TableauSuit, f);
            Assert.Contains(NeRemplisAucunTrou, f);
        }

        [Theory]
        [InlineData("Fuimos")]
        [InlineData("Nosotros fuimos a Madrid.")]   // « nosotros » contient « otro » : borne de mot
        [InlineData("fueron ?")]
        [InlineData("Je sais pas")]
        public void Il_repond_aux_trous_le_fait_reste(string message)
        {
            var f = Fait(message);
            Assert.Contains("EXERCICE À TROUS", f);
            Assert.DoesNotContain("Recopie l'exercice AVEC SES TROUS", f);
            Assert.Contains("la forme juste et la règle si c'est juste", f);
            Assert.DoesNotContain(TableauSuit, f);
        }

        // ------------------------------------------------ commentaire 88 du #107 : « dis » / « sak »

        [Fact]
        public void Cp_loup_dix_feu_sac_nid_la_lettre_a_changer_est_dite()
        {
            // Copie trop loin du texte : pas de numéros, c'est le BILAN (#83) qui part, à côté du fait des muettes (#58).
            const string D = "loup. dix. feu. sac. nid.", C = "lou dis\nfeu\nsak ni";
            Assert.Null(EcartsDictee.Marqueur(D, C));
            var m = EcartsDictee.BilanSansNumeros(D, C)!;
            Assert.Contains("« loup » : mal écrit (« lou » — il manque la lettre « p » à la fin)", m);
            Assert.Contains("« dix » : mal écrit (« dis » — rien ne manque : il a écrit « s » à la place de « x »)", m);
            Assert.Contains("« sac » : mal écrit (« sak » — rien ne manque : il a écrit « k » à la place de « c »)", m);
            Assert.Contains("« nid » : mal écrit (« ni » — il manque la lettre « d » à la fin)", m);
            Assert.Contains("« feu » : bien écrit", m);
        }

        [Fact]
        public void Marqueur_numerote_dit_aussi_la_lettre_a_changer()
        {
            var m = EcartsDictee.Marqueur("sac. pot. rue. nez. chat.", "sak pot ru\nnez chat")!;
            Assert.Contains("sa copie « sak » (rien ne manque : il a écrit « k » à la place de « c »)", m);
            Assert.Contains("sa copie « ru » (il manque la lettre « e » à la fin)", m);
        }

        [Theory]
        [InlineData("chat", "chas", "rien ne manque : il a écrit « s » à la place de « t »")]
        [InlineData("été", "ete", null)]       // simple accent : rien
        [InlineData("été", "eté", null)]
        [InlineData("chat", "shot", null)]     // deux lettres : rien de sûr
        [InlineData("maison", "maion", null)]  // lettre manquante : c'est LettresManquantes
        [InlineData("le chat", "le chas", null)]
        public void Lettre_a_changer_seulement_les_cas_surs(string dicte, string copie, string? attendu) =>
            Assert.Equal(attendu, EcartsDictee.LettreAChanger(new EcartDictee(1, dicte, copie)));
    }
}
