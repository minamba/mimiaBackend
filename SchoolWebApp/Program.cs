using Anthropic;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using SchoolWebApp.Api.Builders;
using SchoolWebApp.Api.Builders.impl;
using SchoolWebApp.Api.Mapper;
using SchoolWebApp.Api.Services;
using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Api.Services.Voix;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Api.Workers;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Dal.Seed;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;
using SchoolWebApp.Domain.Services.impl;

var builder = WebApplication.CreateBuilder(args);

// Usages de Skia des séances : éteints sauf réglage explicite (10/12/2026, voir ReglagesSkia).
ReglagesSkia.Charger(builder.Configuration);

// ---------------------------------------------------------------------------
// RÉGLAGES PROPRES AU SERVEUR (09/12/2026)
//
// Le 08/12 au soir, une publication Visual Studio recopiée en entier sur le
// serveur a écrasé appsettings.Production.json par une vieille copie locale :
// les clés Reseaux:* (clé du collecteur, jetons en direct) ont disparu et les
// réseaux sont tombés. Les réglages qui n'existent QUE sur le serveur vont donc
// dans appsettings.Serveur.json : jamais dans le projet, jamais publié (voir
// le .csproj), ignoré par git. Aucune publication ne peut plus l'écraser.
// Chargé en dernier : ses clés priment sur les autres fichiers (et sur les
// variables d'environnement, mais seulement pour les clés qu'il contient).
// Absent (poste de dev, tests) = sans effet.
// ---------------------------------------------------------------------------
builder.Configuration.AddJsonFile("appsettings.Serveur.json", optional: true, reloadOnChange: true);

// ---------------------------------------------------------------------------
// CORS
//
// En production le site est servi par cette application elle-même (wwwroot),
// donc le front et l'API partagent une origine et CORS ne joue aucun rôle. Il
// reste indispensable en développement, où React tourne sur son propre serveur
// au port 3000. Les origines viennent de la configuration : codées en dur, elles
// se seraient tues au premier changement de domaine.
// ---------------------------------------------------------------------------
var originesAutorisees = new[] { builder.Configuration["Clients:Spa:Url"] ?? "http://localhost:3000" }
    .Concat(builder.Configuration.GetSection("Clients:Spa:OriginesSupplementaires").Get<string[]>() ?? [])
    .Where(o => !string.IsNullOrWhiteSpace(o))
    .Select(o => o!.TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

builder.Services.AddCors(options =>
    options.AddPolicy("AllowFront", policy =>
        policy.WithOrigins(originesAutorisees)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()
              // Sans ça, le navigateur cache l'en-tête au front servi depuis une autre origine (le poste de dev).
              .WithExposedHeaders("X-Son-Banque")));

// ---------------------------------------------------------------------------
// Controllers + Swagger
// ---------------------------------------------------------------------------
// Le filtre confine les sessions enfants : posé GLOBALEMENT, il ferme par
// défaut toute route qui ne porte pas explicitement `[AutoriseEleve]`.
builder.Services.AddHttpClient();
// Réseaux en direct : le HttpClient .NET 8 journalise l'URL complète au niveau Information → client « reseaux-live » en Warning
// (les secrets sont déjà en en-tête, ceci est une seconde barrière ; posé dans le code car appsettings.json n'est pas versionné).
builder.Logging.AddFilter("System.Net.Http.HttpClient.reseaux-live", LogLevel.Warning);
SchoolWebApp.Api.Services.Reseaux.ReseauxLive.AjouterClient(builder.Services);
// Réseaux en direct (08/12/2026) : un seul service (cache par réseau + jeton Google en mémoire)
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Reseaux.ReseauxLive>(sp => new SchoolWebApp.Api.Services.Reseaux.ReseauxLive(
    sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<IConfiguration>(),
    sp.GetRequiredService<ILogger<SchoolWebApp.Api.Services.Reseaux.ReseauxLive>>()));
// TikTok en direct (09/12/2026) : jeton chiffré par DataProtection dans /storage/private/reseaux (le jeton de rafraîchissement
// change à chaque rafraîchissement : il ne peut pas vivre dans appsettings). Clés de l'app dans appsettings.Serveur.json.
builder.Services.AddDataProtection();
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Reseaux.ReseauxTiktok>(sp => new SchoolWebApp.Api.Services.Reseaux.ReseauxTiktok(
    sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<IConfiguration>(),
    sp.GetRequiredService<ILogger<SchoolWebApp.Api.Services.Reseaux.ReseauxTiktok>>(),
    new SchoolWebApp.Api.Services.Reseaux.JetonsTiktok(
        sp.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(),
        builder.Configuration["Reseaux:Live:Tiktok:FichierJeton"] is { Length: > 0 } f ? f : SchoolWebApp.Api.Services.Reseaux.ReseauxTiktok.FichierParDefaut)));
// X en direct au clic (10/12/2026, Min's 6089) : service x-direct du VPS de l'équipe, certificat épinglé, délai 100 s.
builder.Logging.AddFilter("System.Net.Http.HttpClient." + SchoolWebApp.Api.Services.Reseaux.ReseauxXDirect.NomClient, LogLevel.Warning);
SchoolWebApp.Api.Services.Reseaux.ReseauxXDirect.AjouterClient(builder.Services);
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Reseaux.ReseauxXDirect>();

// Les trois alertes Telegram de l'exploitant : inscription, abonnement,
// résiliation. Singleton : il ne porte que trois chaînes de configuration et
// emprunte ses connexions à la fabrique.
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Notifications.ITelegramService,
                              SchoolWebApp.Api.Services.Notifications.TelegramService>();
// Son client HTTP ne journalise pas les adresses : le jeton du bot y figure.
SchoolWebApp.Api.Services.Notifications.TelegramService.AjouterClientHttp(builder.Services);

// La diffusion d un message a tous les parents. Singleton : c est lui qui
// porte le verrou « une seule diffusion a la fois », et deux instances ne se
// verraient pas.
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Notifications.IDiffusionService,
                              SchoolWebApp.Api.Services.Notifications.DiffusionService>();

builder.Services.AddControllers(options =>
    options.Filters.Add<SchoolWebApp.Api.Auth.RestrictionEleveFilter>());
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "SchoolWebApp API", Version = "v1" });
    c.EnableAnnotations();

    // Permet de coller un access token dans Swagger pour tester les endpoints protégés.
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Collez ici l'access token émis par SchoolWebApp.IdentityServer."
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// ---------------------------------------------------------------------------
// Base de données métier
// ---------------------------------------------------------------------------
// « Voir comme le parent » : garde qui refuse toute écriture en base pendant la visite d'un admin (VueParentAdminGardeEf).
builder.Services.AddSingleton<SchoolWebApp.Api.Auth.VueParentAdminGardeEf>();
builder.Services.AddDbContext<SchoolWebAppDatabaseContext>((sp, options) =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"))
           .AddInterceptors(sp.GetRequiredService<SchoolWebApp.Api.Auth.VueParentAdminGardeEf>()));

// ---------------------------------------------------------------------------
// AutoMapper — syntaxe obligatoire en 16.x
// ---------------------------------------------------------------------------
builder.Services.AddAutoMapper(cfg => cfg.AddProfile<MapperProfile>());

// ---------------------------------------------------------------------------
// Validation des access tokens émis par SchoolWebApp.IdentityServer
//
// Les jetons ne sont pas chiffrés (DisableAccessTokenEncryption côté serveur),
// donc l'API peut les valider localement après avoir récupéré les clés
// publiques via le document de découverte OIDC.
// ---------------------------------------------------------------------------
var identityServerUrl = builder.Configuration["Authentication:IdentityServer:Issuer"]
                        ?? "https://localhost:7185/";

builder.Services.AddOpenIddict()
    .AddValidation(options =>
    {
        options.SetIssuer(identityServerUrl);
        options.AddAudiences("school-ia-api");

        // Récupère la configuration et le JWKS du serveur d'identité en HTTP.
        options.UseSystemNetHttp();

        options.UseAspNetCore();
    });

// DEUX VOIES D'ENTRÉE, ESSAYÉES DANS CET ORDRE.
//
// Le parent porte un JWT d'OpenIddict ; l'enfant porte un jeton de session,
// annoncé par `Authorization: Eleve <jeton>`. Le second schéma se retire sans
// se prononcer quand l'en-tête n'est pas le sien, ce qui laisse le premier
// faire son travail — les deux cohabitent sans se gêner.
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = "MimiaParentOuEleve";
})
    .AddPolicyScheme("MimiaParentOuEleve", "Parent ou élève", options =>
    {
        options.ForwardDefaultSelector = context =>
            context.Request.Headers.Authorization.ToString()
                .StartsWith("Eleve ", StringComparison.Ordinal)
                ? SchoolWebApp.Api.Auth.AuthentificationEleve.Schema
                : OpenIddict.Validation.AspNetCore.OpenIddictValidationAspNetCoreDefaults
                    .AuthenticationScheme;
    })
    .AddScheme<AuthenticationSchemeOptions, SchoolWebApp.Api.Auth.AuthentificationEleve>(
        SchoolWebApp.Api.Auth.AuthentificationEleve.Schema, _ => { });

// Billets « Voir comme le parent » (VueParentAdmin) : protection de données d'ASP.NET, déclarée UNE seule fois plus haut (TikTok).

builder.Services.AddAuthorization(options =>
{
    // On teste le claim `role` directement plutôt que RequireRole() : le type
    // de claim de rôle d'un jeton OpenIddict est "role", pas le ClaimTypes.Role
    // de .NET, et IsInRole() renverrait faux sans remappage.
    options.AddPolicy("EstAdmin", policy =>
        policy.RequireAssertion(contexte =>
            contexte.User.HasClaim("role", "Admin") ||
            contexte.User.IsInRole("Admin")));

    // -----------------------------------------------------------------------
    // LE SUPER-ADMINISTRATEUR : CE QUI NE SE DÉLÈGUE PAS
    // -----------------------------------------------------------------------
    // Deux choses lui restent : les Modes — mode test, maintenance, catalogue
    // Stripe, qui touchent le site entier — et l'attribution du droit
    // d'administrer lui-même.
    //
    // POURQUOI CELLE-LÀ SURTOUT. Un administrateur qui pourrait promouvoir
    // aurait le pouvoir de se donner un successeur, puis de se faire retirer
    // sans perdre la main. Le droit de distribuer les droits est le seul qui
    // ne doit jamais se distribuer.
    //
    // Son rôle vient de la configuration « Admin:Emails », jamais de la base :
    // aucune manœuvre depuis l'interface ne peut le lui retirer, et donc
    // aucune ne peut fermer la maison.
    options.AddPolicy("EstSuperAdmin", policy =>
        policy.RequireAssertion(contexte =>
            contexte.User.HasClaim("role", "SuperAdmin") ||
            contexte.User.IsInRole("SuperAdmin")));

    // -----------------------------------------------------------------------
    // L'AGENT QUI COLLECTE LES PLANCHES
    // -----------------------------------------------------------------------
    // Un administrateur connecté, OU un secret partagé en en-tête.
    //
    // POURQUOI PAS UN JETON OAUTH
    // --------------------------
    // Le serveur d'identité n'a qu'un client public en authorization_code : il
    // suppose un navigateur et un humain qui se connecte. Un automate n'a ni
    // l'un ni l'autre. Lui ouvrir un flux client_credentials voudrait dire
    // fabriquer un rôle Admin sans utilisateur derrière — une identité
    // d'administrateur qui n'appartient à personne, pour importer des images.
    //
    // Un secret dédié, portant EXACTEMENT ce droit-là, est plus honnête.
    //
    // CE QUE CE SECRET N'OUVRE PAS
    // ---------------------------
    // Lister et importer des planches. Rien d'autre. La suppression reste
    // réservée à un administrateur connecté : un agent qui déraille doit
    // pouvoir ajouter du mauvais, jamais effacer du bon.
    //
    // Sans `Planches:CleAgent` en configuration, l'en-tête ne vaut RIEN : pas
    // de clé par défaut, donc pas de porte ouverte sur une installation où
    // personne n'a pris la décision de l'ouvrir.
    options.AddPolicy("PeutImporterPlanches", policy =>
        policy.RequireAssertion(contexte =>
        {
            if (contexte.User.HasClaim("role", "Admin") ||
                contexte.User.IsInRole("Admin"))
            {
                return true;
            }

            var attendue = builder.Configuration["Planches:CleAgent"];
            if (string.IsNullOrWhiteSpace(attendue)) return false;

            if (contexte.Resource is not HttpContext http) return false;
            if (!http.Request.Headers.TryGetValue("X-Import-Key", out var fournie)) return false;

            // Comparaison à temps constant : un `==` sur une chaîne s'arrête au
            // premier caractère différent, et ce temps de réponse se mesure.
            return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(fournie.ToString()),
                System.Text.Encoding.UTF8.GetBytes(attendue));
        }));
});

// ---------------------------------------------------------------------------
// Injections
// ---------------------------------------------------------------------------
/*
 * Compression des réponses.
 *
 * Le JSON de l'API est très répétitif — les mêmes noms de champs sur chaque
 * ligne, le libellé de la matière et le prénom du professeur recopiés à chaque
 * fiche. C'est exactement ce qu'un compresseur avale : mesuré sur la liste de
 * trois cents fiches de révision, 167 Ko tombent sous les 25.
 *
 * Sur HTTPS et pour des réponses issues de données authentifiées, la
 * compression a été associée à des attaques par recoupement (BREACH). Le risque
 * suppose que l'attaquant puisse injecter du texte choisi DANS la réponse et en
 * observer la taille — ce qui n'est pas le cas ici. On l'active donc aussi en
 * HTTPS, faute de quoi elle ne servirait jamais en production.
 *
 * Le flux SSE du chat en est EXCLU : un compresseur met le texte en tampon, ce
 * qui réintroduirait exactement l'attente qu'on a passé des jours à supprimer.
 */
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();

    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        ["application/json", "image/svg+xml"]);

    // Ni l'audio ni le flux d'événements : le premier est déjà compressé, le
    // second doit partir octet par octet.
    options.ExcludedMimeTypes = ["text/event-stream", "audio/pcm", "audio/mpeg", "audio/wav"];
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserAccessor, CurrentUserAccessor>();

builder.Services.AddScoped<IParentRepository, ParentRepository>();
builder.Services.AddScoped<IEleveRepository, EleveRepository>();
builder.Services.AddScoped<IOrientationRepository, OrientationRepository>();
builder.Services.AddScoped<IRapportOrientationRepository, RapportOrientationRepository>();
builder.Services.AddScoped<IFichesDeCoursRepository, FichesDeCoursRepository>();
builder.Services.AddScoped<ICreditsFichesRepository, CreditsFichesRepository>();
builder.Services.AddScoped<IBilansRedigesRepository, BilansRedigesRepository>();
builder.Services.AddScoped<IRolesRepository, RolesRepository>();
builder.Services.AddScoped<IMessagerieAdminRepository, MessagerieAdminRepository>();
// LES PIÈCES DES BROUILLONS SUR LE DISQUE (18/10/2026) : une racine de chemin, un singleton.
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IStockageBrouillonsMail,
    SchoolWebApp.Dal.Stockage.StockageBrouillonsMailDisque>();
builder.Services.AddSingleton<SchoolWebApp.Api.Services.IChiffrementBoites, SchoolWebApp.Api.Services.ChiffrementBoites>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.IBoitesAdminService, SchoolWebApp.Api.Services.BoitesAdminService>();
builder.Services.AddScoped<IReferentielRepository, ReferentielRepository>();

builder.Services.AddScoped<IParentService, ParentService>();
builder.Services.AddScoped<IEleveService, EleveService>();
builder.Services.AddScoped<IReferentielService, ReferentielService>();
builder.Services.AddScoped<ISignalementService, SignalementService>();

builder.Services.AddScoped<IConversationRepository, ConversationRepository>();
builder.Services.AddScoped<IMaitriseRepository, MaitriseRepository>();
builder.Services.AddScoped<IEcheanceReferentielRepository, EcheanceReferentielRepository>();
builder.Services.AddScoped<IProgrammeScolaireRepository, ProgrammeScolaireRepository>();
builder.Services.AddScoped<IEvaluationRepository, EvaluationRepository>();
builder.Services.AddScoped<IRapportRepository, RapportRepository>();
builder.Services.AddScoped<IFicheRepository, FicheRepository>();
builder.Services.AddScoped<IDicteeRepository, DicteeRepository>();
// L ARCHIVE AUDIO EST UN SINGLETON : elle ne porte qu une racine de chemin,
// relue a chaque appel depuis le disque. Rien a etendre par requete.
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IArchiveAudio,
    SchoolWebApp.Dal.Stockage.ArchiveAudioDisque>();

builder.Services.AddScoped<IComprehensionOraleRepository, ComprehensionOraleRepository>();
builder.Services.AddScoped<IExpressionOraleRepository, ExpressionOraleRepository>();
builder.Services.AddScoped<IExpressionEcriteRepository, ExpressionEcriteRepository>();
builder.Services.AddScoped<IEvaluationPrevueRepository, EvaluationPrevueRepository>();
builder.Services.AddScoped<IControleScolaireRepository, ControleScolaireRepository>();
// LES EXAMENS BLANCS (23/11/2026) : leurs lignes en base, leurs fichiers dans le sous-dossier examens-blancs/.
builder.Services.AddScoped<IExamenBlancRepository, ExamenBlancRepository>();
// LES ANNALES (29/11/2026) : sujets de l'année précédente, fiches de structure, recherche annuelle.
builder.Services.AddScoped<IAnnaleRepository, AnnaleRepository>();
// LES CONVERSIONS META (01/12/2026) : repère publicitaire du parent, StartTrial et Subscribe envoyés par le serveur.
// Le jeton (Meta__JetonConversions) ne vient que de la configuration ; sans lui, rien ne part.
builder.Services.AddScoped<IRepereMetaRepository, SchoolWebApp.Dal.Repositories.RepereMetaRepository>();
builder.Services.Configure<SchoolWebApp.Api.Services.Publicite.OptionsMeta>(
    builder.Configuration.GetSection(SchoolWebApp.Api.Services.Publicite.OptionsMeta.Section));
builder.Services.AddHttpClient<SchoolWebApp.Api.Services.Publicite.IConversionsMetaService,
    SchoolWebApp.Api.Services.Publicite.ConversionsMetaService>(client => client.Timeout = TimeSpan.FromSeconds(10));
// COURSE REPÈRE / ESSAI (06/12/2026) : l'essai né avec la fiche (ParentService) prévient Meta si le repère l'a précédé.
builder.Services.AddScoped<SchoolWebApp.Domain.Services.ISignalEssaiOuvert, SchoolWebApp.Api.Services.Publicite.SignalEssaiOuvert>();
builder.Services.AddScoped<ICalendrierExamensRepository, CalendrierExamensRepository>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.CalendrierExamensService>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.ExamensBlancsService>();
// Étape 2 : lire les photos et PDF, ranger les documents en dossiers par notion (ExamensBlancsWorker).
builder.Services.AddScoped<SchoolWebApp.Api.Services.LecteurExamensBlancs>();
builder.Services.AddScoped<IExamenRepository, ExamenRepository>();
builder.Services.AddScoped<ISignalementRepository, SignalementRepository>();
builder.Services.AddScoped<IJeuxDeTestsRepository, JeuxDeTestsRepository>();
builder.Services.AddScoped<IMotsVerifiesRepository, MotsVerifiesRepository>();
// LES IMAGES DES PLANCHES SUR LE DISQUE (15/10/2026) : un singleton, il ne
// porte qu une racine de chemin.
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IStockagePlanches,
    SchoolWebApp.Dal.Stockage.StockagePlanchesDisque>();
builder.Services.AddScoped<IPlancheRepository, PlancheRepository>();
builder.Services.AddScoped<ISessionEleveRepository, SessionEleveRepository>();

// AddMemoryCache est idempotent (TryAdd) : il est appelé ici parce que le
// service des planches en dépend et que rien d'autre ne garantit sa présence.
builder.Services.AddMemoryCache();

// Les QR codes du scanner de séance : dix minutes de vie, en mémoire. Singleton
// par nécessité — le jeton créé par l'ordinateur doit être retrouvé par la
// requête du téléphone. Voir JetonsScanMobile pour la limite d'instance unique.
builder.Services.AddSingleton<SchoolWebApp.Api.Services.ScanMobile.JetonsScanMobile>();

// L'identification d'une planche par son empreinte, auprès de Wikimedia.
// Un client nommé plutôt qu'un `new HttpClient()` : c'est lui qui porte l'agent
// utilisateur que Wikimedia exige, et il refuse les anonymes.
builder.Services.AddHttpClient<IOrigineCommonsService, OrigineCommonsService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mimia-Planches/1.0 (https://mimia.fr; contact@mimia.fr)");
});
builder.Services.AddScoped<IBibliothequePlanchesService, BibliothequePlanchesService>();
builder.Services.AddScoped<IReglageRepository, ReglageRepository>();
builder.Services.AddScoped<IMesureVoixRepository, MesureVoixRepository>();
builder.Services.AddScoped<ICatalogueStripeService, CatalogueStripeService>();
builder.Services.AddScoped<ICaisseStripeService, CaisseStripeService>();
builder.Services.AddScoped<IEvenementsStripeService, EvenementsStripeService>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.Paiement.IMailPaiementRefuseService, SchoolWebApp.Api.Services.Paiement.MailPaiementRefuseService>();
builder.Services.AddScoped<SchoolWebApp.Domain.Repositories.ICodesPromoRepository, SchoolWebApp.Dal.Repositories.CodesPromoRepository>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.Paiement.ICodesPromoService, SchoolWebApp.Api.Services.Paiement.CodesPromoService>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.Paiement.IFacturesStripe, SchoolWebApp.Api.Services.Paiement.FacturesStripe>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.Paiement.ICodePromoMail, SchoolWebApp.Api.Services.Paiement.CodePromoMailService>();
// LA FIN D'ESSAI QUAND LE TEMPS EST ÉPUISÉ (Min's, 05/12/2026, 4622) : envoyée par AlerteQuotaService (file des alertes).
builder.Services.AddScoped<SchoolWebApp.Api.Services.Paiement.IMailEssaiTempsEpuiseService, SchoolWebApp.Api.Services.Paiement.MailEssaiTempsEpuiseService>();
// Le sel des empreintes d'adresses passe par la configuration : il ne doit
// jamais vivre dans la base qu'il protège. Absent, la garde de l'essai
// fonctionne toujours — voir la note sur `EssaiConsomme`.
builder.Services.AddScoped<IAbonnementRepository>(fournisseur =>
    new AbonnementRepository(
        fournisseur.GetRequiredService<SchoolWebAppDatabaseContext>(),
        builder.Configuration["Essai:Sel"]
            ?? Environment.GetEnvironmentVariable("MIMIA_SEL_ESSAI"),
        fournisseur.GetRequiredService<SchoolWebApp.Domain.Services.IComptesProteges>()));
builder.Services.AddScoped<IAdminRepository, AdminRepository>();

// Le journal des appels de fond : sans lui, seule la moitié de la facture
// Claude est visible — le dialogue — et les workers dépensent en silence.
// Singleton : il ouvre sa propre portée à chaque écriture, ce qui le rend
// appelable depuis les workers comme depuis les services de requête.
builder.Services.AddSingleton<IJournalClaudeRepository, JournalClaudeRepository>();
builder.Services.AddScoped<IConversationService, ConversationService>();
builder.Services.AddScoped<IMaitriseService, MaitriseService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<IAvisRepository, AvisRepository>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.ICadeauAvisService, SchoolWebApp.Api.Services.CadeauAvisService>();
builder.Services.AddScoped<SchoolWebApp.Domain.Repositories.IDemandeAvisRepository, SchoolWebApp.Dal.Repositories.DemandeAvisRepository>();
builder.Services.AddScoped<IPromoRepository, PromoRepository>();
builder.Services.AddScoped<IIdeeRepository, IdeeRepository>();
builder.Services.AddScoped<IModeleMailRepository, ModeleMailRepository>();
// LES PIÈCES DES TEMPLATES SUR LE DISQUE (18/10/2026) : une racine de chemin, un singleton.
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IStockageSignalements,
    SchoolWebApp.Dal.Stockage.StockageSignalementsDisque>();
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IStockageModelesMail,
    SchoolWebApp.Dal.Stockage.StockageModelesMailDisque>();
// LE COURS DES CONTRÔLES SUR LE DISQUE (04/11/2026) : consultable par l'élève, purgé une semaine après.
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IStockageCoursControles,
    SchoolWebApp.Dal.Stockage.StockageCoursControlesDisque>();
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IStockageExamensBlancs,
    SchoolWebApp.Dal.Stockage.StockageExamensBlancsDisque>();
// LES PDF DES ANNALES (29/11/2026) : sous-dossier « annales/ » du même disque, créé par l'API elle-même.
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IStockageAnnales,
    SchoolWebApp.Dal.Stockage.StockageAnnalesDisque>();
// Sans état, et appuyé sur le service de diffusion qui est lui-même un
// singleton : un template se compose comme un message tapé à la main.
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Notifications.IComposeurModeleMail,
    SchoolWebApp.Api.Services.Notifications.ComposeurModeleMail>();

// Les courriels automatiques programmés, le journal de leurs envois et les
// liens de désabonnement. Le jeton est un singleton : sa clé est lue une fois,
// et une clé jetable de développement doit rester la même pour toute la
// session, sans quoi les liens envoyés le matin ne marcheraient plus l'après-midi.
builder.Services.AddScoped<IEnvoiAutomatiqueRepository, EnvoiAutomatiqueRepository>();
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Notifications.IJetonDesabonnement,
    SchoolWebApp.Api.Services.Notifications.JetonDesabonnement>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.Notifications.IEnvoisAutomatiquesService,
    SchoolWebApp.Api.Services.Notifications.EnvoisAutomatiquesService>();
// La relance « essai pas encore commencé » (07/12/2026) : passée par le même planificateur, toutes les 5 minutes.
builder.Services.AddScoped<SchoolWebApp.Api.Services.Notifications.IRelanceEssaiNonCommenceService,
    SchoolWebApp.Api.Services.Notifications.RelanceEssaiNonCommenceService>();
// La demande d'avis après 1 h de cours (08/12/2026) : même planificateur.
builder.Services.AddScoped<SchoolWebApp.Api.Services.Notifications.IDemandeAvis1hService,
    SchoolWebApp.Api.Services.Notifications.DemandeAvis1hService>();
// MAILS PERTINENTS (13/12/2026, oui 7231) : plafond « un courriel non transactionnel par 24 h » et accueil des nouveaux parents.
builder.Services.AddScoped<SchoolWebApp.Api.Services.Notifications.IPlafondMarketing,
    SchoolWebApp.Api.Services.Notifications.PlafondMarketingService>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.Notifications.IBienvenueService,
    SchoolWebApp.Api.Services.Notifications.BienvenueService>();
// Le 1er cours de l'essai (12/12/2026) : suivi pour le parent, rappel à l'heure choisie et compte rendu (même planificateur).
builder.Services.AddScoped<ISuiviEssaiRepository, SuiviEssaiRepository>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.Notifications.IPremierCoursEssaiService,
    SchoolWebApp.Api.Services.Notifications.PremierCoursEssaiService>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.EnvoisAutomatiquesWorker>();
builder.Services.AddScoped<IBannissementRepository, BannissementRepository>();
builder.Services.AddScoped<IVerrouBannissement, VerrouBannissement>();
builder.Services.AddScoped<IOffreLancementService, OffreLancementService>();
builder.Services.AddSingleton<SchoolWebApp.Api.Services.ComptesProteges>();
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IComptesProteges>(
    fournisseur => fournisseur.GetRequiredService<SchoolWebApp.Api.Services.ComptesProteges>());

builder.Services.AddScoped<IEleveViewModelBuilder, EleveViewModelBuilder>();
builder.Services.AddScoped<IReferentielViewModelBuilder, ReferentielViewModelBuilder>();
builder.Services.AddScoped<IChatViewModelBuilder, ChatViewModelBuilder>();
builder.Services.AddScoped<IChatContexteResolver, ChatContexteResolver>();

// ---------------------------------------------------------------------------
// Claude — la clé vient de ANTHROPIC_API_KEY (user-secrets en dev,
// variable d'environnement en production). Jamais d'appsettings versionné.
// Le client est thread-safe et sans état : singleton.
// ---------------------------------------------------------------------------
builder.Services.Configure<OptionsClaude>(builder.Configuration.GetSection(OptionsClaude.Section));

// La clé passe par IConfiguration, donc elle accepte n'importe quelle source :
// user-secrets en dev, variable d'environnement sur le VPS, secret Docker,
// coffre cloud. On retombe sur ANTHROPIC_API_KEY, que le SDK lit nativement.
//
// `user-secrets` seul ne suffirait pas : ASP.NET ne charge ce fournisseur
// qu'en Development, il est ignoré en production.
builder.Services.AddSingleton(_ =>
{
    var cle = builder.Configuration["Claude:ApiKey"]
              ?? Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");

    return string.IsNullOrWhiteSpace(cle)
        ? new AnthropicClient()
        : new AnthropicClient { ApiKey = cle };
});

builder.Services.AddScoped<IAgentPedagogiqueService, AgentPedagogiqueService>();

// LES JEUX QUE LE PROFESSEUR PEUT PROPOSER — Camara, le 23/09/2026. Le
// catalogue est lu une fois depuis la ressource embarquée (singleton) ; le
// service qui filtre pour un élève lit les réglages et la maîtrise (scoped).
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Jeux.CatalogueJeux>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.Jeux.IJeuxService,
    SchoolWebApp.Api.Services.Jeux.JeuxService>();
// Et le catalogue se relit depuis le site toutes les heures : publier le
// front suffit à ce que les professeurs connaissent un nouveau jeu.
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.CatalogueJeuxWorker>();

// ---------------------------------------------------------------------------
// Synthèse vocale — la voix des professeurs.
//
// Même logique de clé que Claude : configuration d'abord, variable
// d'environnement ensuite. Sans clé, le service se déclare indisponible et le
// front bascule sur la voix du navigateur au lieu de rester muet.
// ---------------------------------------------------------------------------
// ---------------------------------------------------------------------------
// Stripe
// ---------------------------------------------------------------------------
builder.Services.Configure<ExemptionFacturation>(
    builder.Configuration.GetSection(ExemptionFacturation.Section));

builder.Services.Configure<OptionsStripe>(options =>
{
    builder.Configuration.GetSection(OptionsStripe.Section).Bind(options);
    options.CleSecrete ??= Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY");
    options.SecretWebhook ??= Environment.GetEnvironmentVariable("STRIPE_WEBHOOK_SECRET");
});

builder.Services.Configure<OptionsVoix>(options =>
{
    builder.Configuration.GetSection(OptionsVoix.Section).Bind(options);
    options.ApiKey ??= Environment.GetEnvironmentVariable("OPENAI_API_KEY");
});

// La transcription tient une liaison WebSocket sortante : pas de client HTTP à
// injecter, mais une durée de vie par requête comme le reste.
builder.Services.AddScoped<ITranscriptionTempsReelService, TranscriptionTempsReelService>();

// Les syllabes du CP : voir RegleVerificationSon.
// Un son n'est jugé que s'il a été testé : voir ReglesSonsVerifies.
builder.Services.AddSingleton<FiabiliteDesSons>();
builder.Services.AddSingleton<IFiabiliteDesSons>(services => services.GetRequiredService<FiabiliteDesSons>());
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.TestDesSonsWorker>();
builder.Services.AddHttpClient(nameof(SchoolWebApp.Api.Workers.TestDesSonsWorker), client =>
{
    // La synthèse dépasse parfois vingt secondes, mesuré le 04/11/2026 ; aucun enfant n'attend ce test.
    client.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddHttpClient<IVerificationSonService, VerificationSonService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});

// Le façonnage des passages d'écoute lents : un cache mémoire par passage,
// donc un singleton — le même texte n'est découpé qu'une fois par processus.
builder.Services.AddSingleton<IFaconneurEcoute, FaconneurEcoute>();

// L'annonce des changements de réglage aux navigateurs ouverts. Singleton :
// il tient la liste des écoutes en cours, qui survit aux requêtes — un
// service à durée de vie de requête n'aurait personne à qui parler.
builder.Services.AddSingleton<IDiffusionReglages, DiffusionReglages>();

// LA SALLE D'ATTENTE, en un seul exemplaire pour la même raison : elle tient
// la liste de ceux qui sont entrés et de ceux qui patientent. Un service à
// durée de vie de requête recommencerait la file à zéro à chaque appel.
builder.Services.AddSingleton<
    SchoolWebApp.Api.Services.Affluence.ISalleDAttente,
    SchoolWebApp.Api.Services.Affluence.SalleDAttente>();
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Affluence.ReglageAffluence>();

// Ce que la voix demande à Google, compté pour les jauges de l'administration.
builder.Services.AddSingleton<CompteurGemini>();

// Et quand Google dit « plus aujourd'hui », la surveillance le constate tout de
// suite : carte à l'orange, alerte Telegram — voir AlerteQuotaGemini.
builder.Services.AddHostedService<SchoolWebApp.Api.Services.Fournisseurs.AlerteQuotaGemini>();

builder.Services.AddHttpClient<ISyntheseVocaleService, SyntheseVocaleService>(client =>
{
    // Une phrase courte revient en moins d'une seconde ; au-delà de 30 s c'est
    // que le service ne répondra pas, et l'élève attend devant un écran muet.
    client.Timeout = TimeSpan.FromSeconds(30);
});

// ---------------------------------------------------------------------------
// Bilan hebdomadaire envoyé aux parents.
// ---------------------------------------------------------------------------
builder.Services.Configure<OptionsEmail>(options =>
{
    builder.Configuration.GetSection(OptionsEmail.Section).Bind(options);
    options.SenderPassword = string.IsNullOrWhiteSpace(options.SenderPassword)
        ? Environment.GetEnvironmentVariable("SMTP_PASSWORD")
        : options.SenderPassword;
    options.UrlSite = builder.Configuration["Clients:Spa:Url"] ?? options.UrlSite;
});

// LE SERVICE D'ENVOI, AVEC LA LISTE DES BANNIS DEVANT — Camara, le 15/09/2026 :
// une adresse bannie ne reçoit plus rien du tout. Tout ce qui demande
// `IServiceEmail` (bilans, diffusions, alertes, courriels automatiques) reçoit
// l'enveloppe filtrée ; le service réel n'est jamais demandé directement.
builder.Services.AddScoped<ServiceEmail>();
builder.Services.AddScoped<IFiltreEnvoi, SchoolWebApp.Api.Services.FiltreEnvoiBannissement>();
// L'HISTORIQUE DES COURRIELS (Camara, 06/12/2026) : par-dessus le filtre, chaque courriel réellement parti est noté
// (Admin › Historique des mails). Jamais bloquant pour l'envoi.
builder.Services.AddScoped<SchoolWebApp.Domain.Repositories.IJournalMailRepository, SchoolWebApp.Dal.Repositories.JournalMailRepository>();
// LES ADRESSES EN COPIE (Camara, 13/12/2026) : l'enveloppe la plus extérieure ; chaque courriel adressé à un compte
// part aussi à ses adresses en copie, qui traversent ensuite le filtre des bannis et l'historique comme les autres.
builder.Services.AddScoped<IServiceEmail>(fournisseur => new SchoolWebApp.Api.Services.Notifications.ServiceEmailCopies(
    new SchoolWebApp.Api.Services.Notifications.ServiceEmailJournal(
        new ServiceEmailFiltre(
            fournisseur.GetRequiredService<ServiceEmail>(),
            fournisseur.GetRequiredService<IFiltreEnvoi>(),
            fournisseur.GetRequiredService<ILogger<ServiceEmailFiltre>>()),
        fournisseur.GetRequiredService<SchoolWebApp.Domain.Repositories.IJournalMailRepository>(),
        fournisseur.GetRequiredService<ILogger<SchoolWebApp.Api.Services.Notifications.ServiceEmailJournal>>()),
    fournisseur.GetRequiredService<SchoolWebApp.Domain.Repositories.IParentRepository>(),
    fournisseur.GetRequiredService<ILogger<SchoolWebApp.Api.Services.Notifications.ServiceEmailCopies>>()));

// ---------------------------------------------------------------------------
// La boîte de support, lue et répondue depuis l'administration.
//
// Ses identifiants sont DISTINCTS de ceux des courriels transactionnels : ces
// derniers partent de no-reply@mimia.fr, une adresse que personne ne lit. Une
// réponse au support doit partir de support@mimia.fr, sinon la réponse du
// parent se perd.
//
// Le mot de passe peut venir de l'environnement, comme celui du SMTP : c'est
// ce qui permet de ne pas l'écrire dans un fichier sur le serveur.
// ---------------------------------------------------------------------------
builder.Services.Configure<OptionsMessagerie>(options =>
{
    builder.Configuration.GetSection(OptionsMessagerie.Section).Bind(options);
    options.MotDePasse = string.IsNullOrWhiteSpace(options.MotDePasse)
        ? Environment.GetEnvironmentVariable("SUPPORT_PASSWORD")
        : options.MotDePasse;
});

builder.Services.AddScoped<IMessagerieService, MessagerieService>();
builder.Services.AddScoped<IBilanRepository, BilanRepository>();
builder.Services.AddScoped<IRedacteurBilanService, RedacteurBilanService>();
builder.Services.AddScoped<IEnvoiBilansService, EnvoiBilansService>();
builder.Services.AddHostedService<BilanHebdomadaireWorker>();

// ---------------------------------------------------------------------------
// Observation des compétences : la mémoire longue du professeur.
// Tourne après les séances, jamais pendant — la conversation ne doit rien
// attendre de plus qu'elle n'attend déjà.
// ---------------------------------------------------------------------------
builder.Services.AddScoped<IObservateurCompetencesService, ObservateurCompetencesService>();
builder.Services.AddScoped<IPlanificateurControleService, PlanificateurControleService>();
// Le cours importé avec un contrôle : une porte pour l'ordinateur et le téléphone.
builder.Services.AddScoped<SchoolWebApp.Api.Services.CoursDuControleService>();

// Singleton : la file traverse les requêtes. Un contrôleur y dépose, le
// worker y puise.
builder.Services.AddSingleton<IFileObservation, FileObservation>();
builder.Services.AddHostedService<ObservationWorker>();

// Même recette pour les séances quittées avant l'heure : « Quitter le
// cours » dépose une demande de conclusion, le worker s'en charge hors de
// la requête HTTP — voir ChatViewModelBuilder.MarquerSortieAsync.
builder.Services.AddSingleton<IFileConclusion, FileConclusion>();
builder.Services.AddHostedService<ConclusionAnticipeeWorker>();

// Singleton : la liste des onglets d'administration abonnés doit survivre
// entre les requêtes, et être la MÊME pour tout le monde qui publie.
builder.Services.AddSingleton<
    SchoolWebApp.Api.Services.Notifications.IEvenementsAdminHub,
    SchoolWebApp.Api.Services.Notifications.EvenementsAdminHub>();

// Alertes de quota : la file est un singleton (elle traverse les requêtes), le
// service qui envoie le mail est scopé comme le DbContext dont il dépend.
// Purge RGPD : efface les échanges verbatim des conversations passé douze
// mois. La `DatePurge` était posée depuis toujours sur chaque conversation,
// mais personne ne l'appliquait — la base portait une promesse que rien ne
// tenait, et la politique de confidentialité s'apprêtait à la publier.
builder.Services.AddHostedService<PurgeConversationsWorker>();

// Garde le noyau du prompt chaud dans le cache d'Anthropic entre deux
// séances : un appel de 0,0135 $ toutes les cinquante minutes, contre 0,27 $
// par ouverture à froid — voir RechauffeurCacheWorker.
builder.Services.AddHostedService<RechauffeurCacheWorker>();

// La veille des tarifs d'Anthropic, d'OpenAI et de Google : une lecture par
// jour de leur page de tarifs, les nouveaux prix appliqués à nos calculs et
// annoncés sur Telegram — voir VeilleTarifsWorker.
builder.Services.AddHostedService<VeilleTarifsAnthropicWorker>();
builder.Services.AddHostedService<VeilleTarifsOpenAiWorker>();
builder.Services.AddHostedService<VeilleTarifsGeminiWorker>();

// Le calendrier scolaire officiel (data.education.gouv.fr), resynchronisé
// une fois par jour — voir CalendrierScolaireSyncWorker pour ce que ça
// remplace : la ressaisie annuelle à la main, oubliée à coup sûr un été.
builder.Services.AddHttpClient<ICalendrierScolaireApiService, CalendrierScolaireApiService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mimia-Calendrier/1.0 (https://mimia.fr; contact@mimia.fr)");
});
builder.Services.AddHostedService<CalendrierScolaireSyncWorker>();

// LA CONSEILLÈRE D'ORIENTATION (11/10/2026) : l'offre des lycées, lue chaque
// semaine dans l'open data de l'Onisep et l'Annuaire de l'éducation — voir
// ImportOrientationService. Le fichier des formations pèse ~60 Mo : la minute
// par défaut ne suffirait pas.
builder.Services.AddHttpClient<SchoolWebApp.Api.Services.Orientation.IImportOrientationService,
    SchoolWebApp.Api.Services.Orientation.ImportOrientationService>(client =>
{
    client.Timeout = TimeSpan.FromMinutes(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mimia-Orientation/1.0 (https://mimia.fr; contact@mimia.fr)");
});
// La recherche d'un établissement dans l'Annuaire, pour le parent.
builder.Services.AddHttpClient<SchoolWebApp.Api.Services.Orientation.IAnnuaireEtablissementsService,
    SchoolWebApp.Api.Services.Orientation.AnnuaireEtablissementsService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mimia-Orientation/1.0 (https://mimia.fr; contact@mimia.fr)");
});
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.ImportOrientationWorker>();

// UN VRAI USER-AGENT, PAS CELUI PAR DÉFAUT DE .NET : un site gouvernemental
// peut bloquer un client anonyme sans le dire — un timeout ou un refus
// silencieux serait alors pris pour « la page a disparu », à tort.
builder.Services.AddHttpClient<IVeilleReferentielService, VeilleReferentielService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mimia-VeilleReferentiel/1.0 (https://mimia.fr; contact@mimia.fr)");
})
// LES COPIES DE L'INTERNET ARCHIVE ARRIVENT COMPRESSÉES (15/10/2026) : la version
// brute rend les octets d'origine, gzip compris. Sans décompression, la page
// passait pour du bruit et la copie était écartée.
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AutomaticDecompression = System.Net.DecompressionMethods.All,
});
builder.Services.AddHostedService<EcheanceReferentielWorker>();

// La transcription tourne AVANT la purge des octets, et c'est vital : le
// dépôt refuse d'effacer un document non transcrit, donc un worker absent ne
// perd rien — il fait juste enfler la base.
//
// Singleton comme la sonnette des planches : le contrôleur qui reçoit le
// document doit pouvoir réveiller CE worker-là. Deux instances ne se
// verraient jamais.
builder.Services.AddSingleton<SchoolWebApp.Api.Workers.ReveilDocuments>();
// La lecture des documents d'élève, partagée par le worker (pièces jointes,
// cours d'un contrôle) et la séance de préparation, qui lit un cours pas
// encore transcrit plutôt que de préparer sans lui.
builder.Services.AddSingleton<SchoolWebApp.Api.Services.PiecesJointes.TranscripteurDocuments>();
builder.Services.AddHostedService<TranscriptionDocumentsWorker>();

// Les fiches de révision tirées du cours de l'élève (14/10/2026) : la
// sonnette est le rendez-vous entre le contrôleur, qui sonne, et la tâche
// de fond, qui écoute — un singleton, sinon ils ne se verraient jamais.
builder.Services.AddSingleton<SchoolWebApp.Api.Workers.ReveilFichesDeCours>();
builder.Services.AddSingleton<SchoolWebApp.Api.Services.MesFiches.RedacteurFichesService>();
builder.Services.AddSingleton<SchoolWebApp.Api.Services.MesFiches.EntrainementFicheService>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.MesFiches.QuotaFichesService>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.Paiement.AccesForfaitService>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.MesFiches.ImportCoursService>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.FichesDeCoursWorker>();

// LES PODCASTS AUDIO DE L'ÉLÈVE (15/11/2026) : le même chemin que les fiches, une autre nature (voir NatureCours.cs).
// Leur audio sur le disque, sous la racine de l'audio des archives (Stockage:Audio).
builder.Services.AddSingleton<SchoolWebApp.Api.Workers.ReveilPodcasts>();
builder.Services.AddSingleton<SchoolWebApp.Api.Workers.ProgressionPodcasts>();
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Podcasts.RedacteurPodcastService>();
builder.Services.AddSingleton<SchoolWebApp.Domain.Services.IStockagePodcasts, SchoolWebApp.Dal.Stockage.StockagePodcastsDisque>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.PodcastsWorker>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.DeplacementPlanchesWorker>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.DeplacementPiecesModelesWorker>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.PurgePiecesSignalementsWorker>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.PurgeReperesMetaWorker>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.PurgeCoursControlesWorker>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.PurgeExamensBlancsWorker>();
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.ExamensBlancsWorker>();

// LES ANNALES (29/11/2026) : recherche annuelle des sujets, fiches, alertes Telegram. Un seul travail à la fois.
builder.Services.AddSingleton<SchoolWebApp.Api.Services.AnnalesExamens.AnnalesTravaux>();
builder.Services.AddScoped<SchoolWebApp.Api.Services.AnnalesExamens.AnnalesService>();
// La fiche d'une séance de brevet blanc ou bac blanc où l'enfant est prêt (voir AgentPedagogiqueService.ContexteAnnale).
builder.Services.AddScoped<SchoolWebApp.Api.Services.AnnalesExamens.FichesAnnalesSeance>();
builder.Services.AddHttpClient(SchoolWebApp.Api.Services.AnnalesExamens.AnnalesService.NomClientHttp, client =>
{
    // Une centaine de PDF de 0,5 à 5 Mo : une minute chacun au plus. Un client qui se présente honnêtement.
    client.Timeout = TimeSpan.FromSeconds(60);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mimia-Annales/1.0 (https://mimia.fr; contact@mimia.fr)");
})
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AutomaticDecompression = System.Net.DecompressionMethods.All,
});
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.AnnalesWorker>();

// Décrire les planches importées : sans ça, le professeur affiche une figure
// qu'il n'a jamais vue et interroge dessus au hasard de ce qu'il croit y être.
// Singleton : c'est le point de rendez-vous entre le contrôleur d'import, qui
// sonne, et le worker, qui écoute. Deux instances ne se verraient jamais.
builder.Services.AddSingleton<SchoolWebApp.Api.Workers.ReveilPlanches>();

// ENREGISTRÉ DEUX FOIS, ET C'EST VOULU. `AddHostedService<T>()` seul crée une
// instance que personne d'autre ne peut atteindre — or l'import a besoin de lui
// parler pour faire décrire SA planche tout de suite. On enregistre donc le
// singleton, puis on demande à l'hôte d'utiliser CELUI-LÀ : un seul objet, deux
// portes d'entrée.
builder.Services.AddSingleton<DescriptionPlanchesWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<DescriptionPlanchesWorker>());

builder.Services.AddSingleton<IFileAlertesQuota, FileAlertesQuota>();
builder.Services.AddScoped<IAlerteQuotaService, AlerteQuotaService>();
builder.Services.AddHostedService<AlerteQuotaWorker>();

// L'onglet « Anthropic / OpenAI » : un essai minuscule chez chaque fournisseur,
// toutes les trente minutes, et un courriel quand l'un des deux refuse.
// L'état est un singleton parce que le worker l'écrit et que l'écran le lit.
builder.Services.AddSingleton<SchoolWebApp.Api.Services.Fournisseurs.EtatFournisseurs>();
builder.Services.AddHttpClient<SchoolWebApp.Api.Services.Fournisseurs.SurveillanceFournisseurs>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.SurveillanceFournisseursWorker>();

// LES COURRIELS QUI ARRIVENT (19/10/2026) : notification à l'administrateur
// connecté, et groupe Telegram des emails pour les boîtes de TelegramEmails.
builder.Services.AddHostedService<SchoolWebApp.Api.Workers.SurveillanceBoitesWorker>();

var app = builder.Build();

// Garde-fou de paiement, AVANT que la moindre requête soit servie.
//
// Une clé de production (sk_live_) en développement débiterait de vraies cartes
// à chaque essai. On refuse de démarrer plutôt que de le signaler : un
// avertissement se lit après coup, quand l'argent est déjà parti.
app.Services.GetRequiredService<IOptions<OptionsStripe>>().Value.Verifier(
    app.Environment.IsDevelopment(),
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Stripe"));

// Même garde, pour le courrier.
//
// `RedirectionDev` détourne TOUT le courrier vers une seule boîte. En
// production, plus aucun parent ne recevrait ni bilan, ni bienvenue, ni
// confirmation — sans la moindre erreur nulle part. Une panne totale et
// silencieuse, qu'on ne découvrirait que par une réclamation.
app.Services.GetRequiredService<IOptions<OptionsEmail>>().Value.Verifier(
    app.Environment.IsDevelopment(),
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Courrier"));

// ---------------------------------------------------------------------------
// MIGRATION DE LA BASE : LA RÈGLE DÉPEND DE L'ENVIRONNEMENT.
//
// PRODUCTION — on applique TOUJOURS les migrations en attente.
//
//   Le test précédent était « migrer seulement si la base n'existe pas ». Il
//   protégeait le poste de développement, mais il avait une conséquence qu'on
//   n'avait pas vue : la base de production existe, donc elle n'était JAMAIS
//   migrée. Un déploiement livrait du code qui attendait des colonnes absentes,
//   et toutes les routes qui les touchaient répondaient 500 — un site en panne
//   après une mise en ligne réussie.
//
//   Le déploiement devient donc auto-suffisant : publier et redémarrer suffit,
//   il n'y a plus de script SQL à ne pas oublier de lancer à côté.
//
// DÉVELOPPEMENT — LES MIGRATIONS S'APPLIQUENT AUSSI, ET C'EST UN CHANGEMENT.
//
//   La protection d'origine s'en tenait à `dotnet ef database update` en local,
//   pour ne pas bousculer un jeu d'essai en changeant de branche. L'expérience
//   a tranché dans l'autre sens : le code partait avec sa migration, la base
//   locale restait en arrière, et l'API répondait 500 sur les routes qui
//   touchaient aux colonnes neuves. Le symptôme ne dit rien de sa cause — on
//   cherche un défaut dans le code alors que c'est le schéma qui manque.
//
//   Le risque évité était théorique, celui qu'on subissait était quotidien.
//
// Migrate() ne rejoue rien : il lit `__EFMigrationsHistory` et n'applique que ce
// qui manque. Sur une base à jour, il ne fait rien. EF pose au passage un verrou
// exclusif, ce qui protège du cas où deux instances démarreraient ensemble.
//
// En cas d'échec, le démarrage s'arrête : mieux vaut un service qui ne monte pas
// — visible tout de suite — qu'un service qui répond 500 sur la moitié de ses
// routes sans qu'on sache pourquoi.
// ---------------------------------------------------------------------------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SchoolWebAppDatabaseContext>();
    var retries = 10;
    while (retries > 0)
    {
        try
        {
            if (!db.Database.CanConnect())
            {
                db.Database.Migrate();
                Console.WriteLine("Base de donnees creee avec succes.");
            }
            else
            {
                var enAttente = db.Database.GetPendingMigrations().ToList();

                if (enAttente.Count > 0)
                {
                    Console.WriteLine(
                        $"{enAttente.Count} migration(s) en attente : {string.Join(", ", enAttente)}");

                    db.Database.Migrate();
                    Console.WriteLine("Migrations appliquees.");
                }
            }

            // Référentiel (niveaux, matières, graphe de compétences).
            // Idempotent : n'insère que ce qui manque, donc sûr à chaque démarrage.
            await ReferentielSeeder.SeedAsync(db);
            await EcheanceReferentielSeeder.SeedAsync(db);
            await ExamenSeeder.SeedAsync(db);
            // Les dates officielles de la session 2027 (25/11/2026) : semées si absentes, jamais réécrites.
            await CalendrierExamensSeeder.SeedAsync(db);
            await MotsVerifiesSeeder.SeedAsync(db);
            await OffresSeeder.SeedAsync(db);

            // Les six courriels automatiques du menu. N'écrase jamais une ligne
            // existante : le texte et la programmation appartiennent à
            // l'administration dès qu'ils ont été semés.
            await ModelesMailSeeder.SeedAsync(db);

            // Les rôles système, et la reprise à l'identique des administrateurs
            // d'avant les rôles (17/10/2026).
            await RolesSeeder.SeedAsync(db);
            await SignaturesSeeder.SeedAsync(db);
            Console.WriteLine("Referentiel et grille tarifaire verifies.");

            // LE COUPE-CIRCUIT DU FLUX, RELU AU DÉMARRAGE. L'état de la
            // diffusion vit en mémoire — c'est ce qui lui évite d'interroger la
            // base dans chaque écoute. Sans cette lecture, un redémarrage
            // rallumerait donc une diffusion que l'administration avait éteinte,
            // et l'interrupteur ne tiendrait pas le premier `docker restart`.
            try
            {
                var fluxActif = await scope.ServiceProvider
                    .GetRequiredService<SchoolWebApp.Domain.Repositories.IReglageRepository>()
                    .EstActifAsync(SchoolWebApp.Api.Controllers.ReglagesController.FluxSse, true);

                scope.ServiceProvider
                    .GetRequiredService<SchoolWebApp.Domain.Services.IDiffusionReglages>()
                    .DefinirActif(fluxActif);

                if (!fluxActif)
                    Console.WriteLine("Diffusion temps reel ETEINTE par reglage.");
            }
            catch (Exception ex)
            {
                // Une lecture qui échoue laisse la diffusion allumée : c'est
                // l'état normal du produit, et elle ne coûte rien tant que
                // personne n'écoute.
                Console.WriteLine($"Lecture du reglage FLUX_SSE impossible : {ex.Message}");
            }

            // LES CARTES D'EXAMEN, VÉRIFIÉES À CHAQUE DÉMARRAGE : une faute de
            // frappe dans une partie retenue vide une carte sans rien faire
            // planter. Le relevé complet est dans l'administration, onglet
            // « Programme scolaire ».
            try
            {
                var verification = await scope.ServiceProvider
                    .GetRequiredService<SchoolWebApp.Domain.Repositories.IExamenRepository>()
                    .VerifierAsync();

                var cartes = verification.Sum(e => e.Epreuves.Count);
                var problemes = verification.Sum(e => e.NombreProblemes);

                Console.WriteLine($"Cartes d'examen verifiees : {cartes} cartes, {problemes} probleme(s).");

                foreach (var examen in verification)
                {
                    foreach (var probleme in examen.Problemes)
                        Console.WriteLine($"  [{examen.Code}] {probleme}");

                    foreach (var epreuve in examen.Epreuves)
                        foreach (var probleme in epreuve.Problemes)
                            Console.WriteLine($"  [{epreuve.Code}] {probleme}");
                }
            }
            catch (Exception ex)
            {
                // Un relevé qui échoue ne doit jamais empêcher le serveur de démarrer.
                Console.WriteLine($"Verification des cartes d'examen impossible : {ex.Message}");
            }

            // Trace la configuration Claude effective : c'est la première chose
            // qu'on veut vérifier quand une facture surprend.
            var claude = scope.ServiceProvider
                .GetRequiredService<Microsoft.Extensions.Options.IOptions<OptionsClaude>>().Value;
            Console.WriteLine(
                $"Claude — dialogue: {claude.ModeleDialogue} (effort {claude.EffortDialogue}), " +
                $"complexe: {claude.ModeleComplexe} (effort {claude.EffortComplexe}).");
            var cleClaude = app.Configuration["Claude:ApiKey"]
                            ?? Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
            Console.WriteLine(
                string.IsNullOrWhiteSpace(cleClaude)
                    ? "ATTENTION : aucune cle Claude (Claude:ApiKey ou ANTHROPIC_API_KEY) — le chat renverra une erreur."
                    : $"Cle Claude detectee (…{cleClaude[^6..]}).");

            var cleVoix = app.Configuration["Voix:ApiKey"]
                          ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            Console.WriteLine(
                string.IsNullOrWhiteSpace(cleVoix)
                    ? "ATTENTION : aucune cle de synthese vocale (Voix:ApiKey ou OPENAI_API_KEY) — repli sur la voix du navigateur."
                    : $"Cle de synthese vocale detectee (…{cleVoix[^6..]}).");

            break;
        }
        catch (Exception ex)
        {
            // Le message d'origine annonçait toujours « SQL Server pas encore
            // pret », quelle qu'ait été la panne : une erreur de seed ou de
            // configuration se déguisait en base indisponible et on cherchait
            // au mauvais endroit. Le bloc couvre plus que la connexion, la
            // trace doit le dire.
            retries--;
            Console.WriteLine($"Demarrage impossible : {ex.GetType().Name} — {ex.Message}");
            if (ex.InnerException is { } interne)
            {
                Console.WriteLine($"  cause : {interne.GetType().Name} — {interne.Message}");
            }

            if (retries == 0) break;
            Console.WriteLine($"Nouvelle tentative dans 5s... ({retries} restants)");
            Thread.Sleep(5000);
        }
    }
}

// ---------------------------------------------------------------------------
// Ordre du middleware — ne pas réorganiser
// ---------------------------------------------------------------------------
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Avant tout le reste : la compression doit envelopper les réponses de toute
// la chaîne, y compris les fichiers statiques du build React.
app.UseResponseCompression();

// UNE NAVIGATION DU NAVIGATEUR APPARTIENT TOUJOURS AU FRONT.
//
// LE DÉFAUT. Le SPA et l'API partagent un domaine, et leurs adresses se
// recouvrent : `/eleves`, `/profil`, `/admin` sont à la fois un écran React et
// un contrôleur. Tant qu'on navigue dans l'application, React s'en charge et
// personne ne voit le problème. Mais un F5 sur `/eleves` envoie une VRAIE
// requête au serveur, le contrôleur la prend, exige un jeton — qu'aucun
// navigateur n'attache à une navigation — et répond 401.
//
// L'utilisateur voit « Cette page ne fonctionne pas ». Pas la page de connexion,
// pas une erreur de l'application : une page blanche du navigateur, sur un
// compte parfaitement valide. Il suffisait d'actualiser.
//
// CE QUI DISTINGUE LES DEUX. Un navigateur qui charge une page annonce
// `Sec-Fetch-Dest: document` et réclame du `text/html`. Une requête de
// l'application — axios, fetch — ne fait ni l'un ni l'autre : elle demande du
// JSON. Le même chemin, deux intentions, et elles se lisent dans l'en-tête.
//
// La réécriture a lieu AVANT `UseRouting` : c'est là que l'endpoint se choisit,
// et une fois le contrôleur retenu il est trop tard.
//
// POURQUOI CE SENS PAR DÉFAUT. L'API n'est consommée qu'en XHR — aucun de ses
// points d'entrée n'est fait pour être ouvert dans un onglet. Donc toute
// navigation revient au front, sauf ce qui porte une extension de fichier
// (`/favicon.ico`, `/static/...`) et sauf Swagger, qui se visite justement à la
// main. Une liste blanche des écrans React aurait obligé le serveur à connaître
// les routes du front, et à les tenir à jour à chaque écran ajouté.
app.Use(async (contexte, suivant) =>
{
    var requete = contexte.Request;

    var estUneLecture = HttpMethods.IsGet(requete.Method) || HttpMethods.IsHead(requete.Method);

    var vientDeLaBarreDAdresse =
        string.Equals(requete.Headers["Sec-Fetch-Dest"], "document", StringComparison.Ordinal)
        || requete.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);

    var chemin = requete.Path.Value ?? "/";

    // Un fichier se reconnaît à son extension. Sans ce test, une navigation
    // vers /favicon.ico rendrait index.html.
    var viseUnFichier = Path.HasExtension(chemin);

    var reserveAuServeur = chemin.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase);

    // UNE POIGNÉE DE MAIN WEBSOCKET N'EST PAS UNE NAVIGATION, MÊME QUAND ELLE
    // LUI RESSEMBLE.
    //
    // Elle voyage en GET, et FIREFOX y joint son en-tête `Accept` habituel —
    // `text/html` compris. Sans ce test, l'écoute de l'élève recevait donc
    // `index.html` en guise de liaison : le micro ne marchait plus du tout sur
    // ce navigateur, silencieusement. Vérifié en envoyant les deux poignées de
    // main, celle de Chrome et celle de Firefox, sur le serveur local.
    //
    // On lit `Sec-WebSocket-Key`, que la norme rend obligatoire, plutôt que
    // `HttpContext.WebSockets` : ce dernier dépend d'une fonctionnalité que
    // `UseWebSockets` installe plus loin dans le pipeline, et nous sommes ici
    // avant elle.
    var demandeUneBascule =
        requete.Headers.ContainsKey("Sec-WebSocket-Key")
        || string.Equals(requete.Headers.Upgrade, "websocket", StringComparison.OrdinalIgnoreCase);

    if (estUneLecture && vientDeLaBarreDAdresse
        && !viseUnFichier && !reserveAuServeur && !demandeUneBascule)
    {
        requete.Path = "/index.html";
    }

    await suivant();
});

app.UseRouting();
app.UseCors("AllowFront");      // APRÈS UseRouting, AVANT UseAuthentication

// Le navigateur ne sait pas poser d'en-tête sur une connexion WebSocket : son
// API ne l'autorise pas. Le jeton arrive donc en paramètre d'URL, et on le
// remet dans l'en-tête avant l'authentification, qui n'y voit que du feu.
//
// Restreint aux chemins d'écoute : ailleurs, accepter un jeton dans l'URL
// ouvrirait une porte inutile — les URL se retrouvent dans les journaux, les
// historiques et les en-têtes Referer.
//
// LE SCHÉMA VIENT DU CLIENT, ON NE LE DEVINE PLUS.
//
// Cette ligne écrivait « Bearer » quoi qu'il arrive. Un parent porte bien ce
// schéma-là, mais un enfant entre par un code et porte « Eleve » : sa session
// était donc réétiquetée en jeton OIDC, refusée à la validation, et le
// WebSocket se fermait aussitôt — code 1006, sans un mot d'explication.
//
// Le client envoie maintenant l'en-tête complète. Le préfixe « Bearer » n'est
// ajouté que si la valeur n'annonce aucun schéma, ce qui garde compatible un
// navigateur resté sur l'ancien front le temps que le cache se vide.
app.Use(async (contexte, suivant) =>
{
    if (contexte.Request.Path.StartsWithSegments("/api/ecoute")
        && contexte.Request.Query.TryGetValue("access_token", out var jeton)
        && !contexte.Request.Headers.ContainsKey("Authorization"))
    {
        var valeur = jeton.ToString().Trim();

        // Un schéma, c'est un mot suivi d'une espace puis du jeton. Un jeton nu
        // n'en contient aucune : c'est ce qui les distingue sans avoir à tenir
        // la liste des schémas connus.
        var annonceSonSchema = valeur.Contains(' ');

        contexte.Request.Headers.Authorization =
            annonceSonSchema ? valeur : $"Bearer {valeur}";
    }

    await suivant();
});

// UN SIGNE DE VIE TOUTES LES VINGT SECONDES, ET NON TOUTES LES DEUX MINUTES
// (le défaut d'ASP.NET Core) — Camara, le 28/09/2026 : « énormément de soucis
// de connexion ». Pendant qu'un enfant de CP réfléchit, rien ne circule sur
// la liaison d'écoute ; un relais ou un réseau mobile qui coupe les liaisons
// muettes la fermait sans que personne ne le sache, et l'élève ne le
// découvrait qu'en reparlant : huit secondes de silence, puis « petit souci
// de connexion ». Les pings du serveur tiennent la liaison vivante dans un
// sens ; le navigateur fait de même dans l'autre (voir ecouteTempsReel.js).
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
app.UseAuthentication();
// « VOIR COMME LE PARENT » (09/12/2026) : ENTRE l'authentification et l'autorisation. Il lit le billet de l'admin,
// remplace l'identité par celle du parent regardé (sans le rôle Admin) et refuse toute écriture. Avant
// l'autorisation, pour que les politiques jugent l'identité du parent ; avant le verrou de bannissement et la salle
// d'attente, qui voient alors ce que le parent verrait. Sans l'en-tête X-Vue-Parent, il ne fait rien.
app.UseMiddleware<SchoolWebApp.Api.Auth.VueParentAdminMiddleware>();
app.UseAuthorization();

// APRES L AUTHENTIFICATION : le verrou a besoin de savoir QUI appelle.
// Avant les points de terminaison : un banni ne doit atteindre aucun d eux.
app.UseMiddleware<SchoolWebApp.Api.Middleware.VerrouBannissementMiddleware>();

// LE GARDE DE LA SALLE D'ATTENTE, juste après — et l'ordre compte deux fois.
//
// Après l'authentification, parce qu'il laisse toujours entrer
// l'administrateur : celui qui a allumé la salle doit pouvoir l'éteindre.
//
// Après le verrou de bannissement, parce qu'un compte fermé n'a pas à occuper
// une place dans la file avant de se faire refouler.
app.UseMiddleware<SchoolWebApp.Api.Middleware.GardeAffluenceMiddleware>();
// ---------------------------------------------------------------------------
// Le site React, servi depuis wwwroot/ — le contenu de `npm run build`.
//
// LES EN-TÊTES DE CACHE NE SONT PAS UN DÉTAIL
// -------------------------------------------
// Sans eux, le navigateur applique sa propre heuristique et garde `index.html`
// en mémoire. Au déploiement suivant, il réclame les bundles cités par
// l'ancienne page — dont les noms portent l'empreinte d'avant et qui n'existent
// plus. L'utilisateur voit une page blanche, et un rechargement ordinaire n'y
// change rien : il faut vider le cache, ce qu'aucun parent ne fera.
//
// D'où deux régimes opposés :
//   /static/** porte une empreinte dans le nom  -> immuable, gardé un an ;
//               un nouveau contenu = un nouveau nom, jamais le même fichier.
//   index.html a un nom fixe                    -> revalidé à chaque visite.
// ---------------------------------------------------------------------------
var optionsFichiers = new StaticFileOptions
{
    OnPrepareResponse = contexte =>
    {
        var chemin = contexte.Context.Request.Path.Value ?? string.Empty;

        contexte.Context.Response.Headers.CacheControl =
            chemin.StartsWith("/static/", StringComparison.OrdinalIgnoreCase)
                ? "public, max-age=31536000, immutable"
                : "no-cache";
    }
};

// ---------------------------------------------------------------------------
// LES IMAGES DES MOTS (06/11/2026) — Camara : « sur le VPS, il faudra que ce soit dans le dossier données, dans un
// dossier spécifique ». Une image WebP par mot de CP (chat.webp…), montrée à l'enfant qui vient de trouver le mot.
// Dossier de données comme l'audio ou les planches : /donnees/images-mots dans le conteneur (monté depuis
// /var/www/mimia/donnees/images-mots), donnees\images-mots du dépôt en local (ignoré par git). Réglage
// `Stockage:ImagesMots` ; sans lui, le dossier « donnees » voisin de l'application. Anonyme : ce sont des dessins,
// et la session d'un enfant doit pouvoir les lire. Gardés une semaine en cache : un dessin change rarement.
// ---------------------------------------------------------------------------
//
// LES IMAGES DES SYLLABES (06/11/2026), même système — Camara : « le jeu des syllabes, quand l'enfant donnera une
// bonne réponse, on affichera une image ; le dossier est en cours de création, on peut le prévoir ». Dossier
// /donnees/images-syllabes, réglage `Stockage:ImagesSyllabes`, adresse /images-syllabes/<syllabe>.webp. Un « é » ne
// s'écrit pas dans un nom de fichier : « jé » → je-aigu.webp (« je » → je.webp).
void ServirImages(string reglage, string nomDossier, string libelle)
{
    var dossier = builder.Configuration[reglage];
    if (string.IsNullOrWhiteSpace(dossier))
    {
        dossier = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "donnees", nomDossier));
    }
    try
    {
        Directory.CreateDirectory(dossier);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(dossier),
            RequestPath = "/" + nomDossier,
            OnPrepareResponse = contexte =>
                contexte.Context.Response.Headers.CacheControl = "public, max-age=604800",
        });
        app.Logger.LogInformation("Images {Libelle} servies depuis {Dossier} ({Nombre} fichiers).",
            libelle, dossier, Directory.GetFiles(dossier, "*.webp").Length);
    }
    catch (Exception ex)
    {
        // Un dossier illisible ne doit pas empêcher l'API de démarrer : l'enfant n'aura simplement pas d'image.
        app.Logger.LogError(ex, "Images {Libelle} INDISPONIBLES : dossier {Dossier} illisible.", libelle, dossier);
    }
}

ServirImages("Stockage:ImagesMots", "images-mots", "des mots");
ServirImages("Stockage:ImagesSyllabes", "images-syllabes", "des syllabes");
// LES SONS DE L'ANGLAIS (06/11/2026), même système : une image par son (sh.webp, oo-long.webp), au tableau de Marine
// quand l'enfant trouve le mot de l'image. /donnees/images-sons-en, réglage `Stockage:ImagesSonsAnglais`.
ServirImages("Stockage:ImagesSonsAnglais", "images-sons-en", "des sons de l'anglais");
// LES MOTS DE L'ANGLAIS (07/11/2026) : 242 images de mots (apple.webp), le mot et sa traduction dessinés, pour l'écoute et
// la lecture des mots de Marine. /donnees/images-mots-en, réglage `Stockage:ImagesMotsAnglais`.
ServirImages("Stockage:ImagesMotsAnglais", "images-mots-en", "des mots de l'anglais");

app.UseDefaultFiles();
app.UseStaticFiles(optionsFichiers);
app.MapControllers();

// ---------------------------------------------------------------------------
// UNE ROUTE D'API INCONNUE DOIT ÉCHOUER, PAS RENDRE DU HTML.
// ---------------------------------------------------------------------------
//
// Le repli ci-dessous renvoie index.html avec un code 200 pour TOUTE adresse
// non reconnue. Pour un navigateur c'est ce qu'on veut ; pour un appel d'API
// c'est un piège : la réponse est un succès, le client lit les champs qu'il
// attend sur une chaîne de HTML, les trouve absents, et affiche des zéros
// parfaitement plausibles.
//
// C'est arrivé : un écran a montré « 0 compte parent » sur une base qui en
// comptait onze, parce que la route venait d'être écrite et pas encore
// déployée. Aucune erreur nulle part — le symptôme ressemblait à une donnée,
// ce qui est la panne la plus coûteuse à diagnostiquer.
//
// LE TRI SE FAIT SUR L'INTENTION, PAS SUR L'ADRESSE. Un filtre par préfixe
// serait plus simple à lire mais faux ici : « /admin » est À LA FOIS le
// préfixe d'AdminController et une route React. Le même chemin sert donc les
// deux usages, et seul l'en-tête « Accept » les distingue.
//
// ON RECONNAÎT UN APPEL D'API À CE QU'IL RÉCLAME DU JSON — et non à ce qu'il
// omet de réclamer du HTML. La nuance a coûté cher.
//
// LA PREMIÈRE VERSION RENDAIT 404 À TOUT CE QUI NE DEMANDAIT PAS EXPRESSÉMENT
// « text/html ». Or un navigateur est à peu près le seul client au monde à le
// demander. Tous les autres envoient « */* », ou rien du tout — et recevaient
// donc une 404 sur la PAGE D'ACCUEIL :
//
//   — le validateur de Google, qui a refusé le 25/09/2026 de publier une
//     application OAuth au motif que « https://mimia.fr ne répond pas » ;
//   — les aperçus de lien des messageries, les sondes de disponibilité, et
//     une partie des robots d'indexation.
//
// Le site était debout, et invisible pour tout ce qui n'était pas un
// navigateur. Personne ne l'a vu pendant des mois, parce qu'on ne teste
// jamais son site avec « curl » sans y penser.
//
// « application/json » EST LA BONNE SIGNATURE : axios, qui porte tous les
// appels du front, envoie « application/json, text/plain, */* ». Le cas
// d'origine — un écran affichant « 0 compte parent » parce qu'une route
// n'était pas encore déployée — reste donc couvert. Ce qui change, c'est que
// l'inconnu reçoit désormais la page plutôt qu'un refus.
// LES PAGES PRIVÉES DISENT « NOINDEX » DANS L'EN-TÊTE — 26/10/2026. La Search
// Console a signalé une page « indexée malgré le blocage par robots.txt » :
// Google trouvait le lien /code dans la barre de navigation, mais robots.txt
// lui interdisait de lire la page, et donc d'y voir le noindex. Ces chemins
// sont désormais lisibles (robots.txt), et la réponse elle-même interdit
// l'index — valable aussi pour un robot qui n'exécute pas le JavaScript, et
// donc ne voit pas la balise posée par React. MÊME LISTE que NON_INDEXEES dans
// src/lib/seo/pages.js du front.
string[] cheminsPrives =
[
    "/eleves", "/profil", "/admin", "/code", "/scan",
    "/callback", "/silent-renew", "/desabonnement", "/donner-mon-avis", "/connexion",
];

app.Use(async (contexte, suivant) =>
{
    var versLeSpa = contexte.GetEndpoint()?.Metadata.GetMetadata<ReplieVersLeSpa>() is not null;

    if (versLeSpa && contexte.Request.Headers.Accept.ToString()
            .Contains("application/json", StringComparison.OrdinalIgnoreCase))
    {
        contexte.Response.StatusCode = StatusCodes.Status404NotFound;

        await contexte.Response.WriteAsJsonAsync(new
        {
            message = "Cette route n'existe pas.",
            chemin = contexte.Request.Path.Value,
        });

        return;
    }

    if (versLeSpa)
    {
        var chemin = contexte.Request.Path.Value ?? "/";
        if (cheminsPrives.Any(p => chemin.Equals(p, StringComparison.OrdinalIgnoreCase)
                || chemin.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)))
        {
            contexte.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        }
    }

    await suivant();
});

// Le repli SPA : toute adresse qui ne correspond à aucun contrôleur ni à aucun
// fichier rend index.html, et c'est React qui décide de la page. Sans lui,
// rafraîchir /tarifs ou /mes-enfants renverrait une 404.
// Les mêmes options qu'au-dessus, sinon index.html repartirait sans en-tête
// de cache par ce chemin-là — c'est pourtant le plus fréquent.
app.MapFallbackToFile("index.html", optionsFichiers)
   .WithMetadata(new ReplieVersLeSpa());

app.Run();

/// <summary>
/// Marque le point de repli SPA pour le filtre ci-dessus.
///
/// Une métadonnée plutôt qu'une comparaison de nom : le libellé d'un endpoint
/// est un détail interne du framework, qui changerait sans prévenir et sans
/// rien casser de visible — le filtre cesserait simplement de filtrer.
/// </summary>
internal sealed record ReplieVersLeSpa;
