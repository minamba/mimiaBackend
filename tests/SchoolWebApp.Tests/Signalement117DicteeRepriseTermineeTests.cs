using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #117 (Adam, CE1, retest lot 13, 30/11/2026) : dictée 7 « sac. pot. rue. nez. chat. », copie
    /// « sac pot ru / ne cha », erreurs 1 et 2 corrigées. Reprise par son numéro, « chat » réécrit juste, « Tu as réussi
    /// toute ta dictée » — mais la ligne restait « en attente » et chaque accueil reprenait « chat ».
    /// Décision du serveur : <see cref="EcartsDictee.ToutCorrigeDansLeFil"/> (même lecture que le rappel d'accueil).
    /// Messages du professeur et de l'élève : fils EXACTS fil-lot13-f72.txt et fil-lot13-dictee.txt (pièces 415/416).
    /// </summary>
    public class Signalement117DicteeRepriseTermineeTests
    {
        private const string Dicte = "sac. pot. rue. nez. chat.";
        private const string Copie = "sac pot ru\nne cha";

        private static (string? Role, string? Contenu) P(string t) => ("assistant", t);
        private static (string? Role, string? Contenu) E(string t) => ("user", t);

        // Matin : la copie, puis n°1 et n°2 réécrits (fil f88 du #107/#112, messages exacts).
        private static readonly (string? Role, string? Contenu)[] Matin =
        [
            E("sac pot ru\nne cha\n[DICTÉE AU CLAVIER : copie rendue]"),
            P("On corrige d'abord ta dictée d'aujourd'hui, plus tôt dans la journée. Erreur n°1 : il manque la lettre « e » dans « ru », pour écrire « rue »."),
            E("rue"),
            P("Parfait, « rue » est corrigé !"),
            E("nez"),
        ];

        // Séance « contraires » (fil-lot13-f72.txt) : la n°3 est mise de côté, jamais réécrite.
        private static readonly (string? Role, string? Contenu)[] SeanceContraires =
        [
            P("[TABLEAU_EFFACE]\n\n\n[DICTEE_AU_TABLEAU]7[/DICTEE_AU_TABLEAU]\nBonjour Adam ! On reprend ta dictée de ce matin.\n\nIl reste l'erreur n°3 : il manque la lettre « t » à la fin de « chat ». Elle ne s'entend pas, mais tu la retrouves avec « chaton ».\n\nTu me réécris « chat » ?"),
            E("Les mots contraires, s'il te plaît."),
            P("Pas de souci, on garde l'erreur n°3 pour tout à l'heure !\n\n[ARDOISE]\nContraires\ngrand → petit\nchaud → ?\n[/ARDOISE]\n\nOn reprend les contraires. Chaud, c'est le contraire de quoi ?"),
            E("oui"),
            P("Oui, « froid » est bien le contraire de « chaud » !\n\nErreur n°3, « chat » : il manque la lettre « t » à la fin, muette comme dans « chaton ». Tu me réécris « chat » ?"),
            E("froid"),
            P("Bien joué, « froid » !\n\nErreur n°3, « chat » : il manque la lettre « t » à la fin. Elle ne s'entend pas, mais on la retrouve dans « chaton ». Tu me réécris « chat » ?"),
            E("Je voudrais un autre contraire d'abord, s'il te plaît."),
            P("Pas de souci, un autre contraire !\n\n[ARDOISE]\nContraires\nchaud → froid\nrapide → ?\n[/ARDOISE]\n\nRapide, c'est le contraire de quoi ?"),
            E("oui"),
            P("Rapide, le contraire de rapide, c'est quoi ?"),
            E("ouais"),
            P("Bien ! Ouais, le contraire de rapide, c'est « lent ».\n\n[ARDOISE]\nContraires\nchaud → froid\nrapide → lent\n[/ARDOISE]\n\nOn revient à ta dictée. Erreur n°3, « chat » : il manque la lettre « t » à la fin, muette comme dans « chaton ». Tu me réécris « chat » ?"),
            P("[ARDOISE]\nContraires\nchaud → froid\nrapide → lent\n[/ARDOISE]\n\n[RAPPORT]\ntravaille: jeu des contraires\n[/RAPPORT]\n\n[FIN_SEANCE]"),
        ];

        // Reprise suivante (fil-lot13-dictee.txt, 11:16:30).
        private static readonly (string? Role, string? Contenu) AccueilReprise =
            P("[TABLEAU_EFFACE]\n\n\n[DICTEE_AU_TABLEAU]7[/DICTEE_AU_TABLEAU]\nBonjour ! Content de te revoir.\n\nOn reprend ta dictée d'aujourd'hui, plus tôt dans la journée. Il reste l'erreur n°3 : « chat » dans la dictée, tu avais écrit « cha ».\n\nIl manque la lettre « t » à la fin. Elle ne s'entend jamais, mais on la retrouve dans le mot de la même famille « chaton ». Tu me réécris « chat » ?");

        private static (string? Role, string? Contenu)[] Fil(params (string? Role, string? Contenu)[] suite) =>
            [.. Matin, .. SeanceContraires, AccueilReprise, .. suite];

        [Fact]
        public void Fil_exact_d_Adam_chat_reecrit_juste_toute_la_dictee_est_corrigee()
        {
            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, Fil(E("chat"))));
        }

        [Fact]
        public void A_l_accueil_avant_la_reecriture_il_reste_le_n3_rien_ne_se_ferme()
        {
            // Contre-épreuve de « tous » : n°1 et n°2 seuls ne ferment pas la dictée.
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, Fil()));
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, [.. Matin, .. SeanceContraires]));
        }

        [Theory]
        [InlineData("cha")]               // encore faux
        [InlineData("chat ?")]            // question
        [InlineData("c'est pas chat")]    // négation
        [InlineData("je sais pas")]
        public void Reecriture_fausse_ou_non_reponse_rien_ne_se_ferme(string message)
        {
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, Fil(E(message))));
        }

        [Fact]
        public void Chat_dit_en_reponse_a_une_autre_question_ne_ferme_pas_la_dictee()
        {
            (string? Role, string? Contenu)[] fil =
            [
                .. Matin,
                P("Quel animal miaule ?"),
                E("chat"),
            ];
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, fil));
        }

        [Fact]
        public void Chat_ecrit_apres_une_NOUVELLE_dictee_ne_compte_pas_pour_la_dictee_7()
        {
            (string? Role, string? Contenu)[] fil =
            [
                .. Matin,
                P("D'accord pour une dictée de mots.\n\n[DICTEE]\nchat.\nloup.\n[/DICTEE]"),
                P("Erreur n°3, « chat » : tu me réécris « chat » ?"),
                E("chat"),
            ];
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, fil));
        }

        [Fact]
        public void Sans_ecart_numerote_ou_sans_fil_jamais_vrai()
        {
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Dicte, Fil(E("chat"))));   // copie juste : aucun écart
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, "xyz", Fil(E("chat"))));   // copie illisible : pas de numéros
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, null));
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, []));
        }

        // ── v2 (🟠 d'Omar) : la FERMETURE exige que le prof CITE l'écart (n°, ou forme fautive / mot dicté entre « »).
        // Cas d'Omar (revues/bug-117/omar/P.cs), messages exacts : homophones et mots-outils ne ferment plus la dictée.
        private const string D2 = "Le chat est noir.";
        private const string C2 = "Le cha et noir.";
        private static readonly (string? Role, string? Contenu)[] Chat2 =
        [
            E("Le cha et noir.\n[DICTÉE AU CLAVIER : copie rendue]"),
            P("Erreur n°1 : tu avais écrit « cha »."),
            E("chat"),
        ];

        [Fact]
        public void Omar_homophone_est_dit_hors_sujet_apres_et_ne_ferme_pas()
        {
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(D2, C2,
                [.. Chat2, P("Bravo ! On regarde le tableau et on continue."), E("il est où")]));
        }

        [Fact]
        public void Omar_homophone_est_dit_apres_c_est_corrige_ne_ferme_pas()
        {
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(D2, C2,
                [.. Chat2, P("Super, c'est corrigé ! Et toi, comment il est ton chat ?"), E("il est gris")]));
        }

        [Fact]
        public void Omar_a_accent_dit_ailleurs_ne_ferme_pas()
        {
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil("Il a un chien et un chat.", "Il à un chien et un cha.",
            [
                E("Il à un chien et un cha.\n[DICTÉE AU CLAVIER : copie rendue]"),
                P("Erreur n°2 : tu avais écrit « cha »."),
                E("chat"),
                P("Super ! À toi : tu me dis quand tu es prêt."),
                E("il a fini"),
            ]));
        }

        private static readonly (string? Role, string? Contenu)[] N1EtN2 =
        [
            E("sac pot ru\nne cha\n[DICTÉE AU CLAVIER : copie rendue]"),
            P("Erreur n°1 : « ru »."), E("rue"),
            P("Erreur n°2 : « ne »."), E("nez"),
        ];

        [Theory]
        [InlineData("C'est corrigé ! On fait un jeu : quel animal miaule ?")]
        [InlineData("On lit : cha-peau. Quel animal commence par cha ?")]
        public void Omar_dictee7_n1_n2_puis_chat_a_une_devinette_ne_ferme_pas(string devinette)
        {
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, [.. N1EtN2, P(devinette), E("chat")]));
        }

        [Fact]
        public void Le_prof_cite_l_ecart_la_dictee_se_ferme()
        {
            // Mot-outil cité entre guillemets, puis tous les numéros d'un coup : la fermeture reste possible.
            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(D2, C2, [.. Chat2, P("Erreur n°2 : tu as écrit « et »."), E("est")]));
            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie,
                [N1EtN2[0], P("Il reste les erreurs n°1, n°2 et n°3 : réécris-les."), E("rue nez chat")]));
        }
    }
}
