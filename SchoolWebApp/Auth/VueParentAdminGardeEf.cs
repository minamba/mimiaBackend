using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace SchoolWebApp.Api.Auth
{
    /// <summary>Levée quand une écriture en base est tentée pendant « Voir comme le parent ».</summary>
    public class VueAdminLectureSeuleException : InvalidOperationException
    {
        public VueAdminLectureSeuleException()
            : base("Vue parent admin : écriture en base refusée (lecture seule).") { }
    }

    /// <summary>
    /// « VOIR COMME LE PARENT » — LECTURE SEULE AU NIVEAU DE LA BASE (retour d'Omar, 09/12/2026).
    ///
    /// Le middleware refuse déjà tout ce qui n'est pas GET ; mais un GET peut écrire (ex. : le code de parrainage créé
    /// à la première lecture). Ce garde, branché sur le DbContext, refuse TOUTE écriture quand la requête en cours porte
    /// le claim <see cref="VueParentAdmin.ClaimAdmin"/> :
    /// - <c>SaveChanges</c> / <c>SaveChangesAsync</c> (le chemin de 99 % des écritures) ;
    /// - les commandes « sans lecture » d'EF : <c>ExecuteUpdate</c>, <c>ExecuteDelete</c>, <c>ExecuteSqlRaw</c>…
    ///   (EF les envoie en ExecuteNonQuery ; une lecture n'en envoie jamais).
    /// Hors requête HTTP (tâches de fond, démarrage), il n'y a pas d'utilisateur : rien n'est bloqué.
    /// Le middleware traduit l'exception en 403 <see cref="VueParentAdmin.CodeLectureSeule"/>.
    /// </summary>
    public class VueParentAdminGardeEf : ISaveChangesInterceptor, IDbCommandInterceptor
    {
        private readonly IHttpContextAccessor _http;

        public VueParentAdminGardeEf(IHttpContextAccessor http) => _http = http;

        private bool EnVueAdmin => _http.HttpContext?.User?.HasClaim(c => c.Type == VueParentAdmin.ClaimAdmin) == true;

        private void Verifier()
        {
            if (EnVueAdmin) throw new VueAdminLectureSeuleException();
        }

        public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            Verifier();
            return result;
        }

        public ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Verifier();
            return ValueTask.FromResult(result);
        }

        public InterceptionResult<int> NonQueryExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        {
            Verifier();
            return result;
        }

        public ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Verifier();
            return ValueTask.FromResult(result);
        }
    }
}
