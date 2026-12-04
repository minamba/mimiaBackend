using SchoolWebApp.Api.Services;
using SchoolWebApp.Dal.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #135 (Adam, CE1, 04/12/2026, conversation 58, fil exact fil-ce1-conv58.txt) : dictée « loup. rat.
    /// dent. », copie au clavier « lou ra dent », Quitter dès l'erreur n°1. Aucune dictée en base, puis à la reprise
    /// « complète » après le seul « loup ». Cause : le filet d'archivage du départ (<c>ArchiverAbandonneeAsync</c>) ne
    /// gardait une copie clavier que si elle faisait 15 caractères ou plus (« lou ra dent » = 11) → aucune ligne en
    /// attente, donc aucun fait du serveur à la reprise. Le marqueur de l'écran prouve la copie : plus de seuil.
    /// </summary>
    public class Signalement135DicteeQuitteeTests
    {
        private const string Marqueur =
            "[DICTÉE AU CLAVIER : cette copie est celle que l’élève vient de rendre, tapée au clavier — tu l’as sous les yeux. Ne lui demande JAMAIS de photo : il n’a pas de cahier, il n’y a rien à photographier. Une fois les deux textes au tableau, tu reprends les erreurs DANS L’ORDRE DES NUMÉROS, en commençant par le 1.]";

        private const string Dicte = "loup.\nrat.\ndent.";
        private const string Copie = "lou ra dent";

        private static (string? Role, string? Contenu) P(string t) => ("assistant", t);
        private static (string? Role, string? Contenu) E(string t) => ("user", t);

        [Fact]
        public void Copie_clavier_exacte_du_fil_de_11_caracteres_est_gardee()
        {
            Assert.Equal("lou ra dent", DicteeRepository.TexteUtile("lou ra dent\n" + Marqueur));
        }

        [Theory]
        [InlineData("cha")]          // dictée d'un seul mot
        [InlineData("sa ne")]        // dictée de deux mots
        [InlineData("le chat dort")] // 12 caractères
        public void Copie_clavier_courte_est_gardee(string copie)
        {
            Assert.Equal(copie, DicteeRepository.TexteUtile(copie + "\n" + Marqueur));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   \n")]
        public void Copie_clavier_vide_reste_sans_archive(string copie)
        {
            Assert.Null(DicteeRepository.TexteUtile(copie + Marqueur));
        }

        [Fact]
        public void Copie_longue_inchangee()
        {
            const string copie = "Le chat noir dort dans son panier.";
            Assert.Equal(copie, DicteeRepository.TexteUtile(copie + "\n" + Marqueur));
        }

        // Une fois la ligne en attente créée (n° 18 ici), la reprise passe par le chemin de #133 : chaque mot encore
        // faux est redemandé, et « complète » n'arrive que quand loup ET rat sont réécrits.
        private static readonly (string? Role, string? Contenu) Accueil =
            P("[TABLEAU_EFFACE]\n\n[DICTEE_AU_TABLEAU]18[/DICTEE_AU_TABLEAU]\nOn finit d'abord la dictée loup, rat, dent. Essaie d'écrire « loup » en entier.");

        [Fact]
        public void Reprise_apres_loup_seul_la_dictee_n_est_pas_finie_et_rat_reste()
        {
            (string? Role, string? Contenu)[] fil = [E(Copie + "\n" + Marqueur), Accueil];
            Assert.False(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, [.. fil, E("loup")], dicteeId: 18));

            var corriges = EcartsDictee.CorrigesAuTour(Dicte, Copie, fil, "loup", 18);
            Assert.Equal(["loup"], corriges.Select(e => e.Dicte.TrimEnd('.')));

            var fait = EcartsDictee.FaitDesCorrigesAuTour(Dicte, Copie, corriges)!;
            Assert.Contains("n°1 (« loup »)", fait);
            Assert.Contains("Reprends au n°2", fait); // n°2 = « rat », le premier qui reste
            Assert.DoesNotContain("Il n'en reste aucun", fait);
        }

        [Fact]
        public void Reprise_loup_puis_rat_la_dictee_est_finie()
        {
            (string? Role, string? Contenu)[] fil =
            [
                E(Copie + "\n" + Marqueur), Accueil, E("loup"),
                P("Bravo Adam, « loup » est bien écrit ! Il reste « rat ». Essaie d'écrire « rat » en entier."),
                E("rat"),
            ];
            Assert.True(EcartsDictee.ToutCorrigeDansLeFil(Dicte, Copie, fil, dicteeId: 18));
        }
    }
}
