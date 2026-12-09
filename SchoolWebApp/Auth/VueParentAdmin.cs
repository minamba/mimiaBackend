using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Api.Auth
{
    /// <summary>
    /// « VOIR COMME LE PARENT » (Min's, 09/12/2026) : un administrateur ouvre l'espace d'un parent, tel que ce parent
    /// le voit, pour déboguer son compte.
    ///
    /// POURQUOI PAS UNE SESSION AU NOM DU PARENT
    /// ----------------------------------------
    /// Le serveur d'identité n'est pas touché : aucun mot de passe du parent, aucun jeton émis à son nom. L'admin
    /// garde SON jeton (Authorization: Bearer …) et y joint un BILLET signé par l'API (en-tête <see cref="EnTete"/>),
    /// qui dit « cet admin regarde ce parent, jusqu'à telle heure ». Le billet ne vaut rien seul : il est lié au `sub`
    /// de l'admin qui l'a demandé, et ce `sub` doit porter le rôle Admin à CHAQUE requête.
    ///
    /// COMMENT LE RESTE DU CODE N'Y VOIT QUE DU FEU
    /// -------------------------------------------
    /// Juste après l'authentification, le middleware remplace l'identité de la requête par celle du parent (même `sub`,
    /// même e-mail, mêmes prénom/nom que son compte), exactement comme le fait déjà la session enfant
    /// (<see cref="AuthentificationEleve"/>). Tous les contrôles d'appartenance existants marchent tels quels, et
    /// l'identité remplacée ne porte PAS le rôle Admin : les écrans d'administration sont fermés pendant la visite.
    ///
    /// LECTURE SEULE, CÔTÉ SERVEUR
    /// --------------------------
    /// Toute requête qui n'est pas GET/HEAD/OPTIONS est refusée (403, code <see cref="CodeLectureSeule"/>) : lancer un
    /// cours, payer, modifier un profil ou un enfant, supprimer, donner un avis… rien ne part. Et la venue du parent
    /// n'est pas notée (<see cref="SchoolWebApp.Api.Utils.ICurrentUserAccessor.VueAdmin"/>).
    /// </summary>
    public static class VueParentAdmin
    {
        /// <summary>L'en-tête qui porte le billet.</summary>
        public const string EnTete = "X-Vue-Parent";

        /// <summary>Claim posé sur l'identité remplacée : le `sub` de l'admin qui regarde.</summary>
        public const string ClaimAdmin = "vue_admin_par";

        /// <summary>Code des refus d'écriture, lu par le front pour afficher le message dans le bandeau.</summary>
        public const string CodeLectureSeule = "VUE_ADMIN_LECTURE_SEULE";

        /// <summary>Code d'un billet périmé ou invalide : le front quitte le mode.</summary>
        public const string CodeBilletInvalide = "VUE_ADMIN_INVALIDE";

        /// <summary>Durée de vie d'un billet : courte, on en redemande un en recliquant.</summary>
        public static readonly TimeSpan Duree = TimeSpan.FromHours(1);

        private const string But = "SchoolWebApp.VueParentAdmin.v1";

        public static ITimeLimitedDataProtector Protecteur(IDataProtectionProvider fournisseur) =>
            fournisseur.CreateProtector(But).ToTimeLimitedDataProtector();

        /// <summary>Le billet : « sub de l'admin | id du parent », signé, chiffré et daté par la protection de données.</summary>
        public static string Emettre(IDataProtectionProvider fournisseur, string adminSub, int parentId, DateTimeOffset expire) =>
            Protecteur(fournisseur).Protect($"{adminSub}|{parentId}", expire);

        /// <summary>Lit un billet ; null s'il est faux, périmé ou mal formé.</summary>
        public static (string AdminSub, int ParentId)? Lire(IDataProtectionProvider fournisseur, string billet)
        {
            try
            {
                var clair = Protecteur(fournisseur).Unprotect(billet, out _);
                var morceaux = clair.Split('|');
                if (morceaux.Length != 2 || morceaux[0].Length == 0) return null;
                return int.TryParse(morceaux[1], out var id) ? (morceaux[0], id) : null;
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                return null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        public static bool EstAdmin(ClaimsPrincipal? qui) =>
            qui is not null && (qui.HasClaim("role", "Admin") || qui.IsInRole("Admin"));

        public static string? Sub(ClaimsPrincipal? qui) =>
            qui?.FindFirst("sub")?.Value ?? qui?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        /// <summary>« jean.dupont@exemple.fr » → « je…t@exemple.fr » : assez pour reconnaître, pas pour recopier.</summary>
        public static string? MasquerMail(string? mail)
        {
            if (string.IsNullOrWhiteSpace(mail)) return null;
            var arobase = mail.IndexOf('@');
            if (arobase <= 0) return "…";
            var local = mail[..arobase];
            var debut = local.Length <= 2 ? local[..1] : local[..2];
            var fin = local.Length > 3 ? local[^1..] : string.Empty;
            return $"{debut}…{fin}{mail[arobase..]}";
        }

        public static bool EstLecture(string methode) =>
            HttpMethods.IsGet(methode) || HttpMethods.IsHead(methode) || HttpMethods.IsOptions(methode);
    }

    /// <summary>
    /// Remplace l'identité de l'admin par celle du parent regardé, et refuse toute écriture.
    /// Placé entre UseAuthentication et UseAuthorization (voir Program.cs).
    /// </summary>
    public class VueParentAdminMiddleware
    {
        private readonly RequestDelegate _suivant;
        private readonly ILogger<VueParentAdminMiddleware> _logger;

        public VueParentAdminMiddleware(RequestDelegate suivant, ILogger<VueParentAdminMiddleware> logger)
        {
            _suivant = suivant;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext contexte, IDataProtectionProvider protection, IParentService parents)
        {
            var billet = contexte.Request.Headers[VueParentAdmin.EnTete].ToString();
            if (string.IsNullOrWhiteSpace(billet))
            {
                await _suivant(contexte);
                return;
            }

            // Préflight CORS : rien à vérifier, le navigateur n'envoie pas encore le jeton.
            if (HttpMethods.IsOptions(contexte.Request.Method))
            {
                await _suivant(contexte);
                return;
            }

            var admin = contexte.User;
            var adminSub = VueParentAdmin.Sub(admin);
            var lu = VueParentAdmin.Lire(protection, billet.Trim());

            // Le billet n'ouvre rien seul : il faut un admin authentifié, le MÊME que celui qui l'a reçu.
            // Une session enfant (`Authorization: Eleve …`) n'a pas le rôle Admin : refusée ici aussi.
            if (admin?.Identity?.IsAuthenticated != true || !VueParentAdmin.EstAdmin(admin)
                || lu is null || adminSub is null || !string.Equals(lu.Value.AdminSub, adminSub, StringComparison.Ordinal))
            {
                _logger.LogWarning("Vue parent admin : billet refuse ({Chemin}).", contexte.Request.Path);
                await Refuser(contexte, VueParentAdmin.CodeBilletInvalide,
                    "Mode admin terminé ou expiré : revenez à la liste et recliquez sur « Voir comme le parent ».");
                return;
            }

            var parent = await parents.GetParentByIdAsync(lu.Value.ParentId);
            if (parent is null || string.IsNullOrEmpty(parent.IdentityUserId))
            {
                await Refuser(contexte, VueParentAdmin.CodeBilletInvalide, "Ce compte parent n'existe plus.");
                return;
            }

            if (!VueParentAdmin.EstLecture(contexte.Request.Method))
            {
                _logger.LogWarning(
                    "Vue parent admin : ecriture bloquee {Methode} {Chemin} (admin {AdminSub}, parent {ParentId}).",
                    contexte.Request.Method, contexte.Request.Path, adminSub, parent.Id);
                await Refuser(contexte, VueParentAdmin.CodeLectureSeule,
                    "Mode admin en lecture seule : cette action n'a pas été faite sur le compte du parent.");
                return;
            }

            var claims = new List<Claim>
            {
                new("sub", parent.IdentityUserId),
                new(VueParentAdmin.ClaimAdmin, adminSub),
            };
            if (!string.IsNullOrWhiteSpace(parent.Mail)) claims.Add(new Claim("email", parent.Mail));
            if (!string.IsNullOrWhiteSpace(parent.Prenom)) claims.Add(new Claim("given_name", parent.Prenom));
            if (!string.IsNullOrWhiteSpace(parent.Nom)) claims.Add(new Claim("family_name", parent.Nom));

            contexte.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "VueParentAdmin", "email", "role"));

            try
            {
                await _suivant(contexte);
            }
            catch (VueAdminLectureSeuleException)
            {
                // Un GET qui voulait écrire (garde EF, VueParentAdminGardeEf) : rien n'a été enregistré.
                _logger.LogWarning(
                    "Vue parent admin : ecriture en base bloquee sur GET {Chemin} (admin {AdminSub}, parent {ParentId}).",
                    contexte.Request.Path, adminSub, parent.Id);
                if (contexte.Response.HasStarted) throw;
                contexte.Response.Clear();
                await Refuser(contexte, VueParentAdmin.CodeLectureSeule,
                    "Mode admin en lecture seule : cette page voulait enregistrer quelque chose, rien n'a été fait.");
            }
        }

        private static async Task Refuser(HttpContext contexte, string code, string message)
        {
            contexte.Response.StatusCode = StatusCodes.Status403Forbidden;
            contexte.Response.ContentType = "application/json; charset=utf-8";
            await contexte.Response.WriteAsync(JsonSerializer.Serialize(new { code, message }));
        }
    }
}
