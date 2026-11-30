using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #107 (Adam, CE1, 30/11/2026) : dictée « sac. pot. rue. nez. chat. », copie « sac pot ru / ne cha ».
    /// (1) « il manque la lettre « e » dans « ne », pour écrire « nez » » ; (2) à la séance suivante, la reprise repart
    /// de « Erreur n°1 … « ru » » alors que « rue » et « nez » ont été réécrits juste.
    /// </summary>
    public class Signalement107DicteeRepriseTests
    {
        private const string Dicte = "sac. pot. rue. nez. chat.";
        private const string Copie = "sac pot ru\nne cha";

        [Fact]
        public void Le_tableau_dit_la_lettre_qui_manque_a_chaque_numero()
        {
            var m = EcartsDictee.Marqueur(Dicte, Copie)!;
            Assert.Contains("n°1 — dictée « rue. » / sa copie « ru » (il manque la lettre « e » à la fin)", m);
            Assert.Contains("n°2 — dictée « nez. » / sa copie « ne » (il manque la lettre « z » à la fin)", m);
            Assert.Contains("n°3 — dictée « chat. » / sa copie « cha » (il manque la lettre « t » à la fin)", m);
        }

        [Theory]
        [InlineData("maison", "maion", "il manque la lettre « s »")]
        [InlineData("temps", "tem", "il manque les lettres « ps » à la fin")]
        [InlineData("chat", "chas", null)]          // lettre remplacée : rien de sûr à dire
        [InlineData("été", "ete", null)]            // accents : rien
        [InlineData("le chat", "le cha", null)]     // plusieurs mots : rien
        [InlineData("chat", "chatt", null)]         // lettre en trop : rien
        public void Lettres_manquantes_seulement_les_cas_surs(string dicte, string copie, string? attendu)
        {
            Assert.Equal(attendu, EcartsDictee.LettresManquantes(new EcartDictee(1, dicte, copie)));
        }

        [Fact]
        public void Reprise_d_Adam_rue_et_nez_deja_corriges_on_reprend_au_n3()
        {
            var messages = new[] { "[DICTÉE AU CLAVIER] sac pot ru\nne cha", "rue", "nez" };
            var fait = EcartsDictee.FaitDejaCorriges(Dicte, Copie, messages)!;
            Assert.Contains("n°1 (« rue »), n°2 (« nez »)", fait);
            Assert.Contains("Reprends au n°3", fait);
        }

        // ── #107 v2 (Ismail) : la CHRONOLOGIE exacte d'Adam (fil f88/f88b, 30/11/2026, heures UTC du fil). ──
        private static readonly DateTime Jour = new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
        private static DateTime A(int h, int m, int s = 0) => Jour.AddHours(h).AddMinutes(m).AddSeconds(s);

        private static readonly (string? Role, string? Contenu, DateTime Date)[] FilAdam =
        [
            ("assistant", "[DICTEE]sac. pot. rue. nez. chat.[/DICTEE]", A(1, 5)),
            ("user", "sac pot ru\nne cha\n[DICTÉE AU CLAVIER : copie rendue]", A(1, 8, 56)), // marqueur à la FIN (copie réelle)
            // #112 v2 (Ismail) : messages EXACTS du professeur, fil f88 (pièce 337 du #107 ; heures du journal − 1 h = UTC).
            ("assistant", "On corrige d'abord ta dictée d'aujourd'hui, plus tôt dans la journée. Erreur n°1 : il manque la lettre « e » dans « ru », pour écrire « rue ».", A(1, 12, 49)),
            ("user", "rue", A(1, 13, 4)),
            ("assistant", "Parfait, « rue » est corrigé !", A(1, 14, 35)),
            ("user", "nez", A(1, 14, 43)),
        ];
        private static readonly DateTime ArchivageAuDepart = A(1, 15, 0); // DateCreation de la dictée en attente
        private static readonly DateTime AccueilF88b = A(1, 17, 0);

        /// <summary>Ce que renvoie <c>MessagesEleveDepuisAsync</c> : messages non-professeur avec DateCreation ≥ depuis.</summary>
        private static string[] MessagesEleveDepuis(DateTime depuis) =>
            FilAdam.Where(m => m.Role != "assistant" && m.Date >= depuis && m.Date <= AccueilF88b)
                .Select(m => m.Contenu!).ToArray();

        [Fact]
        public void Chronologie_d_Adam_la_borne_est_la_copie_et_l_accueil_reprend_au_n3()
        {
            var depuis = DicteeRepository.DateDeLaCopie(FilAdam, ArchivageAuDepart);
            Assert.Equal(A(1, 8, 56), depuis);

            var fait = EcartsDictee.FaitDejaCorriges(Dicte, Copie, MessagesEleveDepuis(depuis))!;
            Assert.Contains("n°1 (« rue »), n°2 (« nez »)", fait);
            Assert.Contains("Reprends au n°3", fait);
        }

        /// <summary>Ce que renvoie <c>FilDepuisAsync</c> (la lecture de PRODUCTION depuis #112) : tout le fil, dans l'ordre.</summary>
        private static (string? Role, string? Contenu)[] FilDepuis(DateTime depuis) =>
            FilAdam.Where(m => m.Date >= depuis && m.Date <= AccueilF88b).Select(m => (m.Role, m.Contenu)).ToArray();

        [Fact]
        public void Chronologie_d_Adam_sur_la_fonction_de_production_reprend_au_n3()
        {
            // #112 v2 : c'est FaitDejaCorrigesDansLeFil qui sert en production (ChatViewModelBuilder, 2 appels).
            var depuis = DicteeRepository.DateDeLaCopie(FilAdam, ArchivageAuDepart);
            var fait = EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, FilDepuis(depuis))!;
            Assert.Contains("n°1 (« rue »), n°2 (« nez »)", fait);
            Assert.Contains("Reprends au n°3", fait);
        }

        [Fact]
        public void Chronologie_d_Adam_contre_epreuve_l_ancienne_borne_date_de_creation_ratait_rue_et_nez()
        {
            Assert.Null(EcartsDictee.FaitDejaCorriges(Dicte, Copie, MessagesEleveDepuis(ArchivageAuDepart)));
        }

        [Fact]
        public void Borne_sans_copie_au_clavier_repli_sur_la_date_de_creation()
        {
            var sansCopie = FilAdam.Where(m => !(m.Contenu ?? "").Contains("[DICTÉE AU CLAVIER")).ToArray();
            Assert.Equal(ArchivageAuDepart, DicteeRepository.DateDeLaCopie(sansCopie, ArchivageAuDepart));
        }

        [Fact]
        public void Borne_ignore_une_copie_posterieure_et_un_marqueur_ecrit_par_le_professeur()
        {
            var fil = FilAdam.Append(("user", "[DICTÉE AU CLAVIER] autre copie", A(1, 20)))
                .Append(("assistant", "[DICTÉE AU CLAVIER] (cité par le prof)", A(1, 12)))
                .ToArray();
            Assert.Equal(A(1, 8, 56), DicteeRepository.DateDeLaCopie(fil, ArchivageAuDepart));
        }

        [Fact]
        public void J_ai_deja_corrige_rue_compte()
        {
            var fait = EcartsDictee.FaitDejaCorriges(Dicte, Copie, new[] { "J'ai déjà corrigé rue" })!;
            Assert.Contains("n°1 (« rue »)", fait);
            Assert.Contains("Reprends au n°2", fait);
        }

        [Fact]
        public void Tout_corrige_il_n_en_reste_aucun()
        {
            var fait = EcartsDictee.FaitDejaCorriges(Dicte, Copie, new[] { "rue", "Nez.", "chat" })!;
            Assert.Contains("Il n'en reste aucun", fait);
        }

        [Theory]
        [InlineData("[DICTÉE AU CLAVIER] sac pot rue nez chat")] // une copie rendue, pas une correction
        [InlineData("c'est rue ?")]                             // question
        [InlineData("est-ce que ça s'écrit rue")]               // question sans « ? »
        [InlineData("Le chat de la rue dort sur le nez.")]      // phrase recopiée : trop longue
        [InlineData("ru ou rue")]                               // hésitation : la forme fautive est là
        [InlineData("je sais pas écrire rue")]                  // négation
        [InlineData("ru")]                                      // toujours faux
        [InlineData("")]
        public void Ne_compte_pas_pour_corrige(string message)
        {
            Assert.Null(EcartsDictee.FaitDejaCorriges(Dicte, Copie, new[] { message }));
        }

        [Fact]
        public void Sans_message_ni_numeros_rien()
        {
            Assert.Null(EcartsDictee.FaitDejaCorriges(Dicte, Copie, []));
            Assert.Null(EcartsDictee.FaitDejaCorriges(Dicte, "au clavier", new[] { "rue" })); // pas de numéros au tableau
        }
    }
}
