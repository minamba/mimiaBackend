using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #112 (Adam, CE1, 30/11/2026) : dictée 7 « sac. pot. rue. nez. chat. » en attente, copie
    /// « sac pot ru / ne cha ». « rue » et « nez » réécrits juste, « chat » (n°3) JAMAIS réécrit. La reprise suivante :
    /// « Toute ta dictée est bien corrigée, « sac », « pot », « rue », « nez » et « chat » sont tous justes maintenant. »
    /// <see cref="EcartsDictee.DejaCorriges"/> prenait n'importe quel message court contenant « chat » depuis la copie
    /// (toutes séances de la matière). Correctif : <see cref="EcartsDictee.DejaCorrigesDansLeFil"/>.
    /// </summary>
    public class Signalement112DicteeChatPasCorrigeTests
    {
        private const string Dicte = "sac. pot. rue. nez. chat.";
        private const string Copie = "sac pot ru\nne cha";

        private static (string? Role, string? Contenu) P(string t) => ("assistant", t);
        private static (string? Role, string? Contenu) E(string t) => ("user", t);

        // Séances d'Adam : copie, rue et nez corrigés, départ ; reprise au n°3, l'élève passe à autre chose.
        private static readonly (string? Role, string? Contenu)[] FilAdam =
        [
            E("sac pot ru\nne cha\n[DICTÉE AU CLAVIER : copie rendue]"),
            P("Erreur n°1 : il manque la lettre « e » dans « ru ». Réécris le mot."),
            E("rue"),
            P("Bravo ! Erreur n°2 : il manque la lettre « z » dans « ne »."),
            E("nez"),
            P("[DICTEE_ABANDONNEE]"),
            P("[DICTEE_AU_TABLEAU]7[/DICTEE_AU_TABLEAU]\nOn reprend ta dictée. Erreur n°3 : il manque la lettre « t » dans « cha »."),
            E("On passe aux mots contraires, s'il te plaît."),
            P("On passe aux mots contraires ! Grand."),
            E("petit"),
        ];

        [Fact]
        public void Reprise_d_Adam_chat_jamais_reecrit_reste_a_corriger()
        {
            var fait = EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, FilAdam)!;
            Assert.Contains("n°1 (« rue »), n°2 (« nez »)", fait);
            Assert.DoesNotContain("chat", fait.Split("Reprends")[0]);
            Assert.Contains("Reprends au n°3", fait);
            Assert.DoesNotContain("Il n'en reste aucun", fait);
        }

        [Fact]
        public void Une_autre_dictee_ou_chat_est_tape_au_clavier_ne_corrige_pas_le_n3()
        {
            var fil = FilAdam.Concat(new[]
            {
                P("Nouvelle dictée ! [DICTEE]chat. noir. grand.[/DICTEE] Premier mot : « chat »."),
                E("[PENDANT LA DICTÉE AU CLAVIER] chat"),
                E("chat noir grand\n[DICTÉE AU CLAVIER : copie rendue]"),
                P("Bravo, « cha » n'y est plus, tout est juste."),
                E("chat"),
            }).ToArray();

            Assert.DoesNotContain("n°3", EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil)!.Split("Reprends")[0]);
        }

        [Fact]
        public void Contre_epreuve_l_ancienne_regle_comptait_chat_juste()
        {
            // Les mêmes messages élève, vus par l'ancienne lecture (#107) : « chat » d'une autre dictée = corrigé.
            var eleve = FilAdam.Concat(new[] { E("[PENDANT LA DICTÉE AU CLAVIER] chat"), E("chat") })
                .Where(m => m.Role == "user").Select(m => m.Contenu).ToArray();
            Assert.Contains("Il n'en reste aucun", EcartsDictee.FaitDejaCorriges(Dicte, Copie, eleve)!);
        }

        [Theory]
        [InlineData("Quel animal miaule ?", "chat")]                 // réponse d'un autre exercice
        [InlineData("Le contraire de « chien » ?", "chat")]          // le prof ne parle pas de l'écart
        [InlineData("Écris un mot qui commence par ch.", "chat")]
        public void Chat_dans_un_autre_exercice_ne_compte_pas(string prof, string eleve)
        {
            var fil = FilAdam.Concat(new[] { P(prof), E(eleve) }).ToArray();
            Assert.DoesNotContain("n°3 (", EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil)!);
        }

        [Theory]
        [InlineData("Erreur n°3 : il manque la lettre « t » dans « cha ».")]
        [InlineData("Regarde le numéro 3, que manque-t-il ?")]
        [InlineData("Tu as écrit cha : réécris-le.")]
        public void Chat_reecrit_en_reponse_au_professeur_sur_le_n3_compte(string prof)
        {
            var fil = FilAdam.Concat(new[] { P(prof), E("chat") }).ToArray();
            Assert.Contains("Il n'en reste aucun", EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil)!);
        }

        [Fact]
        public void Erreur_13_ne_vaut_pas_erreur_1()
        {
            var fil = new[] { E("x\n[DICTÉE AU CLAVIER]"), P("Erreur n°13 : réécris."), E("rue") };
            Assert.Null(EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil));
        }

        [Fact]
        public void J_ai_deja_corrige_rue_apres_l_accueil_compte()
        {
            var fil = new[] { E("x\n[DICTÉE AU CLAVIER]"), P("On reprend. Erreur n°1 : « ru »."), E("J'ai déjà corrigé rue") };
            Assert.Contains("Reprends au n°2", EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil)!);
        }

        [Fact]
        public void Sans_message_du_professeur_avant_rien_ne_compte()
        {
            Assert.Null(EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, new[] { E("rue"), E("nez"), E("chat") }));
            Assert.Null(EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, []));
            Assert.Null(EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, "au clavier", FilAdam)); // pas de numéros
        }

        [Theory]
        [InlineData("ru ou rue")]
        [InlineData("c'est rue ?")]
        [InlineData("je sais pas écrire rue")]
        [InlineData("ru")]
        public void Les_regles_du_107_tiennent_toujours(string eleve)
        {
            var fil = new[] { E("x\n[DICTÉE AU CLAVIER]"), P("Erreur n°1 : « ru »."), E(eleve) };
            Assert.Null(EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil));
        }
    }
}
