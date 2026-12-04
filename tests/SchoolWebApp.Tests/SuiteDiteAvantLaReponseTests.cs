using SchoolWebApp.Api.Services.Voix;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Conversation 67 (espagnol, 29/11/2026, retour d'une maman) : écarts RÉELS relevés en base entre la dernière
    /// réponse de Lucía et le message suivant de l'élève (dit au micro). Les trois premiers ont commencé avant que
    /// la réponse existe ; les autres sont de vraies réponses, qui ne doivent RIEN recevoir.
    /// </summary>
    public class SuiteDiteAvantLaReponseTests
    {
        private static readonly DateTime Prof = new(2026, 11, 29, 18, 29, 28, 875, DateTimeKind.Utc);

        private static List<(string Role, string? Contenu, DateTime Le)> Fil(string? eleveAvant = "Yochino. Tout. Tines. Elle. Tu ni.") =>
        [
            ("assistant", "Conjugue TENER au présent.", Prof.AddSeconds(-60)),
            ("user", eleveAvant, Prof.AddSeconds(-6)),
            ("assistant", "Tu peux me les taper au clavier, les trois formes ?", Prof),
        ];

        [Theory]
        // 11845 : +1,0 s ; 11849 : +2,2 s ; 11882 : +4,9 s (61 caractères dits).
        [InlineData("Oui, je peux. Écrit.", 1.0)]
        [InlineData("Mais c'est pas… Arrête de t'énerver comme ça.", 2.2)]
        [InlineData("Est-ce qu'on peut faire jusqu'à nous, vous et il au pluriel ?", 4.9)]
        public void Une_suite_dite_avant_la_reponse_recoit_le_fait(string dit, double secondes)
        {
            var fait = SuiteDiteAvantLaReponse.Fait(true, Fil(), dit, Prof.AddSeconds(secondes));

            Assert.NotNull(fait);
            Assert.Contains("DIT PENDANT QUE TU RÉPONDAIS", fait);
            Assert.Contains("« Yochino. Tout. Tines. Elle. Tu ni. »", fait);
        }

        [Theory]
        // 11857 « OK. » +6,5 s ; 11936 « estan » +6,4 s ; 11902 « son » +13,0 s ; 11851 « Tu tapes. » +2,9 s
        // (bord : 9 caractères, 0,6 s de parole + 1,5 s de marge = 2,1 s) ; 11938, 281 caractères à +22,8 s (plafond).
        [InlineData("OK.", 6.5)]
        [InlineData("estan", 6.4)]
        [InlineData("son", 13.0)]
        [InlineData("Tu tapes.", 2.9)]
        [InlineData("Je ne sais pas. Tu peux faire un effort ? Mais laisse-moi, c'est mal. Ça doit commencer par estarois, Naïe, commence au moins le début. Non mais c'est que le versaire, c'est une exception. Maintenant, justement, je travaille. C'est examus. Non, je veux voir les verbes pronominaux.", 22.8)]
        public void Une_vraie_reponse_ne_recoit_rien(string dit, double secondes)
        {
            Assert.Null(SuiteDiteAvantLaReponse.Fait(true, Fil(), dit, Prof.AddSeconds(secondes)));
        }

        [Fact]
        public void Un_message_tape_ne_recoit_rien()
        {
            Assert.Null(SuiteDiteAvantLaReponse.Fait(false, Fil(), "Oui, je peux. Écrit.", Prof.AddSeconds(1)));
        }

        [Fact]
        public void Sans_reponse_du_professeur_juste_avant_rien()
        {
            var fil = Fil();
            fil.RemoveAt(fil.Count - 1);

            Assert.Null(SuiteDiteAvantLaReponse.Fait(true, fil, "Oui, je peux. Écrit.", Prof.AddSeconds(1)));
        }

        [Fact]
        public void Sans_message_eleve_avant_la_reponse_rien()
        {
            Assert.Null(SuiteDiteAvantLaReponse.Fait(true, Fil(eleveAvant: " "), "Oui, je peux. Écrit.", Prof.AddSeconds(1)));
        }

        [Fact]
        public void Une_horloge_qui_recule_ne_pose_rien()
        {
            Assert.Null(SuiteDiteAvantLaReponse.Fait(true, Fil(), "Oui.", Prof.AddSeconds(-1)));
        }

        [Fact]
        public void L_extrait_du_message_d_avant_est_borne()
        {
            var long_ = new string('a', 200);
            var fait = SuiteDiteAvantLaReponse.Fait(true, Fil(long_), "Oui, je peux.", Prof.AddSeconds(1))!;

            Assert.Contains(new string('a', 80) + "…", fait);
            Assert.DoesNotContain(new string('a', 81), fait);
        }
    }
}
