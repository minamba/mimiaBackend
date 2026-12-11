using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Core.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;
using SchoolWebApp.IdentityServer.Controllers;

namespace SchoolWebApp.IdentityServer.Helpers
{
    /// <summary>
    /// JOURNAL DES REFUS DU FORMULAIRE D'INSCRIPTION (11/12/2026) : un jeton anti-falsification refusé (page restée
    /// ouverte trop longtemps, cookie bloqué…) renvoie un 400 AVANT d'entrer dans l'action, sans aucune trace utile.
    /// Ce filtre tourne même quand l'autorisation a court-circuité l'action et écrit une ligne neutre, sans aucune donnée.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class JournaliserRefusAntiforgeryAttribute : Attribute, IAlwaysRunResultFilter
    {
        public void OnResultExecuting(ResultExecutingContext context)
        {
            if (context.Result is not IAntiforgeryValidationFailedResult) return;

            context.HttpContext.RequestServices.GetRequiredService<ILogger<AccountController>>()
                .LogInformation("Inscription refusee : jeton anti-falsification invalide ou absent (400).");
        }

        public void OnResultExecuted(ResultExecutedContext context) { }
    }
}
