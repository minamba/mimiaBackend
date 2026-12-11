using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.IdentityServer.Data;
using SchoolWebApp.IdentityServer.Helpers;
using SchoolWebApp.IdentityServer.Models;
using SchoolWebApp.IdentityServer.Services;

namespace SchoolWebApp.IdentityServer.Controllers
{
    /// <summary>
    /// Pages de connexion / inscription hébergées par le serveur d'identité.
    /// La SPA React n'affiche pas ces écrans : elle redirige vers /connect/authorize,
    /// qui aboutit ici quand l'utilisateur n'est pas encore authentifié.
    /// </summary>
    [Route("[controller]/[action]")]
    public class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IConfiguration _configuration;
        private readonly IServiceEmail _email;
        private readonly IModeTestService _modeTest;
        private readonly IBannissementService _bannissements;
        private readonly ILogger<AccountController> _logger;

        public AccountController(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            IConfiguration configuration,
            IServiceEmail email,
            IModeTestService modeTest,
            IBannissementService bannissements,
            ILogger<AccountController> logger)
        {
            _userManager = userManager ?? throw new ArgumentNullException(nameof(userManager));
            _signInManager = signInManager ?? throw new ArgumentNullException(nameof(signInManager));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _email = email ?? throw new ArgumentNullException(nameof(email));
            _modeTest = modeTest ?? throw new ArgumentNullException(nameof(modeTest));
            _bannissements = bannissements
                ?? throw new ArgumentNullException(nameof(bannissements));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        // ------------------------------------------------------------------
        // Connexion par email / mot de passe
        // ------------------------------------------------------------------
        [HttpGet]
        public async Task<IActionResult> Login(string? returnUrl = null)
        {
            return View(new LoginViewModel
            {
                ReturnUrl = returnUrl,
                FournisseursExternes = await FournisseursExternesAsync()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            model.FournisseursExternes = await FournisseursExternesAsync();

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // Le compte de démonstration éteint se comporte comme un compte
            // INEXISTANT — pas comme un compte verrouillé. Dire « ce compte est
            // désactivé » confirmerait qu'il existe, et donnerait à qui cherche
            // une adresse valide sur laquelle s'acharner.
            //
            // Vérifié AVANT l'appel à Identity : passer par la vérification du
            // mot de passe incrémenterait son compteur de tentatives, et un
            // compte éteint finirait verrouillé pour de bon.
            // LA MAINTENANCE REFUSE, ELLE NE SE CONTENTE PAS DE CACHER.
            //
            // Le rideau du site n'est qu'un affichage : il masque les écrans,
            // l'API répond toujours derrière. Ici, c'est un vrai refus — sans
            // jeton, aucune session ne s'ouvre, et le rideau ne se contourne
            // plus en tapant une adresse à la main.
            //
            // Vérifié AVANT le mot de passe, pour la même raison que le compte
            // de démonstration juste en dessous : passer par Identity
            // incrémenterait le compteur de tentatives, et un parent qui
            // insiste pendant une maintenance verrouillerait son propre compte
            // pour un quart d'heure — après la fin des travaux.
            // LE BANNISSEMENT EST VÉRIFIÉ AVANT LE MOT DE PASSE.
            //
            // Pour la même raison que la maintenance et le compte de
            // démonstration juste en dessous : passer par Identity
            // incrémenterait le compteur de tentatives, et quelqu'un qui
            // insiste verrouillerait un compte qu'on voudra peut-être
            // rouvrir demain.
            //
            // LE MESSAGE NE DIT PAS « BANNI », et ce n'est pas de la
            // pudeur : l'annoncer confirmerait que l'adresse existe, et
            // donnerait à qui cherche une cible valide. Il invite à écrire
            // au support, seul chemin qui mène à une décision humaine.
            if (await _bannissements.EstBanniAsync(model.Email))
            {
                _logger.LogWarning("Connexion refusee : adresse bannie.");

                ModelState.AddModelError(string.Empty,
                    "Ce compte n'est plus accessible. Si vous pensez qu'il s'agit "
                    + "d'une erreur, écrivez-nous depuis la page Contact.");

                return View(model);
            }

            if (await MaintenanceBloqueAsync(model.Email))
            {
                _logger.LogInformation(
                    "Connexion refusee : le site est en maintenance.");

                ModelState.AddModelError(string.Empty,
                    "Le site est actuellement en maintenance. La connexion est momentanement "
                    + "impossible, revenez dans quelques minutes.");

                return View(model);
            }

            if (await EstCompteTestEteintAsync(model.Email))
            {
                _logger.LogInformation(
                    "Connexion refusee : le compte de demonstration est desactive.");

                ModelState.AddModelError(string.Empty, "Adresse e-mail ou mot de passe incorrect.");
                return View(model);
            }

            var result = await _signInManager.PasswordSignInAsync(
                model.Email, model.Password, model.RememberMe, lockoutOnFailure: true);

            if (result.Succeeded)
            {
                _logger.LogInformation("Connexion réussie pour {Email}.", MasquerAdresse(model.Email));
                return RedirectToLocalOrHome(model.ReturnUrl);
            }

            if (result.IsLockedOut)
            {
                ModelState.AddModelError(string.Empty,
                    "Ce compte est temporairement verrouillé suite à plusieurs tentatives échouées. Réessayez dans 15 minutes.");
                return View(model);
            }

            // ADRESSE NON CONFIRMÉE : on le DIT, contrairement au reste.
            //
            // Ailleurs on reste volontairement vague pour ne pas révéler
            // quelles adresses sont inscrites. Ici c'est différent : le mot de
            // passe vient d'être vérifié et il est bon — la personne EST le
            // titulaire du compte. Lui répondre « email ou mot de passe
            // incorrect » l'enverrait changer un mot de passe qui n'a rien,
            // encore et encore, sans jamais deviner qu'il manque un clic dans
            // sa boîte mail.
            if (result.IsNotAllowed)
            {
                _logger.LogInformation(
                    "Connexion refusee : adresse non confirmee pour {Email}.", MasquerAdresse(model.Email));

                return RedirectToAction(nameof(ConfirmezVotreAdresse), new
                {
                    mail = model.Email,
                    returnUrl = model.ReturnUrl,
                });
            }

            // Message volontairement générique : ne pas révéler si l'email existe.
            ModelState.AddModelError(string.Empty, "Email ou mot de passe incorrect.");
            return View(model);
        }

        // ------------------------------------------------------------------
        // Inscription
        // ------------------------------------------------------------------
        /// <summary>
        /// EN ACCÈS PRIVÉ, L'INSCRIPTION EST FERMÉE — POUR DE BON.
        ///
        /// Le mode test ne faisait que MASQUER le lien « Créer un compte
        /// parent » sur la page de connexion. Le formulaire, lui, répondait
        /// toujours : taper l'adresse suffisait à créer un compte pendant une
        /// bêta censée être fermée. Un lien caché n'a jamais fermé une porte.
        ///
        /// Vérifié sur les DEUX verbes. Le GET ne suffirait pas : un formulaire
        /// ouvert avant la bascule reste postable, et c'est le POST qui crée
        /// le compte.
        ///
        /// Redirige vers la connexion plutôt que de refuser sèchement : c'est
        /// la page qui explique l'accès privé, et celle dont un bêta-testeur a
        /// besoin. Le `returnUrl` la traverse pour qu'il reparte ensuite là où
        /// il allait.
        /// </summary>
        private async Task<IActionResult?> RefuserSiAccesPriveAsync(string? returnUrl)
        {
            if (!await _modeTest.EstActifAsync()) return null;

            _logger.LogWarning(
                "Inscription refusee : le service est en acces prive.");

            return RedirectToAction(nameof(Login), new { returnUrl });
        }

        [HttpGet]
        public async Task<IActionResult> Register(string? returnUrl = null)
        {
            if (await RefuserSiAccesPriveAsync(returnUrl) is { } refus) return refus;

            return View(new RegisterViewModel
            {
                ReturnUrl = returnUrl,
                FournisseursExternes = await FournisseursExternesAsync()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [JournaliserRefusAntiforgery]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (await RefuserSiAccesPriveAsync(model.ReturnUrl) is { } refus) return refus;

            model.FournisseursExternes = await FournisseursExternesAsync();

            if (!ModelState.IsValid)
            {
                // JOURNAL DES REFUS DU FORMULAIRE (11/12/2026) : un refus de validation ne laissait aucune trace. On
                // n'écrit QUE le nom des champs en erreur — jamais une valeur saisie, ni l'adresse, ni le mot de passe.
                _logger.LogInformation("Inscription refusee par le formulaire : champs en erreur = {Champs}",
                    string.Join(", ", ModelState
                        .Where(e => e.Value?.Errors.Count > 0)
                        .Select(e => string.IsNullOrEmpty(e.Key) ? "(formulaire)" : e.Key)
                        .OrderBy(c => c, StringComparer.Ordinal)));

                return View(model);
            }

            // C'EST ICI QUE LA LISTE PREND TOUT SON SENS.
            //
            // Quelqu'un qu'on bannit supprime souvent son compte dans la
            // foulée, puis revient le lendemain avec la même adresse. Le
            // compte n'existe plus, aucun drapeau ne subsiste — seule la
            // liste se souvient, et elle est le dernier endroit d'où le
            // refus peut encore parler.
            //
            // Vérifié APRÈS la validation du formulaire : un banni ne doit
            // pas apprendre par un refus immédiat que son adresse est
            // spéciale, alors que les autres passent d'abord par les règles
            // ordinaires.
            if (await _bannissements.EstBanniAsync(model.Email))
            {
                _logger.LogWarning("Inscription refusee : adresse bannie.");

                ModelState.AddModelError(string.Empty,
                    "Cette adresse ne peut pas être utilisée pour créer un compte. "
                    + "Si vous pensez qu'il s'agit d'une erreur, écrivez-nous depuis "
                    + "la page Contact.");

                return View(model);
            }

            var user = new ApplicationUser
            {
                UserName = model.Email,
                Email = model.Email,
                Prenom = model.Prenom,
                Nom = model.Nom
            };

            var result = await _userManager.CreateAsync(user, model.Password);
            if (!result.Succeeded)
            {
                // DOUBLON D'UNE ADRESSE JAMAIS CONFIRMÉE (10/12/2026) : le parent n'a pas trouvé le mail et recommence.
                // « Un compte existe déjà » le laissait dans une impasse (connexion → « Vérifiez votre boîte », inscription
                // → refus). On renvoie le lien et on le remet sur la page de confirmation. Rien de plus n'est révélé :
                // le message de doublon disait déjà que l'adresse est inscrite. Adresse confirmée : message inchangé.
                if (result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
                {
                    var existant = await _userManager.FindByEmailAsync(model.Email);
                    if (existant is not null && !existant.EmailConfirmed)
                    {
                        _logger.LogInformation(
                            "Inscription refusee : adresse deja inscrite, non confirmee ({Email}). Lien renvoye.",
                            MasquerAdresse(model.Email));

                        await EnvoyerConfirmationSiPasTropTotAsync(existant);
                        TempData["DejaCommence"] = true;
                        TempData["LienVientDePartir"] = true;

                        return RedirectToAction(nameof(ConfirmezVotreAdresse), new
                        {
                            mail = existant.Email,
                            returnUrl = model.ReturnUrl,
                        });
                    }
                }

                // SIGNALEMENT #140 (10/12/2026) : l'identifiant EST l'adresse, donc Identity renvoie à la fois
                // DuplicateUserName et DuplicateEmail, traduits par la même phrase → affichée deux fois.
                // On n'ajoute chaque message qu'une fois, et la vue propose « Se connecter » / « Mot de passe oublié ? ».
                if (result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
                {
                    ViewData["AdresseDejaInscrite"] = true;
                }
                // Règles d'Identity (majuscule, chiffre…) ou adresse déjà confirmée : codes d'erreur seuls, aucune valeur.
                _logger.LogInformation("Inscription refusee par les regles du compte : codes = {Codes}",
                    string.Join(", ", result.Errors.Select(e => e.Code).Distinct()));
                AjouterErreursIdentity(result.Errors);
                return View(model);
            }

            _logger.LogInformation("Nouveau compte parent créé : {Email}.", MasquerAdresse(model.Email));

            // LES CONDITIONS COCHÉES : la date du clic, gardée avec le compte. L'API l'apprend par le jeton, à la première
            // connexion (AuthorizationController). Si cette écriture échoue, il reverra simplement la fenêtre sur le site :
            // rien n'est perdu, et l'inscription ne doit pas échouer pour ça.
            var conditions = await _userManager.AddClaimAsync(user,
                new System.Security.Claims.Claim("cgv_cochees_le", DateTime.UtcNow.ToString("O")));
            if (!conditions.Succeeded)
            {
                _logger.LogWarning("Conditions cochees non enregistrees pour le compte {UserId}.", user.Id);
            }

            // LA VERSION DU TEXTE QUE LE PARENT A SOUS LES YEUX (19/11/2026, retour d'Omar) : la case vaut pour CETTE version,
            // pas pour une date. L'API ne l'applique que si elle est encore la version en vigueur — plus besoin de caler une
            // date de mise en ligne pour savoir sur quel texte un inscrit de l'entre-deux a coché.
            var version = await _userManager.AddClaimAsync(user,
                new System.Security.Claims.Claim("cgv_version", SchoolWebApp.Domain.Models.ConditionsEnVigueur.Version));
            if (!version.Succeeded)
            {
                _logger.LogWarning("Version des conditions non enregistree pour le compte {UserId}.", user.Id);
            }

            // LES OFFRES PAR EMAIL, SEULEMENT SI LA CASE EST COCHÉE (19/11/2026) : même chemin que les conditions — la date
            // du clic, gardée avec le compte, que l'API reprend du jeton à la première connexion. Case vide : aucune trace,
            // le parent n'a pas consenti. Un échec ici ne bloque pas l'inscription : il pourra consentir depuis son espace.
            if (model.AccepteOffresEmail)
            {
                var offres = await _userManager.AddClaimAsync(user,
                    new System.Security.Claims.Claim("offres_cochees_le", DateTime.UtcNow.ToString("O")));
                if (!offres.Succeeded)
                {
                    _logger.LogWarning("Consentement aux offres non enregistre pour le compte {UserId}.", user.Id);
                }
            }

            // LE REPÈRE PUBLICITAIRE, RELEVÉ ICI ET PAS PLUS TARD (04/12/2026) : la confirmation de l'adresse s'ouvre souvent
            // dans un autre navigateur, où il n'existe plus. Voir ConversionsMeta.ClaimFbp.
            await GarderRepereMetaAsync(user);

            // Alerte Telegram, APRÈS la création et avant la redirection. Elle
            // n'attend rien et ne peut rien casser : ses erreurs sont avalées
            // et journalisées à l'intérieur.
            await Helpers.TelegramHelper.NotifierNouveauParentAsync(
                _configuration, _logger, model.Prenom, model.Nom, model.Email);

            // PAS DE CONNEXION AUTOMATIQUE : l'adresse n'est pas encore
            // confirmée. Le connecter maintenant viderait la confirmation de
            // son sens — il utiliserait le service et ne cliquerait jamais,
            // jusqu'au jour où il aurait besoin d'un mot de passe oublié.
            // Compte neuf : la place est libre, mais elle est prise pour que la garde des 60 s compte cet envoi.
            ReserverEnvoi(user.Id, DateTime.UtcNow);
            await EnvoyerConfirmationAsync(user, model.Prenom);
            TempData["LienVientDePartir"] = true;

            return RedirectToAction(nameof(ConfirmezVotreAdresse), new
            {
                mail = user.Email,
                returnUrl = model.ReturnUrl,
            });
        }

        /// <summary>
        /// « Vérifiez votre boîte. » L'écran qui suit une inscription.
        ///
        /// Une page à part plutôt qu'un message sur le formulaire : le parent
        /// doit comprendre qu'il n'a plus rien à faire ICI, et aller ailleurs.
        /// Un bandeau au-dessus des champs qu'il vient de remplir laisse croire
        /// qu'il reste quelque chose à corriger.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> ConfirmezVotreAdresse(string? mail = null, string? returnUrl = null) =>
            View(new ConfirmationViewModel
            {
                Mail = mail,
                ReturnUrl = returnUrl,
                FournisseursExternes = await FournisseursExternesAsync(),
            });

        /// <summary>
        /// Le clic depuis le mail.
        ///
        /// Le jeton d'Identity est à usage unique et lié à ce compte : personne
        /// ne peut confirmer l'adresse d'un autre, et un lien rejoué ne fait
        /// rien de plus.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> ConfirmerAdresse(
            string? userId, string? code, string? returnUrl = null)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code))
            {
                return View("AdresseNonConfirmee");
            }

            var utilisateur = await _userManager.FindByIdAsync(userId);
            if (utilisateur is null) return View("AdresseNonConfirmee");

            // Déjà confirmée : on ne renvoie pas d'erreur. Un parent qui
            // reclique sur son lien la semaine suivante n'a rien fait de mal.
            // DÉJÀ CONFIRMÉE (lien recliqué) : vers le site, qui lance la connexion —
            // la page de connexion d'ici, sans retour prévu, ramenait sur l'accueil
            // du site, déconnecté. Un retour local fourni reste prioritaire.
            if (utilisateur.EmailConfirmed)
            {
                return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
                    ? RedirectToAction(nameof(Login), new { returnUrl })
                    : RedirectToLocalOrHome(null);
            }

            if (!await JetonDeConfirmationValideAsync(utilisateur, code))
            {
                _logger.LogWarning(
                    "Confirmation d'adresse refusee pour {UserId} : jeton invalide ou expire.",
                    userId);

                return View("AdresseNonConfirmee");
            }

            // LE CLIC NE CONFIRME PLUS RIEN À LUI SEUL (10/12/2026) : il ouvre « Choisissez votre mot de passe ».
            // N'importe qui peut inscrire l'adresse d'un parent avec SON mot de passe ; si le clic confirmait le compte
            // tel quel, ce mot de passe resterait valable. Le compte n'est confirmé qu'au choix du mot de passe (POST).
            // Effet de bord voulu : un analyseur de liens de messagerie qui ouvre le lien ne confirme plus le compte.
            return View("ChoisirMotDePasse", new ChoisirMotDePasseViewModel
            {
                UserId = utilisateur.Id,
                Code = code,
                ReturnUrl = returnUrl,
                Mail = utilisateur.Email,
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChoisirMotDePasse(ChoisirMotDePasseViewModel model)
        {
            var utilisateur = string.IsNullOrWhiteSpace(model.UserId)
                ? null
                : await _userManager.FindByIdAsync(model.UserId);
            if (utilisateur is null) return View("AdresseNonConfirmee");

            // Déjà confirmé entre-temps (autre onglet, Google) : comme un lien recliqué.
            if (utilisateur.EmailConfirmed)
            {
                return !string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)
                    ? RedirectToAction(nameof(Login), new { returnUrl = model.ReturnUrl })
                    : RedirectToLocalOrHome(null);
            }

            // Le jeton est revérifié ici : le POST est la seule étape qui écrit.
            if (!await JetonDeConfirmationValideAsync(utilisateur, model.Code))
            {
                _logger.LogWarning(
                    "Choix du mot de passe refuse pour {UserId} : jeton invalide ou expire.", utilisateur.Id);
                return View("AdresseNonConfirmee");
            }

            model.Mail = utilisateur.Email;
            if (!ModelState.IsValid) return View(model);

            // REMPLACER le mot de passe de l'inscription. ResetPasswordAsync passe par les mêmes règles qu'à
            // l'inscription (validateurs d'Identity) et change le security stamp : toute session ouverte avec
            // l'ancien mot de passe tombe. En cas de refus, rien n'a été écrit : le compte reste non confirmé.
            //
            // UNE SEULE ÉCRITURE (10/12/2026, 🟡 d'Omar) : la confirmation est posée sur l'objet AVANT le changement,
            // et c'est l'enregistrement du nouveau mot de passe qui l'écrit avec lui. Mot de passe et confirmation
            // passent donc ensemble ou pas du tout : plus de compte au nouveau mot de passe resté non confirmé, ni de
            // « Réessayez » qui tombait ensuite sur « Ce lien n'est plus valable ». Le jeton du lien ne resservira pas :
            // le stamp change, et un lien recliqué prend la branche « déjà confirmée ».
            utilisateur.EmailConfirmed = true;
            var changement = await _userManager.HasPasswordAsync(utilisateur)
                ? await _userManager.ResetPasswordAsync(utilisateur,
                    await _userManager.GeneratePasswordResetTokenAsync(utilisateur), model.Password!)
                : await _userManager.AddPasswordAsync(utilisateur, model.Password!);

            if (!changement.Succeeded)
            {
                utilisateur.EmailConfirmed = false;
                foreach (var erreur in changement.Errors)
                {
                    // Échec d'enregistrement : rien n'est écrit, le même lien resservira. « Réessayez » est donc juste.
                    ModelState.AddModelError(string.Empty, erreur.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)
                        ? "Un souci nous empêche d'ouvrir votre compte. Réessayez dans un instant."
                        : TraduireErreurIdentity(erreur));
                }
                return View(model);
            }

            _logger.LogInformation("Adresse confirmee et mot de passe choisi pour {UserId}.", utilisateur.Id);

            // Le mail de bienvenue part MAINTENANT, pas à l'inscription : il
            // invite à créer le profil de l'enfant, ce qui n'a de sens qu'une
            // fois le compte réellement ouvert.
            await EnvoyerBienvenueAsync(utilisateur.Email!, utilisateur.Prenom);

            // Connecté dans la foulée : il vient de choisir son mot de passe,
            // le lui redemander serait une porte de plus pour rien.
            await _signInManager.SignInAsync(utilisateur, isPersistent: true);

            return RedirectToLocalOrHome(model.ReturnUrl);
        }

        /// <summary>Vérifie le jeton du lien SANS le consommer (rien n'est écrit en base).</summary>
        private async Task<bool> JetonDeConfirmationValideAsync(ApplicationUser utilisateur, string? code)
        {
            if (string.IsNullOrWhiteSpace(code)) return false;

            string jeton;
            try
            {
                jeton = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
            }
            catch (FormatException)
            {
                return false;
            }

            return await _userManager.VerifyUserTokenAsync(utilisateur,
                _userManager.Options.Tokens.EmailConfirmationTokenProvider,
                UserManager<ApplicationUser>.ConfirmEmailTokenPurpose, jeton);
        }

        /// <summary>
        /// Renvoie le lien de confirmation.
        ///
        /// Répond la même chose quoi qu'il arrive — adresse inconnue, déjà
        /// confirmée, ou lien réellement renvoyé. Distinguer les cas ferait de
        /// ce formulaire un outil pour savoir qui est inscrit.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RenvoyerConfirmation(
            string? mail, string? returnUrl = null)
        {
            var utilisateur = string.IsNullOrWhiteSpace(mail)
                ? null
                : await _userManager.FindByEmailAsync(mail);

            if (utilisateur is not null && !utilisateur.EmailConfirmed)
            {
                await EnvoyerConfirmationSiPasTropTotAsync(utilisateur);
            }

            TempData["ConfirmationRenvoyee"] = true;
            TempData["LienVientDePartir"] = true;

            return RedirectToAction(nameof(ConfirmezVotreAdresse), new { mail, returnUrl });
        }

        /// <summary>
        /// UN LIEN AU PLUS TOUTES LES 60 SECONDES PAR COMPTE (10/12/2026) : on a vu 3 mails en 24 s pour la même
        /// adresse. Les renvois rapprochés ne font pas arriver le mail plus vite, et ils abîment la réputation de
        /// l'expéditeur chez Microsoft. Même réponse à l'écran dans tous les cas (le bouton est bloqué 60 s côté page).
        /// En mémoire : un seul serveur d'identité ; un redémarrage remet simplement les compteurs à zéro.
        /// </summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> DerniersEnvois = new();
        private static readonly TimeSpan DelaiEntreDeuxLiens = TimeSpan.FromSeconds(60);

        private static readonly object VerrouEnvois = new();

        private async Task EnvoyerConfirmationSiPasTropTotAsync(ApplicationUser utilisateur)
        {
            if (!ReserverEnvoi(utilisateur.Id, DateTime.UtcNow))
            {
                _logger.LogInformation("Lien de confirmation non renvoye : dernier envoi il y a moins de 60 s ({UserId}).",
                    utilisateur.Id);
                return;
            }

            await EnvoyerConfirmationAsync(utilisateur, utilisateur.Prenom);
        }

        /// <summary>
        /// LA PLACE EST PRISE AVANT L'ENVOI (10/12/2026, 🟡 d'Omar) : lire puis noter APRÈS l'envoi laissait deux
        /// requêtes simultanées passer toutes les deux (2 mails). Lecture et réservation sous le même verrou, sans
        /// attente à l'intérieur. Vrai = la place est à nous, l'appelant envoie.
        /// </summary>
        internal static bool ReserverEnvoi(string idCompte, DateTime maintenant)
        {
            lock (VerrouEnvois)
            {
                if (DerniersEnvois.TryGetValue(idCompte, out var dernier) && maintenant - dernier < DelaiEntreDeuxLiens)
                    return false;

                DerniersEnvois[idCompte] = maintenant;
                if (DerniersEnvois.Count > 1000)
                {
                    foreach (var ancien in DerniersEnvois.Where(p => maintenant - p.Value > DelaiEntreDeuxLiens).ToList())
                        DerniersEnvois.TryRemove(ancien.Key, out _);
                }
                return true;
            }
        }

        /// <summary>« a***@hotmail.fr » : assez pour compter par messagerie, sans l'adresse en clair dans le journal.</summary>
        internal static string MasquerAdresse(string? adresse)
        {
            if (string.IsNullOrWhiteSpace(adresse)) return "?";
            var at = adresse.IndexOf('@');
            if (at <= 0) return "***";
            return adresse[0] + "***" + adresse[at..];
        }

        /// <summary>
        /// Fabrique le jeton et envoie le lien.
        ///
        /// Le jeton est encodé en base64url : il voyage dans une URL, et sa
        /// forme brute contient des caractères que les clients de messagerie
        /// coupent ou réécrivent.
        /// </summary>
        private async Task EnvoyerConfirmationAsync(ApplicationUser utilisateur, string? prenom)
        {
            var jeton = await _userManager.GenerateEmailConfirmationTokenAsync(utilisateur);
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(jeton));

            var lien = Url.Action(
                nameof(ConfirmerAdresse),
                "Account",
                new { userId = utilisateur.Id, code },
                Request.Scheme)!;

            await _email.EnvoyerAsync(
                utilisateur.Email!,
                "Confirmez votre adresse — Mimia",
                "confirmation",
                new Dictionary<string, string>
                {
                    ["virgulePrenom"] = string.IsNullOrWhiteSpace(prenom) ? "" : $", {prenom}",
                    ["apercu"] = "Un clic pour confirmer, puis choisissez votre mot de passe.",
                    ["lien"] = lien,
                });
        }

        // ------------------------------------------------------------------
        // Mot de passe oublié
        // ------------------------------------------------------------------
        [HttpGet]
        public IActionResult ForgotPassword(string? returnUrl = null) =>
            View(new ForgotPasswordViewModel { ReturnUrl = returnUrl });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var user = await _userManager.FindByEmailAsync(model.Email!);

            // La confirmation est identique que le compte existe ou non. Distinguer
            // les deux cas transformerait ce formulaire en outil d'énumération :
            // n'importe qui pourrait vérifier si une adresse est inscrite.
            if (user is not null && await _userManager.HasPasswordAsync(user))
            {
                var jeton = await _userManager.GeneratePasswordResetTokenAsync(user);
                var lien = Url.Action(
                    nameof(ResetPassword), "Account",
                    new { jeton, email = user.Email, returnUrl = model.ReturnUrl },
                    Request.Scheme)!;

                await _email.EnvoyerAsync(
                    user.Email!,
                    "Réinitialiser votre mot de passe Mimia",
                    "reinitialisation",
                    new Dictionary<string, string>
                    {
                        ["apercu"] = "Un lien valable deux heures pour choisir un nouveau mot de passe.",
                        ["lien"] = lien,
                    });
            }
            else if (user is not null)
            {
                // COMPTE SANS MOT DE PASSE (décision de Min's, 10/12/2026) : « Mot de passe oublié » ne crée PAS de
                // mot de passe. Compte Google (créé par Google, ou compte non confirmé dont Google a retiré le mot de
                // passe) : un mail court lui rappelle de se connecter avec Google. Sans connexion Google : rien
                // n'est envoyé. L'écran « envoyé » reste le même dans tous les cas (pas d'énumération).
                _logger.LogInformation(
                    "Reinitialisation demandee pour un compte externe : {Email}.", MasquerAdresse(model.Email));

                var connexions = await _userManager.GetLoginsAsync(user);
                if (connexions.Any(c => c.LoginProvider == "Google"))
                {
                    await _email.EnvoyerAsync(
                        user.Email!,
                        "Votre compte Mimia utilise Google",
                        "compte-google",
                        new Dictionary<string, string>
                        {
                            ["apercu"] = "Votre compte n'a pas de mot de passe : connectez-vous avec « Continuer avec Google ».",
                            // Bouton « Se connecter avec Google » (décision de Min's, 10/12/2026) : la page de connexion
                            // habituelle, adresse FIXE (aucun jeton, aucune adresse e-mail). Pas de lien direct vers
                            // Google : ExternalLogin est un POST avec jeton anti-falsification, impossible par un lien.
                            ["lien"] = $"{UrlDuSite()}/connexion",
                        });
                }
            }

            model.Envoye = true;
            model.FournisseursExternes = await FournisseursExternesAsync();
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> ResetPassword(string? jeton = null, string? email = null, string? returnUrl = null)
        {
            if (string.IsNullOrWhiteSpace(jeton) || string.IsNullOrWhiteSpace(email))
            {
                return LienReinitialisationInvalide(returnUrl);
            }

            // Signalement #139 : un lien déjà utilisé (le changement de mot de passe renouvelle le security stamp)
            // ou expiré (2 h) affichait quand même le formulaire, puis « Invalid token. » en anglais après la saisie.
            // Le jeton est donc VÉRIFIÉ dès l'ouverture, sans être consommé. Adresse inconnue = même écran « lien plus
            // valable » qu'un jeton périmé : aucun moyen d'en déduire si une adresse est inscrite.
            var user = await _userManager.FindByEmailAsync(email);
            if (user is null || !await _userManager.VerifyUserTokenAsync(user,
                    _userManager.Options.Tokens.PasswordResetTokenProvider,
                    UserManager<ApplicationUser>.ResetPasswordTokenPurpose, jeton))
            {
                return LienReinitialisationInvalide(returnUrl);
            }

            return View(new ResetPasswordViewModel { Jeton = jeton, Email = email, ReturnUrl = returnUrl });
        }

        private ViewResult LienReinitialisationInvalide(string? returnUrl)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View("ResetPasswordInvalide");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var user = await _userManager.FindByEmailAsync(model.Email!);

            // Même réponse qu'en cas de succès si le compte n'existe pas : le
            // formulaire ne doit pas non plus servir à énumérer les adresses.
            if (user is null)
            {
                model.Reussi = true;
                return View(model);
            }

            var resultat = await _userManager.ResetPasswordAsync(user, model.Jeton!, model.Password!);

            if (!resultat.Succeeded)
            {
                // Lien devenu invalide entre l'ouverture et l'envoi (double clic sur « Enregistrer », 2 h dépassées
                // pendant la saisie, autre onglet déjà utilisé) : même écran clair qu'à l'ouverture (#139).
                if (resultat.Errors.Any(e => e.Code == "InvalidToken"))
                {
                    return LienReinitialisationInvalide(model.ReturnUrl);
                }

                AjouterErreursIdentity(resultat.Errors);
                return View(model);
            }

            _logger.LogInformation("Mot de passe reinitialise pour {Email}.", MasquerAdresse(model.Email));

            model.Reussi = true;
            return View(model);
        }

        /// <summary>
        /// URL publique du site, lue dans la configuration et jamais dans la
        /// requête : un en-tête Host falsifié enverrait des liens de
        /// réinitialisation vers un domaine contrôlé par l'attaquant.
        /// </summary>
        private string UrlDuSite() =>
            (_configuration["Clients:Spa:Url"] ?? "https://mimia.fr").TrimEnd('/');

        /// <summary>
        /// Le mail de bienvenue, quel que soit le chemin d'inscription.
        ///
        /// Écrit une seule fois parce qu'il partait de DEUX endroits — le
        /// formulaire et Google — et qu'un seul des deux l'envoyait vraiment.
        /// Deux copies d'un même message finissent toujours par diverger ;
        /// ici, l'une d'elles n'existait même pas.
        ///
        /// L'envoi n'est jamais bloquant : un SMTP en panne ne doit pas
        /// transformer une inscription réussie en erreur. Le service journalise
        /// et rend `false`, l'inscription se poursuit.
        /// </summary>
        /// <summary>
        /// L'adresse visée est-elle celle du compte de démonstration, alors
        /// qu'il est éteint ?
        ///
        /// Ne concerne QUE cette adresse : aucun compte de parent réel ne peut
        /// être bloqué par ce chemin, quelle que soit la valeur du réglage.
        /// </summary>
        private async Task<bool> EstCompteTestEteintAsync(string? mail)
        {
            var adresse = _configuration["Admin:CompteTest:Email"];

            if (string.IsNullOrWhiteSpace(adresse)
                || !string.Equals(mail?.Trim(), adresse, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return !await _modeTest.CompteTestActifAsync();
        }

        private Task EnvoyerBienvenueAsync(string mail, string? prenom) =>
            _email.EnvoyerAsync(
                mail,
                "Bienvenue sur Mimia",
                "bienvenue",
                new Dictionary<string, string>
                {
                    ["virgulePrenom"] = string.IsNullOrWhiteSpace(prenom) ? "" : $", {prenom}",
                    ["apercu"] = "Votre compte est ouvert. Il ne reste qu'à créer le profil de votre enfant.",
                    // PAR /connexion (28/11/2026) : ouvert depuis la messagerie, l'onglet est neuf, donc
                    // déconnecté du site, et /eleves/nouveau (page réservée) renvoyait à l'accueil.
                    ["lien"] = $"{UrlDuSite()}/connexion?suite=%2Feleves%2Fnouveau",
                });

        // ------------------------------------------------------------------
        // Connexion externe (Google)
        // ------------------------------------------------------------------
        /// <summary>
        /// Cette adresse doit-elle être refusée parce que le site est en
        /// maintenance ?
        ///
        /// LA RÈGLE EST « ADMINISTRATEUR », PAS UNE ADRESSE ÉCRITE EN DUR.
        ///
        /// Une adresse dans le code aurait tenu jusqu'au jour où elle change —
        /// et ce jour-là, la seule façon de rouvrir le site aurait été un
        /// redéploiement. Le rôle, lui, est déjà la source de vérité : il est
        /// accordé aux adresses listées dans `Admin:Emails`, et c'est ce même
        /// rôle qui ouvre l'administration. Une seule liste à tenir.
        ///
        /// CE QUE ÇA CONCÈDE, ET C'EST ASSUMÉ. Pendant une maintenance, un
        /// administrateur qui se trompe de mot de passe lit « email ou mot de
        /// passe incorrect » là où les autres lisent « site en maintenance ».
        /// La différence dit donc qu'une adresse est administratrice. C'est le
        /// prix d'un message utile — et il ne se paie que pendant les travaux.
        /// </summary>
        private async Task<bool> MaintenanceBloqueAsync(string? email)
        {
            if (!await _modeTest.MaintenanceAsync()) return false;

            if (string.IsNullOrWhiteSpace(email)) return true;

            var utilisateur = await _userManager.FindByEmailAsync(email.Trim());

            // Compte inconnu : refusé comme les autres. Le message parle de
            // maintenance et non du compte — on ne renseigne personne sur
            // l'existence d'une adresse.
            if (utilisateur is null) return true;

            return !await _userManager.IsInRoleAsync(utilisateur, "Admin");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExternalLogin(
            string provider, string? returnUrl = null, bool conditions = false, bool offres = false)
        {
            // Sans ce contrôle, un provider non enregistré fait planter le
            // pipeline en 500 au lieu de renvoyer un message compréhensible.
            var disponibles = await FournisseursExternesAsync();
            if (!disponibles.Contains(provider, StringComparer.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Tentative de connexion via {Provider}, non configuré.", provider);
                TempData["ErreurExterne"] =
                    "Ce mode de connexion n'est pas disponible pour le moment. Utilisez votre email.";
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            var redirectUrl = Url.Action(nameof(ExternalLoginCallback), "Account", new { returnUrl });
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);

            // LES CASES DE LA PAGE D'INSCRIPTION (30/11/2026) voyagent avec la demande, dans les propriétés signées de
            // l'authentification externe : à la création du compte, elles sont gardées comme par le formulaire.
            if (conditions) properties.Items[ProprieteConditions] = DateTime.UtcNow.ToString("O");
            if (offres) properties.Items[ProprieteOffres] = DateTime.UtcNow.ToString("O");

            return Challenge(properties, provider);
        }

        [HttpGet]
        public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null, string? remoteError = null)
        {
            if (remoteError is not null)
            {
                _logger.LogWarning("Erreur renvoyée par le fournisseur externe : {Error}", remoteError);
                TempData["ErreurExterne"] = "La connexion a échoué. Réessayez ou utilisez votre email.";
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            var info = await _signInManager.GetExternalLoginInfoAsync();
            if (info is null)
            {
                TempData["ErreurExterne"] = "Impossible de récupérer vos informations de connexion. Réessayez.";
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            // LA MÊME PORTE, ET AVANT TOUTE OUVERTURE DE SESSION.
            //
            // Le bouton Google disparaît de la page pendant la maintenance,
            // mais l'adresse de retour reste appelable : ne fermer que le
            // formulaire aurait laissé un chemin ouvert à qui l'avait en
            // signet.
            //
            // Posé ICI et non plus bas : la branche suivante ouvre la session
            // d'un compte DÉJÀ rattaché à Google. Un garde placé après elle
            // n'aurait arrêté que les comptes à rattacher — c'est-à-dire
            // personne, puisque les habitués sont justement ceux qui sont
            // rattachés.
            var emailExterne = info.Principal.FindFirst(
                System.Security.Claims.ClaimTypes.Email)?.Value;

            // LA TROISIÈME PORTE, ET ELLE S'OUVRE SANS MOT DE PASSE.
            //
            // Un banni qui trouve la connexion par Google entrerait sans jamais
            // croiser le formulaire — la garde du mot de passe ne protège que
            // le chemin qui en demande un. Posée ICI, au même endroit que la
            // maintenance et pour la même raison : avant la branche qui ouvre
            // la session d'un compte déjà rattaché.
            if (await _bannissements.EstBanniAsync(emailExterne))
            {
                _logger.LogWarning("Connexion externe refusee : adresse bannie.");

                TempData["ErreurExterne"] =
                    "Ce compte n'est plus accessible. Si vous pensez qu'il s'agit "
                    + "d'une erreur, écrivez-nous depuis la page Contact.";

                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            if (await MaintenanceBloqueAsync(emailExterne))
            {
                _logger.LogInformation("Connexion externe refusee : le site est en maintenance.");

                TempData["ErreurExterne"] =
                    "Le site est actuellement en maintenance. La connexion est momentanement "
                    + "impossible, revenez dans quelques minutes.";

                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            // 1. Le compte externe est déjà lié à un utilisateur.
            var signInResult = await _signInManager.ExternalLoginSignInAsync(
                info.LoginProvider, info.ProviderKey, isPersistent: true, bypassTwoFactor: true);

            if (signInResult.Succeeded)
            {
                _logger.LogInformation("Connexion {Provider} réussie.", info.LoginProvider);
                return RedirectToLocalOrHome(returnUrl);
            }

            if (signInResult.IsLockedOut)
            {
                TempData["ErreurExterne"] = "Ce compte est temporairement verrouillé.";
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            // 2. Pas encore lié : on récupère l'email fourni par le fournisseur (Google, Apple).
            var email = info.Principal.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
            if (string.IsNullOrWhiteSpace(email))
            {
                TempData["ErreurExterne"] =
                    $"{info.ProviderDisplayName ?? info.LoginProvider} n’a pas transmis d’adresse e-mail. "
                    + "Créez un compte avec votre adresse e-mail à la place.";
                return RedirectToAction(nameof(Register), new { returnUrl });
            }

            // 3. Un compte local existe déjà avec cet email : on rattache le login externe.
            var existingUser = await _userManager.FindByEmailAsync(email);
            if (existingUser is not null)
            {
                // Google (ou Apple) vient de prouver qu'il tient cette boîte :
                // la confirmation par mail n'apporterait rien de plus, et
                // laisserait un compte bloqué alors qu'il est déjà vérifié.
                //
                // COMPTE JAMAIS CONFIRMÉ : SON MOT DE PASSE EST RETIRÉ (10/12/2026). Rien ne prouve que c'est le
                // titulaire de la boîte qui l'a tapé : un tiers a pu inscrire cette adresse avec le sien. Le parent
                // entre par Google, et seulement par Google (décision de Min's : pas de création de mot de passe par
                // « Mot de passe oublié » ; celui-ci lui envoie un mail « connectez-vous avec Google »). Retirer
                // le mot de passe change aussi le security stamp (sessions ouvertes avec l'ancien : fermées).
                //
                // RETRAIT AVANT LE RATTACHEMENT (10/12/2026, 🟡 d'Omar) : si le retrait échoue, Google n'est pas encore
                // rattaché, le compte reste tel qu'il était et la tentative suivante repart de zéro (avant, Google restait
                // rattaché et la tentative suivante tombait sur « Connectez-vous avec votre mot de passe »).
                var motDePasseRetire = false;
                if (!existingUser.EmailConfirmed && await _userManager.HasPasswordAsync(existingUser))
                {
                    var retrait = await _userManager.RemovePasswordAsync(existingUser);
                    if (!retrait.Succeeded)
                    {
                        _logger.LogError("Mot de passe non retire au rattachement {Provider} ({UserId}) : connexion refusee.",
                            info.LoginProvider, existingUser.Id);
                        TempData["ErreurExterne"] = "La connexion a échoué. Réessayez dans un instant.";
                        return RedirectToAction(nameof(Login), new { returnUrl });
                    }
                    motDePasseRetire = true;
                }

                var linkResult = await _userManager.AddLoginAsync(existingUser, info);
                if (!linkResult.Succeeded)
                {
                    // Le mot de passe vient d'être retiré : « Connectez-vous avec votre mot de passe » serait faux. Le
                    // compte n'a plus de mot de passe ni de Google, et reste non confirmé : la tentative suivante passe.
                    TempData["ErreurExterne"] = motDePasseRetire
                        ? "La connexion a échoué. Réessayez dans un instant."
                        : "Un compte existe déjà avec cette adresse. Connectez-vous avec votre mot de passe.";
                    return RedirectToAction(nameof(Login), new { returnUrl });
                }

                if (!existingUser.EmailConfirmed)
                {
                    existingUser.EmailConfirmed = true;
                    await _userManager.UpdateAsync(existingUser);
                }

                await _signInManager.SignInAsync(existingUser, isPersistent: true);
                _logger.LogInformation("Compte {Email} rattaché au fournisseur {Provider}.", MasquerAdresse(email), info.LoginProvider);
                return RedirectToLocalOrHome(returnUrl);
            }

            // 4. Création d'un nouveau compte parent depuis Google ou Apple (adresse déjà vérifiée par eux).
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true, // Google ou Apple a déjà vérifié l'adresse.
                Prenom = info.Principal.FindFirst(System.Security.Claims.ClaimTypes.GivenName)?.Value,
                Nom = info.Principal.FindFirst(System.Security.Claims.ClaimTypes.Surname)?.Value,
                FournisseurExterne = info.LoginProvider
            };

            var createResult = await _userManager.CreateAsync(user);
            if (!createResult.Succeeded)
            {
                TempData["ErreurExterne"] = string.Join(" ", createResult.Errors.Select(TraduireErreurIdentity).Distinct());
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            await _userManager.AddLoginAsync(user, info);

            // LES ACCORDS COCHÉS SUR LA PAGE D'INSCRIPTION (30/11/2026) : les mêmes traces que le formulaire. Arrivé par
            // la page de CONNEXION, il n'a rien coché : rien n'est écrit, et le site lui présentera la fenêtre des
            // conditions à sa première visite.
            await GarderAccordsExternesAsync(user, info.AuthenticationProperties);
            await GarderRepereMetaAsync(user);

            // Le MÊME mail de bienvenue que par le formulaire.
            //
            // Il manquait sur ce chemin : un parent arrivé par Google était
            // inscrit, connecté, et reparti sans rien — pas même le lien vers
            // la création du profil de son enfant, qui est pourtant l'étape
            // suivante et la seule qui compte. Il n'y a aucune raison de
            // l'accueillir moins bien parce qu'il a cliqué sur un autre bouton.
            await EnvoyerBienvenueAsync(user.Email!, user.Prenom);

            await _signInManager.SignInAsync(user, isPersistent: true);

            _logger.LogInformation("Nouveau compte parent créé via {Provider} : {Email}.", info.LoginProvider, MasquerAdresse(email));

            // LA MÊME ALERTE QUE PAR LE FORMULAIRE, ET IL FALLAIT Y PENSER.
            //
            // Une inscription par Google est une inscription. Ne la signaler
            // que sur le chemin du formulaire aurait rendu le compteur faux
            // sans que rien ne le dise — on aurait cru l'acquisition en baisse
            // alors qu'elle serait passée par l'autre porte.
            await Helpers.TelegramHelper.NotifierNouveauParentAsync(
                _configuration, _logger, user.Prenom, user.Nom, user.Email);

            return RedirectToLocalOrHome(returnUrl);
        }

        // ------------------------------------------------------------------
        // Déconnexion depuis les pages du serveur d'identité
        // ------------------------------------------------------------------
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public IActionResult AccessDenied() => View();

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------
        /// <summary>Noms des fournisseurs externes réellement enregistrés.</summary>
        private const string ProprieteConditions = "mimia_cgv_cochees_le";
        private const string ProprieteOffres = "mimia_offres_cochees_le";

        /// <summary>Les cases cochées avant Google ou Apple, gardées comme par le formulaire (même claims).</summary>
        private async Task GarderAccordsExternesAsync(ApplicationUser user, Microsoft.AspNetCore.Authentication.AuthenticationProperties? proprietes)
        {
            if (proprietes is null) return;

            if (proprietes.Items.TryGetValue(ProprieteConditions, out var cgv) && !string.IsNullOrWhiteSpace(cgv))
            {
                var r1 = await _userManager.AddClaimAsync(user, new System.Security.Claims.Claim("cgv_cochees_le", cgv));
                var r2 = await _userManager.AddClaimAsync(user,
                    new System.Security.Claims.Claim("cgv_version", SchoolWebApp.Domain.Models.ConditionsEnVigueur.Version));
                if (!r1.Succeeded || !r2.Succeeded)
                {
                    _logger.LogWarning("Conditions cochees (inscription externe) non enregistrees pour le compte {UserId}.", user.Id);
                }
            }

            if (proprietes.Items.TryGetValue(ProprieteOffres, out var offres) && !string.IsNullOrWhiteSpace(offres))
            {
                var r = await _userManager.AddClaimAsync(user, new System.Security.Claims.Claim("offres_cochees_le", offres));
                if (!r.Succeeded)
                {
                    _logger.LogWarning("Consentement aux offres (inscription externe) non enregistre pour le compte {UserId}.", user.Id);
                }
            }
        }

        /// <summary>
        /// LE REPÈRE PUBLICITAIRE DE L'INSCRIPTION (04/12/2026) — voir <see cref="SchoolWebApp.Domain.Models.ConversionsMeta.ClaimFbp"/>.
        /// auth.mimia.fr reçoit les cookies de .mimia.fr : <c>_fbp</c> n'y est que si le visiteur a dit OUI à la publicité
        /// (le pixel ne se charge qu'après ce oui, et un refus l'efface). Rien d'autre n'est gardé : pas d'IP, pas d'adresse.
        /// Jamais bloquant : une inscription ne doit pas échouer pour la publicité.
        /// </summary>
        private async Task GarderRepereMetaAsync(ApplicationUser user)
        {
            try
            {
                var claims = SchoolWebApp.Domain.Models.ConversionsMeta.ClaimsInscription(
                        Request.Cookies["_fbp"], Request.Cookies["_fbc"], Request.Headers.UserAgent.ToString(), DateTime.UtcNow)
                    .Select(c => new System.Security.Claims.Claim(c.Key, c.Value))
                    .ToList();
                if (claims.Count == 0) return;

                var r = await _userManager.AddClaimsAsync(user, claims);
                if (!r.Succeeded) _logger.LogWarning("Repere publicitaire non garde pour le compte {UserId}.", user.Id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Repere publicitaire illisible a l'inscription (compte {UserId}).", user.Id);
            }
        }

        private async Task<IList<string>> FournisseursExternesAsync()
        {
            var schemas = await _signInManager.GetExternalAuthenticationSchemesAsync();
            return schemas.Select(s => s.Name).ToList();
        }

        private IActionResult RedirectToLocalOrHome(string? returnUrl)
        {
            // Ne jamais rediriger vers une URL absolue fournie en query string :
            // c'est la faille open-redirect classique. Seul un chemin local passe.
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            // Pas de returnUrl : l'utilisateur est arrivé directement sur
            // /Account/Register ou /Account/Login. Il est maintenant connecté,
            // donc on le renvoie vers l'application, pas vers la page de
            // connexion qu'il vient de quitter.
            //
            // L'URL vient de la configuration, jamais de la requête : une valeur
            // fournie par l'utilisateur rouvrirait la faille qu'on ferme au-dessus.
            //
            // VERS « /connexion », PAS VERS L'ACCUEIL — 28/11/2026. Connecté ICI ne
            // veut pas dire connecté sur le site : sa session vit dans l'onglet
            // (sessionStorage). Renvoyé sur l'accueil, un parent qui venait de
            // confirmer son adresse (lien du courriel, onglet neuf) voyait la page
            // de présentation et « Connexion », comme s'il ne s'était jamais
            // inscrit — et sans ce clic, sa fiche ne se créait jamais (akisa77,
            // 27/11). La page /connexion du site lance la connexion toute seule :
            // l'aller-retour est instantané, puisqu'il est connecté ici.
            var urlApplication = _configuration["Clients:Spa:Url"];
            return string.IsNullOrWhiteSpace(urlApplication)
                ? RedirectToAction(nameof(Login))
                : Redirect(urlApplication.TrimEnd('/') + "/connexion");
        }

        // Une phrase traduite n'est ajoutée qu'une fois (DuplicateUserName + DuplicateEmail = même phrase).
        private void AjouterErreursIdentity(IEnumerable<IdentityError> erreurs)
        {
            foreach (var message in erreurs.Select(TraduireErreurIdentity).Distinct())
            {
                ModelState.AddModelError(string.Empty, message);
            }
        }

        private static string TraduireErreurIdentity(IdentityError error) => error.Code switch
        {
            "DuplicateUserName" or "DuplicateEmail" => "Un compte existe déjà avec cette adresse e-mail.",
            "PasswordTooShort" => "Le mot de passe doit contenir au moins 10 caractères.",
            "PasswordRequiresDigit" => "Le mot de passe doit contenir au moins un chiffre.",
            "PasswordRequiresUpper" => "Le mot de passe doit contenir au moins une majuscule.",
            "InvalidEmail" => "Adresse e-mail invalide.",
            "InvalidToken" => "Ce lien a déjà servi ou a expiré. Demandez-en un nouveau.",
            _ => error.Description
        };
    }
}
