using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #133 + #117 rouvert (Adam, CE1, 04/12/2026, conversation 58, fil exact fil-125-conv58.txt) : reprise de
    /// la dictée 6 (texte « chat. noir. grand. petit. lit. », copie « sak po » : aucun mot commun, pas de numéros au
    /// tableau). « On les reprend un par un » : « chat » validé, puis « noir grand petit lit » → « Il reste « chat » » ;
    /// la reprise ne finissait que si l'élève réécrivait les cinq mots dans un seul message, et la dictée restait
    /// « en attente » (#117). Causes : sans numéros, aucun mot ne s'accumulait (<see cref="EcartsDictee.Calculer"/> null) ;
    /// une réécriture de plusieurs mots ne comptait pas aux tours suivants ; le fil (depuis la copie du 24/11) s'arrêtait
    /// à la première autre dictée.
    /// </summary>
    public class Signalement133RepriseUnParUnTests
    {
        private const string Dicte = "chat.\nnoir.\ngrand.\npetit.\nlit.";
        private const string Copie = "sak po";

        private static (string? Role, string? Contenu) P(string t) => ("assistant", t);
        private static (string? Role, string? Contenu) E(string t) => ("user", t);

        // Le fil part de la copie (24/11) et traverse d'autres dictées avant la reprise du 04/12.
        private static readonly (string? Role, string? Contenu)[] Avant =
        [
            E("sak po\n[DICTÉE AU CLAVIER : copie rendue]"),
            P("Merci ! On corrigera ta dictée la prochaine fois.\n\n[FIN_SEANCE]"),
            P("[DICTEE]bol. tortue. sur. jupe. robe.[/DICTEE]\nÉcris les mots que je vais te dicter."),
            E("bol tortu sur jup robe\n[DICTÉE AU CLAVIER : copie rendue]"),
            P("Tu me réécris « tortue » ?"),
            E("tortue"),
        ];

        private static readonly (string? Role, string? Contenu) Accueil =
            P("[TABLEAU_EFFACE]\n\n\n[DICTEE_AU_TABLEAU]6[/DICTEE_AU_TABLEAU]\nD'accord Adam, on reprend la dictée du 24 novembre.\n\nSur ta copie, « sac » et « pot » ne sont pas là, et aucun des cinq mots qu'il fallait écrire n'y est encore : « chat », « noir », « grand », « petit », « lit ».\n\nOn les reprend un par un. Essaie d'écrire « chat » en entier.");

        private static readonly (string? Role, string? Contenu)[] Tours =
        [
            E("chat"),
            P("« chat » est bien écrit maintenant, bravo Adam !\n\nIl reste encore quatre mots à corriger : « noir », « grand », « petit » et « lit ». Essaie d'écrire « noir » en entier."),
            E("noir grand petit lit"),
        ];

        private static (string? Role, string? Contenu)[] Fil(params (string? Role, string? Contenu)[] suite) =>
            [.. Avant, Accueil, .. suite];

        [Fact]
        public void Fil_exact_chat_puis_noir_grand_petit_lit_la_dictee_est_corrigee()
        {
            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, Fil(Tours), dicteeId: 6));
        }

        [Fact]
        public void Apres_le_seul_chat_la_dictee_n_est_pas_finie()
        {
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, Fil(Tours[0]), dicteeId: 6));
        }

        [Fact]
        public void Sans_le_numero_de_la_reprise_le_fil_s_arrete_a_l_autre_dictee()
        {
            // Contre-cas de la lecture par morceaux : l'ancien comportement (arrêt à la [DICTEE] du 25/11) reste sans numéro.
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, Fil(Tours)));
        }

        [Fact]
        public void Au_tour_noir_grand_petit_lit_chat_reste_acquis_et_il_n_en_reste_aucun()
        {
            var fil = Fil(Tours[0], Tours[1]);
            var corriges = EcartsDictee.CorrigesAuTour(Dicte, Copie, fil, "noir grand petit lit", 6);
            Assert.Equal(["chat", "noir", "grand", "petit", "lit"], corriges.Select(e => e.Dicte));

            var fait = EcartsDictee.FaitDesCorrigesAuTour(Dicte, Copie, corriges);
            Assert.NotNull(fait);
            Assert.Contains("« chat »", fait);
            Assert.Contains("Il n'en reste aucun", fait);
            Assert.DoesNotContain("n°", fait); // pas de numéros au tableau : on parle des mots
        }

        [Fact]
        public void Au_tour_noir_grand_il_reste_petit_et_lit_seulement()
        {
            var corriges = EcartsDictee.CorrigesAuTour(Dicte, Copie, Fil(Tours[0], Tours[1]), "noir grand", 6);
            var fait = EcartsDictee.FaitDesCorrigesAuTour(Dicte, Copie, corriges)!;
            Assert.Contains("SEULEMENT ceux-là : « petit », « lit ».", fait);
            Assert.Contains("Reprends par « petit »", fait);
            Assert.Contains("« chat », « noir », « grand »", fait);
        }

        [Fact]
        public void Pendant_une_autre_dictee_au_tableau_ses_mots_ne_comptent_pas()
        {
            var fil = Fil(
                E("chat"),
                P("[TABLEAU_EFFACE]\n[DICTEE_AU_TABLEAU]7[/DICTEE_AU_TABLEAU]\nOn reprend une autre dictée. Tu me réécris « noir » ?"),
                E("noir grand petit lit"));
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, fil, dicteeId: 6));
            Assert.Equal(["chat"], EcartsDictee.DejaCorrigesDansLeFil(Dicte, Copie, fil, 6).Select(e => e.Dicte));
        }

        [Fact]
        public void Apres_une_nouvelle_dictee_ses_mots_ne_comptent_pas_puis_la_reprise_rouvre_la_lecture()
        {
            var nouvelle = P("[DICTEE]chat. noir. grand. petit. lit.[/DICTEE]\nÉcris les mots.");
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie,
                Fil(E("chat"), nouvelle, P("Tu me réécris « noir » ?"), E("noir grand petit lit")), dicteeId: 6));

            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie,
                Fil(E("chat"), nouvelle, E("noir grand petit lit"), Accueil, E("noir grand petit lit")), dicteeId: 6));
        }

        [Fact]
        public void Strict_un_mot_dicte_en_reponse_a_une_autre_question_ne_ferme_rien()
        {
            var fil = Fil(E("chat"), P("Quel animal aboie ?"), E("noir grand petit lit"));
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, fil, dicteeId: 6));
        }

        [Fact]
        public void Strict_une_question_faite_des_mots_dictes_ne_compte_pas()
        {
            var fil = Fil(E("chat"), Tours[1], E("noir grand petit lit ?"));
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, fil, dicteeId: 6));
        }

        [Fact]
        public void Un_mot_encore_faux_dans_la_reecriture_reste_a_reecrire()
        {
            var fil = Fil(E("chat"), Tours[1], E("noir gran petit lit"));
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, fil, dicteeId: 6));
            Assert.DoesNotContain("grand", EcartsDictee.DejaCorrigesDansLeFil(Dicte, Copie, fil, 6).Select(e => e.Dicte));
        }

        [Fact]
        public void Generique_dictee_numerotee_plusieurs_mots_reecrits_d_un_coup_comptent_au_tour_suivant()
        {
            // Même motif avec des numéros au tableau : « sac rue nez chat » (4 mots) ne comptait qu'au tour même.
            const string dicte = "sac. pot. rue. nez. chat.";
            const string copie = "sa pot ru ne cha";
            (string? Role, string? Contenu)[] fil =
            [
                E(copie + "\n[DICTÉE AU CLAVIER : copie rendue]"),
                P("Erreur n°1 : « sa ». Tu me réécris « sac » ?"),
                E("sac rue nez chat"),
            ];
            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(dicte, copie, fil));
            Assert.Equal(4, EcartsDictee.DejaCorrigesDansLeFil(dicte, copie, fil).Count);
        }

        // ── Contrôle d'Ismail (G1/G2) : dictée-PHRASE sans numéros, le prof cite la phrase ou un GROUPE de mots ──
        private const string Phrase = "Le chat dort dans son panier.";
        private const string CopiePhrase = "lo sa dor";
        private static readonly (string? Role, string? Contenu) CopieClavier = E(CopiePhrase + "\n[DICTÉE AU CLAVIER : copie]");

        [Fact]
        public void G1_phrase_entiere_citee_en_bloc_le_fait_du_tour_et_la_cloture_sont_d_accord()
        {
            var fil = new List<(string? Role, string? Contenu)>
            {
                CopieClavier,
                P("[TABLEAU_EFFACE]\n[DICTEE_AU_TABLEAU]9[/DICTEE_AU_TABLEAU]\nOn reprend ta dictée. Réécris toute la phrase : « Le chat dort dans son panier »."),
            };
            var fait = EcartsDictee.FaitDesCorrigesAuTour(Phrase, CopiePhrase,
                EcartsDictee.CorrigesAuTour(Phrase, CopiePhrase, fil, Phrase, 9));
            Assert.Contains("Il n'en reste aucun", fait);

            fil.Add(E(Phrase));
            fil.Add(P("Bravo, toute ta phrase est juste !"));
            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(Phrase, CopiePhrase, fil, 9));
            Assert.Equal(6, EcartsDictee.DejaCorrigesDansLeFil(Phrase, CopiePhrase, fil, 9).Count);
        }

        [Fact]
        public void G2_groupe_cite_entre_guillemets_compte_meme_sans_le_tableau_dans_le_message()
        {
            (string? Role, string? Contenu)[] fil =
            [
                CopieClavier,
                P("[DICTEE_AU_TABLEAU]9[/DICTEE_AU_TABLEAU]\nCommence par « le chat dort »."),
                E("le chat dort"),
                P("Bravo ! Maintenant « dans son panier »."),   // (b) : 3 mots consécutifs de la dictée
                E("dans son panier"),
            ];
            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(Phrase, CopiePhrase, fil, 9));
            // Sans numéro de reprise, la règle (b) seule suffit aussi.
            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(Phrase, CopiePhrase,
                [CopieClavier, P("Réécris « le chat dort dans son panier »."), E(Phrase)]));
        }

        [Fact]
        public void Contre_cas_question_sans_citation_ni_tableau_ne_compte_pas()
        {
            // N6 d'Ismail : « Quel animal aboie ? » puis les mots dictés → rien de plus que « chat ».
            var fil = Fil(E("chat"), P("Quel animal aboie ?"), E("noir grand petit lit"));
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, fil, dicteeId: 6));
            Assert.Equal(["chat"], EcartsDictee.DejaCorrigesDansLeFil(Dicte, Copie, fil, 6).Select(e => e.Dicte));
            // Un seul mot cité hors écart, ou un groupe qui n'est pas dans la dictée : rien.
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Phrase, CopiePhrase,
                [CopieClavier, P("Écris « le chien dort »."), E(Phrase)]));
        }
    }
}
