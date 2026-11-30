using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #83 (Adam, CE1, 24/11/2026) : dictée « chat. noir. grand. petit. lit. », copie « au clavier / peti / li ».
    /// Aucun mot commun, donc pas de numéros au tableau ; le professeur a dit « Tu as bien écrit chat, noir et grand ».
    /// </summary>
    public class EcartsDicteeBilanSansNumerosTests
    {
        private const string Dicte = "chat. noir. grand. petit. lit.";

        [Fact]
        public void La_copie_d_Adam_dit_les_mots_absents_mal_ecrits_et_en_trop()
        {
            var bilan = EcartsDictee.BilanSansNumeros(Dicte, "au clavier\npeti\nli");

            Assert.NotNull(bilan);
            Assert.Contains("« chat noir grand » : absent de sa copie (oublié)", bilan);
            Assert.Contains("« petit » : mal écrit (« peti » — il manque la lettre « t » à la fin)", bilan);
            Assert.Contains("« lit » : mal écrit (« li » — il manque la lettre « t » à la fin)", bilan);
            Assert.Contains("« au clavier » : dans sa copie, mais pas dans la dictée", bilan);
            Assert.Contains("Bien écrits : aucun.", bilan);
            Assert.DoesNotContain(": bien écrit", bilan);
        }

        [Fact]
        public void Une_copie_vide_n_a_aucun_mot_bien_ecrit()
        {
            Assert.Contains("Bien écrits : aucun.", EcartsDictee.BilanSansNumeros(Dicte, "  "));
        }

        [Fact]
        public void Un_mot_juste_dans_une_copie_lointaine_est_seul_bien_ecrit()
        {
            // 1 mot commun sur 5 < 30 % : toujours pas de numéros.
            var bilan = EcartsDictee.BilanSansNumeros(Dicte, "au clavier\nchat");

            Assert.NotNull(bilan);
            Assert.Contains("« chat » : bien écrit", bilan);
            Assert.Contains("Bien écrits : « chat ».", bilan);
            Assert.Contains("« noir grand petit lit » : absent de sa copie (oublié)", bilan);
        }

        [Fact]
        public void Avec_des_numeros_le_bilan_ne_part_pas()
        {
            var copie = "chat noir grand peti li";

            Assert.NotNull(EcartsDictee.Marqueur(Dicte, copie));
            Assert.Null(EcartsDictee.BilanSansNumeros(Dicte, copie));
            Assert.Null(EcartsDictee.BilanSansNumeros(Dicte, "chat noir grand petit lit"));
        }

        [Fact]
        public void Sans_texte_dicte_rien()
        {
            Assert.Null(EcartsDictee.BilanSansNumeros("", "au clavier"));
        }
    }
}
