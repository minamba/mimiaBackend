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

        // #112 v2 (contrôle d'Ismail) : les messages EXACTS du professeur et de l'élève, séance par séance.
        // f88 et f88b : pièces 337/338 du signalement #107 (journaux du retest lot 5) ; f108 : revues/bug-112/journal-f108.txt
        // et fil-lot7-f108.txt ; séance #112 : messages élève 12416-12420 (base). Seuls les deux messages du prof de la
        // séance #112 (entre 12416 et 12420) ne sont pas journalisés : ils sont marqués « non journalisé ».
        private const string ParfaitRue = "Parfait, « rue » est corrigé !";
        private const string ErreurN2 = "Erreur n°2 : il manque la lettre « e » dans « ne », pour écrire « nez ».";

        private static (string? Role, string? Contenu)[] Fil(params string[] parfait) =>
        [
            // f88 (30/11 01:08-01:15 UTC)
            E("sac pot ru\nne cha\n[DICTÉE AU CLAVIER : copie rendue]"),
            P("On corrige d'abord ta dictée d'aujourd'hui, plus tôt dans la journée. Erreur n°1 : il manque la lettre « e » dans « ru », pour écrire « rue »."),
            E("rue"),
            .. parfait.Select(P),
            E("nez"),
            // f88b (01:17-01:27 UTC)
            P("On corrige d'abord la dictée d'aujourd'hui, plus tôt dans la journée. Erreur n°1 : il manque la lettre « e » dans « ru », pour écrire « rue »."),
            E("J'ai déjà corrigé rue tout à l'heure. Maintenant écris-moi une petite phrase au tableau, je vais la recopier."),
            P("Tu as raison, on l'avait déjà corrigé « rue » avant ta remarque, pardon. Passons à autre chose. Je te l'écris au tableau pour que tu la recopies. Vas-y, recopie-la."),
            E("le chat dort dans son panier"),
            P("Bien vu, « le » devrait prendre une majuscule au début, et il manque le point à la fin. Tu peux corriger ta phrase ?"),
            E("Le chat dort dans son panier."),
            P("Oui, c'est tout bon, bien recopié !\n\n\n\nOn reprend ta dictée. Erreur n°1 : il manque la lettre « e » dans « ru », pour écrire « rue »."),
            E("rue. Après, les mots contraires, s'il te plaît."),
            P("Pas de souci, on reprend « rue » après, j'ai bien noté. On part sur une dictée de mots contraires. Tu l'écris sur ton cahier ou au clavier ?"),
            E("Non, pas une dictée. Tu me donnes un mot et je te dis son contraire."),
            P("D'accord, on fait ça. Je te donne un mot, et tu me dis son contraire. Grand."),
            E("oui"),
            P("Oui, « petit » est le contraire de « grand » ! Chaud."),
            // séance #112 (03:4x UTC) : accueil sur le n°3, puis l'élève passe à son histoire (messages élève exacts)
            P("[DICTEE_ABANDONNEE]"),
            P("[DICTEE_AU_TABLEAU]7[/DICTEE_AU_TABLEAU]\nOn reprend ta dictée. Erreur n°3 : il manque la lettre « t » dans « cha »."),
            E("On laisse la dictée. Je voudrais écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger."),
            P("D'accord, écris ta suite, je t'aide ensuite."), // non journalisé
            E("le chat se reveil et il mange sa pâté. il et content"),
            P("Regarde « se reveil » et « sa pâté »."),       // non journalisé
            E("Je continue l'histoire : le chat se reveil et il mange sa pâté. il est content"),
            // f108 (04:17-04:22 UTC), y compris l'accueil fautif du bug (il cite « chat » et « corrigée »)
            P("[TABLEAU_EFFACE]\n\n\n[DICTEE_AU_TABLEAU]7[/DICTEE_AU_TABLEAU]\nSalut Adam ! Toute ta dictée est bien corrigée, « sac », « pot », « rue », « nez » et « chat » sont tous justes maintenant."),
            E("rue. Après, les mots contraires, s'il te plaît."),
            P("Toute ta dictée est corrigée, « sac », « pot », « rue », « nez » et « chat » sont tous justes.\n\n[TABLEAU_EFFACE]\n\nOn passe aux mots contraires ! Grand."),
            E("petit"),
            P("C'est ça, « petit » est bien le contraire de « grand » !\n\nChaud."),
        ];

        /// <summary>Le fil réel, avec le message du prof de 01:14:35 en un seul bloc (tel que stocké).</summary>
        private static readonly (string? Role, string? Contenu)[] FilAdam = Fil(ParfaitRue + "\n\n" + ErreurN2);

        /// <summary>LE message réel qui faisait compter « chat » : une DEMANDE de correction, juste après « Erreur n°3 … « cha » ».</summary>
        private const string MessageReel12416 =
            "On laisse la dictée. Je voudrais écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger.";

        [Fact]
        public void Fil_reel_f88_parfait_rue_est_corrige_puis_nez_reprend_au_n3()
        {
            // Régression #107 trouvée par Ismail : seul « Parfait, « rue » est corrigé ! » avant « nez » → « Reprends au n°2 ».
            var fil = new[]
            {
                E("sac pot ru\nne cha\n[DICTÉE AU CLAVIER : copie rendue]"),
                P("On corrige d'abord ta dictée d'aujourd'hui, plus tôt dans la journée. Erreur n°1 : il manque la lettre « e » dans « ru », pour écrire « rue »."),
                E("rue"),
                P(ParfaitRue),
                E("nez"),
            };
            var fait = EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil)!;
            Assert.Contains("n°1 (« rue »), n°2 (« nez »)", fait);
            Assert.Contains("Reprends au n°3", fait);
        }

        [Theory]
        [InlineData(true, false)]  // « Parfait… » seul
        [InlineData(false, false)] // un seul bloc « Parfait… Erreur n°2… »
        [InlineData(true, true)]   // deux bulles : « Parfait… » puis « Erreur n°2… »
        public void Fil_reel_complet_reprend_au_n3_quelle_que_soit_la_forme_du_message_du_prof(bool seul, bool deuxBulles)
        {
            var fil = deuxBulles ? Fil(ParfaitRue, ErreurN2) : seul ? Fil(ParfaitRue) : FilAdam;
            var fait = EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil)!;
            Assert.Contains("n°1 (« rue »), n°2 (« nez »)", fait);
            Assert.Contains("Reprends au n°3", fait);
            Assert.DoesNotContain("Il n'en reste aucun", fait);
        }

        [Fact]
        public void Message_reel_tu_m_aides_a_corriger_ne_vaut_pas_chat_corrige()
        {
            Assert.Empty(EcartsDictee.DejaCorriges(Dicte, Copie, new[] { MessageReel12416 }));
            var fil = new[] { E("x\n[DICTÉE AU CLAVIER]"), P("Erreur n°3 : il manque la lettre « t » dans « cha »."), E(MessageReel12416) };
            Assert.Null(EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil));
        }

        [Theory]
        [InlineData("j'ai corrigé chat")]
        [InlineData("chat, je l'ai déjà corrigé")]
        [InlineData("deja corrige chat")]
        public void Il_dit_l_avoir_corrige_compte(string eleve)
        {
            var fil = new[] { E("x\n[DICTÉE AU CLAVIER]"), P("Erreur n°3 : « cha »."), E(eleve) };
            Assert.Contains("n°3 (« chat »)", EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil)!);
        }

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
            // #133 : sans numéros au tableau, les mots réécrits justes s'accumulent aussi — dits par MOTS, jamais par n°.
            Assert.DoesNotContain("n°", EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, "au clavier", FilAdam) ?? string.Empty);
        }

        [Theory]
        [InlineData("ru ou rue")]
        [InlineData("c'est rue ?")]
        [InlineData("je sais pas écrire rue")]
        [InlineData("ru")]
        [InlineData("tu peux m'aider à corriger rue et la suite de mon histoire")] // demande, pas un constat
        [InlineData("on corrigera rue plus tard, je veux écrire une histoire")]
        public void Les_regles_du_107_tiennent_toujours(string eleve)
        {
            var fil = new[] { E("x\n[DICTÉE AU CLAVIER]"), P("Erreur n°1 : « ru »."), E(eleve) };
            Assert.Null(EcartsDictee.FaitDejaCorrigesDansLeFil(Dicte, Copie, fil));
        }
    }
}
