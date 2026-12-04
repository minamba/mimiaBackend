using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Builders;
using SchoolWebApp.Api.Controllers;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LE PROFESSEUR QUI SE FIGE (04/12/2026) : pendant un flux de réponse, le serveur envoie « : ping » à intervalle
    /// régulier, même quand le modèle ne produit rien ; le battement s'arrête quand l'action renvoie, sans rien
    /// écrire après le dernier événement.
    /// </summary>
    [Collection("BattementFluxSse")]
    public class BattementFluxSseTests
    {
        private static T Sans<T>() where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

        /// <summary>
        /// DÉLAIS COURTS (Min's, 04/12/2026) : le front affiche « Le professeur revient… » après 5 s sans un octet. Le
        /// battement doit donc partir au moins deux fois dans cette fenêtre, sinon une simple réflexion du modèle
        /// afficherait le bandeau.
        /// </summary>
        [Fact]
        public void Le_battement_part_toutes_les_2_secondes()
        {
            Assert.Equal(2, ConversationsController.BattementSecondes);
            Assert.True(ConversationsController.BattementSecondes * 2 < 5);
        }

        [Fact]
        public async Task Le_battement_part_pendant_le_silence_et_s_arrete_a_la_fin_de_l_action()
        {
            var periode = ConversationsController.BattementPeriode;
            ConversationsController.BattementPeriode = TimeSpan.FromMilliseconds(100);

            try
            {
                var controleur = new ConversationsController(
                    new Mock<IChatViewModelBuilder>().Object,
                    Sans<SchoolWebApp.Api.Workers.ReveilDocuments>(),
                    Sans<SchoolWebApp.Api.Services.ScanMobile.JetonsScanMobile>(),
                    NullLogger<ConversationsController>.Instance);

                var http = new DefaultHttpContext();
                var corps = new MemoryStream();
                http.Response.Body = corps;
                var action = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor());
                controleur.ControllerContext = new ControllerContext(action);

                var type = typeof(ConversationsController);
                var preparer = type.GetMethod("PreparerFluxSse", BindingFlags.NonPublic | BindingFlags.Instance)!;
                var ecrire = type.GetMethod("EcrireEvenementAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;

                var avant = new ActionExecutingContext(
                    action, new List<IFilterMetadata>(), new Dictionary<string, object?>(), controleur);

                await controleur.OnActionExecutionAsync(avant, async () =>
                {
                    preparer.Invoke(controleur, null);
                    await Task.Delay(450); // le modèle « réfléchit » : aucun fragment
                    await (Task)ecrire.Invoke(controleur, new object[] { new { type = "fin" } })!;
                    return new ActionExecutedContext(action, new List<IFilterMetadata>(), controleur);
                });

                var aLaFin = Encoding.UTF8.GetString(corps.ToArray());
                await Task.Delay(350); // plus rien ne doit s'écrire après l'action
                var plusTard = Encoding.UTF8.GetString(corps.ToArray());

                var battements = aLaFin.Split(": ping\n\n").Length - 1;
                Assert.True(battements >= 3, $"battements reçus pendant le silence : {battements}\n{aLaFin}");
                Assert.EndsWith("data: {\"type\":\"fin\"}\n\n", aLaFin);
                Assert.Equal(aLaFin, plusTard);
            }
            finally
            {
                ConversationsController.BattementPeriode = periode;
            }
        }
    }
}
