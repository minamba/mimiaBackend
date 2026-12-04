using System.Reflection;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #120 ROUVERT (retest lot 17 d'Adam, 04/12/2026) : deux au revoir de suite quand l'élève répond dans les
    /// 90 dernières secondes. Cas figés = messages EXACTS des fils fil-retest17-5e.txt et fil-retest17-3e.txt
    /// (heures UTC de la base), annonce « fin-imminente » à 3 s de la fin.
    /// </summary>
    public class Signalement120BilanDejaFaitTests
    {
        private static readonly DateTime Jour = new(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);

        private static Message M(string role, string contenu, string heure) => new()
        {
            Role = role,
            Contenu = contenu,
            DateCreation = Jour + TimeSpan.Parse(heure),
        };

        // 5e, élève 31 : réponse envoyée à 65 s de la fin (06:10:24) → fin à 06:11:29, fin-imminente à 06:11:26.
        private static List<Message> Fil5e() =>
        [
            M("assistant", "Oui, \"ve a su amigo Pablo\" — c'est bien Pablo qu'il voit, bien joué Adam !\n\nOn continue : est-ce que Juan rentre seul à la maison, ou avec quelqu'un ?", "06:08:41"),
            M("user", "Il rentre avec Pablo.", "06:10:24"),
            M("assistant", "¡Muy bien, Adam! \"Vuelven a casa juntos\" — c'est bien avec Pablo qu'il rentre, bravo !\n\n"
                + "On va s'arrêter là pour aujourd'hui. On a bien avancé : tu as compris toute l'histoire de Juan au marché, "
                + "et tu as aussi très bien expliqué la différence entre ser et estar avec tes propres exemples. La prochaine "
                + "fois, on reprendra \"estar + gerundio\" pour dire \"elle est en train de parler\".", "06:10:27"),
        ];

        // 3e, élève 33 : réponse à 87 s de la fin (06:27:16) → fin à 06:28:43, fin-imminente à 06:28:40.
        private static List<Message> Fil3e() =>
        [
            M("assistant", "[ES]No pasa nada, Adam, vamos a escucharla otra vez con calma.[/ES]\n\n[ES]carro[/ES]", "06:22:31"),
            M("user", "Sábado y película.", "06:27:16"),
            M("assistant", "\n\n[ES]¡Muy bien, Adam! \"Sábado\" y \"película\", con sus acentos, ahora están perfectos.[/ES]\n\n"
                + "[ES]Se acaba el tiempo por hoy. Hemos trabajado bien la comprensión oral con la historia de Ana, que "
                + "entendiste perfectamente, y corregiste tú mismo los acentos de \"sábado\" y \"película\". La próxima vez "
                + "seguimos con la pronunciación de \"carro\".[/ES]", "06:27:27"),
        ];

        private static DateTime A(string heure) => Jour + TimeSpan.Parse(heure);

        [Fact]
        public void Cas_fige_5e_fin_imminente_devient_silencieuse() =>
            Assert.True(BilanDejaFait.Avant(Fil5e(), TypeAccueil.FinImminente, A("06:11:26")));

        [Fact]
        public void Cas_fige_3e_espagnol_fin_imminente_devient_silencieuse() =>
            Assert.True(BilanDejaFait.Avant(Fil3e(), TypeAccueil.FinImminente, A("06:28:40")));

        [Fact]
        public void Cas_fige_annonce_fin_a_zero_aussi() =>
            Assert.True(BilanDejaFait.Avant(Fil3e(), TypeAccueil.FinSeance, A("06:28:43")));

        [Fact]
        public void Eleve_ecrit_avant_la_derniere_ligne_droite_annonce_normale()
        {
            // Message de l'élève 95 s avant la fin : le tour n'a pas reçu « fais le bilan ».
            var fil = Fil5e();
            fil[1].DateCreation = A("06:09:54");
            Assert.False(BilanDejaFait.Avant(fil, TypeAccueil.FinImminente, A("06:11:26")));
        }

        [Theory]
        [InlineData("Bravo ! Il nous reste peu de temps : quel est le contraire de « grand » ?")]
        [InlineData("[ES]¡Muy bien! ¿Te acuerdas de cuáles eran?[/ES]")]
        [InlineData("Très bien. Tu veux qu'on regarde « está » ? »")]
        public void Reponse_qui_finit_par_une_question_annonce_normale(string reponse)
        {
            var fil = Fil5e();
            fil[2].Contenu = reponse;
            Assert.False(BilanDejaFait.Avant(fil, TypeAccueil.FinImminente, A("06:11:26")));
        }

        [Fact]
        public void Question_dans_le_tableau_seulement_ne_compte_pas()
        {
            var fil = Fil5e();
            fil[2].Contenu += "\n\n[ARDOISE]\n¿Dónde está Juan?\n[/ARDOISE]";
            Assert.True(BilanDejaFait.Avant(fil, TypeAccueil.FinImminente, A("06:11:26")));
        }

        [Fact]
        public void Dernier_message_de_l_eleve_annonce_normale()
        {
            var fil = Fil5e();
            fil.Add(M("user", "Merci !", "06:11:00"));
            Assert.False(BilanDejaFait.Avant(fil, TypeAccueil.FinImminente, A("06:11:26")));
        }

        [Theory]
        [InlineData(TypeAccueil.FinProche)]
        [InlineData(TypeAccueil.ClotureForcee)]
        [InlineData(TypeAccueil.ClotureProche)]
        [InlineData(TypeAccueil.CopieAttendue)]
        [InlineData(TypeAccueil.FinSeanceSilencieuse)]
        [InlineData(TypeAccueil.Aucun)]
        public void Autres_annonces_jamais(TypeAccueil annonce) =>
            Assert.False(BilanDejaFait.Avant(Fil5e(), annonce, A("06:11:26")));

        [Fact]
        public void Evaluation_ouverte_annonce_normale()
        {
            var fil = Fil5e();
            fil.Insert(0, M("assistant", "[DEBUT_EVALUATION] Question 1 : …", "06:05:00"));
            Assert.False(BilanDejaFait.Avant(fil, TypeAccueil.FinImminente, A("06:11:26")));
        }

        [Fact]
        public void Historique_trop_court_rien() =>
            Assert.False(BilanDejaFait.Avant([M("assistant", "Bonjour !", "06:10:00")], TypeAccueil.FinImminente, A("06:11:26")));

        [Fact]
        public void Seuils_jumeaux_du_prompt()
        {
            int Const(string nom) => (int)typeof(PromptsPedagogiques)
                .GetField(nom, BindingFlags.NonPublic | BindingFlags.Static)!.GetRawConstantValue()!;

            Assert.Equal(Const("DerniereLigneDroite"), BilanDejaFait.DerniereLigneDroite);
            Assert.Equal(Const("DernierSouffle"), BilanDejaFait.DernierSouffle);
        }
    }
}
