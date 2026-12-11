using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.IdentityServer.Controllers;
using SchoolWebApp.IdentityServer.Data;
using SchoolWebApp.IdentityServer.Services;

namespace SchoolWebApp.IdentityServer.Workers
{
    /// <summary>
    /// Relance automatique des comptes non confirmés (R1 à +1 h, R2 à +24 h) — la règle est dans
    /// <see cref="RelanceConfirmation"/> ; ici, seulement lire, revérifier, compter, envoyer.
    ///
    /// GARDE-FOUS, dans l'ordre où ils jouent :
    ///   1. deux interrupteurs, l'un ou l'autre à « false » coupe tout : le réglage `Relances:Confirmation:Actif`
    ///      (configuration, cadrage de Slimane) et `RELANCE_CONFIRMATION_ACTIVE` (table Reglage, effet au passage
    ///      suivant, sans redémarrer) ; une lecture qui échoue coupe aussi ce passage (pas de relance à l'aveugle) ;
    ///   2. aucun rattrapage : seuls les comptes créés après la mise en service (ligne posée par la migration) ;
    ///   3. comptes de test, bannis, verrouillés, Google/Apple : jamais ;
    ///   4. EmailConfirmed relu JUSTE avant l'envoi ;
    ///   5. le compteur est écrit AVANT l'envoi (un plantage entre les deux fait perdre une relance, jamais
    ///      envoyer deux fois), et rendu si l'envoi échoue.
    /// </summary>
    public sealed class RelanceConfirmationWorker : BackgroundService
    {
        private static readonly TimeSpan Periode = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan PremierPassage = TimeSpan.FromMinutes(1);

        /// <summary>Au plus tant d'envois par passage : jamais de rafale vers le service d'envoi.</summary>
        private const int EnvoisMaxParPassage = 20;

        private readonly IServiceScopeFactory _portees;
        private readonly IConfiguration _configuration;
        private readonly ILogger<RelanceConfirmationWorker> _logger;

        public RelanceConfirmationWorker(
            IServiceScopeFactory portees, IConfiguration configuration, ILogger<RelanceConfirmationWorker> logger)
        {
            _portees = portees ?? throw new ArgumentNullException(nameof(portees));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(PremierPassage, stoppingToken);
                using var minuteur = new PeriodicTimer(Periode);
                do
                {
                    try
                    {
                        await PasserAsync(DateTime.UtcNow, stoppingToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Relance des comptes non confirmes : passage en echec.");
                    }
                }
                while (await minuteur.WaitForNextTickAsync(stoppingToken));
            }
            catch (OperationCanceledException)
            {
                // Arrêt du serveur.
            }
        }

        /// <summary>Un passage. Rend le nombre de relances envoyées.</summary>
        public async Task<int> PasserAsync(DateTime maintenant, CancellationToken ct)
        {
            if (!_configuration.GetValue("Relances:Confirmation:Actif", true)) return 0;

            var reglages = await LireReglagesAsync(ct);
            if (reglages is not { Active: true }) return 0;

            using var portee = _portees.CreateScope();
            var services = portee.ServiceProvider;
            var db = services.GetRequiredService<ApplicationDbContext>();

            var debut = await db.RelancesConfirmation.AsNoTracking()
                .Where(s => s.UserId == RelanceConfirmationSuivi.IdMiseEnService)
                .Select(s => (DateTime?)s.SuiviDepuis)
                .FirstOrDefaultAsync(ct);

            if (debut is null)
            {
                _logger.LogWarning("Relance des comptes non confirmes : ligne de mise en service absente, rien n'est relance.");
                return 0;
            }

            var plusVieux = maintenant - RelanceConfirmation.Fenetre;
            var candidats = await db.Users.AsNoTracking()
                .Where(u => !u.EmailConfirmed
                            && u.FournisseurExterne == null
                            && u.DateCreation >= debut.Value
                            && u.DateCreation >= plusVieux
                            && !db.UserLogins.Any(l => l.UserId == u.Id))
                .Select(u => new { u.Id, u.Email, u.Prenom, u.DateCreation, u.LockoutEnd })
                .ToListAsync(ct);

            if (candidats.Count == 0) return 0;

            var ids = candidats.Select(c => c.Id).ToList();
            var suivis = await db.RelancesConfirmation.Where(s => ids.Contains(s.UserId)).ToDictionaryAsync(s => s.UserId, ct);

            var heureParis = HeureParis(maintenant);
            var demonstration = _configuration["Admin:CompteTest:Email"];
            var bannis = services.GetRequiredService<IBannissementService>();
            var envoyes = 0;

            foreach (var c in candidats.OrderBy(c => c.DateCreation))
            {
                if (envoyes >= EnvoisMaxParPassage) break;

                suivis.TryGetValue(c.Id, out var suivi);
                var decision = RelanceConfirmation.Decider(
                    new RelanceConfirmation.Compte(
                        DateTime.SpecifyKind(c.DateCreation, DateTimeKind.Utc), false, false,
                        c.LockoutEnd is { } fin && fin > maintenant,
                        suivi?.Relances ?? 0, suivi?.DerniereRelance, suivi?.DernierLien),
                    maintenant, heureParis, debut.Value);

                if (decision is not (RelanceConfirmation.Decision.R1 or RelanceConfirmation.Decision.R2)) continue;
                if (RelanceConfirmation.EstExclu(c.Email, demonstration, reglages.Exclusions)) continue;
                if (await bannis.EstBanniAsync(c.Email, ct)) continue;

                if (await EnvoyerAsync(services, db, c.Id, suivi, decision, maintenant, ct)) envoyes++;
            }

            return envoyes;
        }

        private async Task<bool> EnvoyerAsync(
            IServiceProvider services, ApplicationDbContext db, string userId, RelanceConfirmationSuivi? suivi,
            RelanceConfirmation.Decision decision, DateTime maintenant, CancellationToken ct)
        {
            var comptes = services.GetRequiredService<UserManager<ApplicationUser>>();

            // RELU JUSTE AVANT L'ENVOI : le parent a pu cliquer depuis la lecture de la liste.
            var compte = await comptes.FindByIdAsync(userId);
            if (compte is null || compte.EmailConfirmed || string.IsNullOrWhiteSpace(compte.Email)) return false;

            // LE COMPTEUR D'ABORD.
            var avant = (suivi?.Relances ?? 0, suivi?.DerniereRelance);
            if (suivi is null)
            {
                suivi = new RelanceConfirmationSuivi { UserId = userId, SuiviDepuis = maintenant };
                db.RelancesConfirmation.Add(suivi);
            }
            suivi.Relances = avant.Item1 + 1;
            suivi.DerniereRelance = maintenant;
            await db.SaveChangesAsync(ct);

            // UN LIEN NEUF à chaque relance.
            var jeton = await comptes.GenerateEmailConfirmationTokenAsync(compte);
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(jeton));
            var lien = LienConfirmation(_configuration, compte.Id, code);

            var email = services.GetRequiredService<IServiceEmail>();
            var ok = false;
            try
            {
                // Une session pour pouvoir poser l'étiquette Brevo (la session filtre les bannis comme l'envoi simple).
                await using var session = email.OuvrirSession();
                ok = await session.EnvoyerAsync(
                    compte.Email!, RelanceConfirmation.Objet(decision), RelanceConfirmation.Gabarit,
                    RelanceConfirmation.Valeurs(decision, compte.Prenom, compte.Email, lien),
                    null, null,
                    new Dictionary<string, string> { ["X-Mailin-Tag"] = RelanceConfirmation.EtiquetteBrevo }, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Relance de confirmation : envoi en echec ({UserId}).", userId);
            }

            if (!ok)
            {
                suivi.Relances = avant.Item1;
                suivi.DerniereRelance = avant.DerniereRelance;
                await db.SaveChangesAsync(ct);
                return false;
            }

            _logger.LogInformation(
                "Relance confirmation {Numero} envoyee a {Email}.",
                decision == RelanceConfirmation.Decision.R1 ? 1 : 2,
                AccountController.MasquerAdresse(compte.Email));
            return true;
        }

        public static string LienConfirmation(IConfiguration configuration, string userId, string code)
        {
            var baseUrl = (configuration["RelanceConfirmation:UrlIdentite"] ?? "https://auth.mimia.fr").TrimEnd('/');
            return $"{baseUrl}/Account/ConfirmerAdresse?userId={Uri.EscapeDataString(userId)}&code={code}";
        }

        internal sealed record Reglages(bool Active, string? Exclusions);

        /// <summary>
        /// Lit l'interrupteur et la liste d'exclusion dans la table Reglage de la base métier (comme ModeTestService).
        /// Sans chaîne configurée (poste de développement) : actif, sans exclusion. Lecture en échec : null = on ne
        /// relance pas ce passage.
        /// </summary>
        private async Task<Reglages?> LireReglagesAsync(CancellationToken ct)
        {
            var connexion = _configuration.GetConnectionString("MetierConnection");
            if (string.IsNullOrWhiteSpace(connexion)) return new Reglages(true, null);

            try
            {
                await using var sql = new SqlConnection(connexion);
                await sql.OpenAsync(ct);
                await using var commande = sql.CreateCommand();
                commande.CommandText = "SELECT cle, valeur FROM Reglage WHERE cle IN (@a, @e)";
                commande.Parameters.AddWithValue("@a", RelanceConfirmation.CleActive);
                commande.Parameters.AddWithValue("@e", RelanceConfirmation.CleExclusions);

                string? active = null, exclusions = null;
                await using var lecteur = await commande.ExecuteReaderAsync(ct);
                while (await lecteur.ReadAsync(ct))
                {
                    var cle = lecteur.GetString(0);
                    var valeur = lecteur.IsDBNull(1) ? null : lecteur.GetString(1);
                    if (cle == RelanceConfirmation.CleActive) active = valeur;
                    else exclusions = valeur;
                }

                // ABSENT = ACTIF : la mise en production allume la relance ; « false » l'éteint.
                return new Reglages(!string.Equals(active?.Trim(), "false", StringComparison.OrdinalIgnoreCase), exclusions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Relance des comptes non confirmes : reglages illisibles, passage saute.");
                return null;
            }
        }

        private static readonly TimeZoneInfo? Paris = TrouverParis();

        private static TimeZoneInfo? TrouverParis()
        {
            foreach (var id in new[] { "Europe/Paris", "Romance Standard Time" })
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
                catch (Exception) { /* essai suivant */ }
            }
            return null;
        }

        /// <summary>L'heure de Paris (0-23). Sans base de fuseaux : UTC+1, ou +2 de fin mars à fin octobre.</summary>
        public static int HeureParis(DateTime utc)
        {
            utc = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            if (Paris is not null) return TimeZoneInfo.ConvertTimeFromUtc(utc, Paris).Hour;

            static DateTime DernierDimanche(int annee, int mois)
            {
                var d = new DateTime(annee, mois, DateTime.DaysInMonth(annee, mois), 1, 0, 0, DateTimeKind.Utc);
                return d.AddDays(-(int)d.DayOfWeek);
            }

            var ete = utc >= DernierDimanche(utc.Year, 3) && utc < DernierDimanche(utc.Year, 10);
            return utc.AddHours(ete ? 2 : 1).Hour;
        }
    }
}
