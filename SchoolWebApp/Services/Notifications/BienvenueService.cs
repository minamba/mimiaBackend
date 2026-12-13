using Microsoft.Extensions.Options;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Notifications
{
    /// <summary>
    /// L'ACCUEIL DU NOUVEAU PARENT — Min's, le 13/12/2026 (oui 7231, point 1). Remplace le « Bienvenue sur Mimia » que le
    /// serveur d'identité envoyait en dur, sans journal, au moment où le parent n'avait pas encore pu créer son enfant (il
    /// le créait en général dans la minute : le mail était faux à la lecture). Ici :
    /// - passé par le planificateur (toutes les 5 min), au moins 10 min après la création de la fiche Parent ;
    /// - deux modèles « Automatique » à interrupteur : sans enfant / avec enfant, choisi sur le nombre d'enfants RELU juste
    ///   avant l'envoi ;
    /// - une seule fois par parent (réservation `BIENVENUE`), plafond « un courriel non transactionnel par 24 h » (reporté
    ///   au passage suivant, au plus 6 h après l'inscription) ; envoyé par l'API, donc noté dans le journal des mails.
    /// </summary>
    public interface IBienvenueService
    {
        Task<string?> ExecuterAsync(DateTime maintenantUtc, CancellationToken ct = default);
    }

    public class BienvenueService : IBienvenueService
    {
        private static readonly string[] DomainesDeTest = ["@exemple.test", "@exemple.invalid", "@example.com", "@example.org"];

        private readonly IModeleMailRepository _modeles;
        private readonly IEnvoiAutomatiqueRepository _envois;
        private readonly IComposeurModeleMail _composeur;
        private readonly IServiceEmail _email;
        private readonly IPlafondMarketing _plafond;
        private readonly IConfiguration _configuration;
        private readonly OptionsEmail _options;
        private readonly ILogger<BienvenueService> _logger;

        public BienvenueService(
            IModeleMailRepository modeles,
            IEnvoiAutomatiqueRepository envois,
            IComposeurModeleMail composeur,
            IServiceEmail email,
            IPlafondMarketing plafond,
            IConfiguration configuration,
            IOptions<OptionsEmail> options,
            ILogger<BienvenueService> logger)
        {
            _modeles = modeles;
            _envois = envois;
            _composeur = composeur;
            _email = email;
            _plafond = plafond;
            _configuration = configuration;
            _options = options.Value;
            _logger = logger;
        }

        public async Task<string?> ExecuterAsync(DateTime maintenantUtc, CancellationToken ct = default)
        {
            // LES DEUX VERSIONS. Une version éteinte, vide ou en HTML sans marqueur ne part pas (l'autre, si).
            var modeles = new Dictionary<string, ModeleMailDetail>();
            foreach (var code in new[] { CodeModeleMail.BienvenueSansEnfant, CodeModeleMail.BienvenueAvecEnfant })
            {
                var modele = await _modeles.GetParCodeAsync(code, ct);
                if (!PremierCoursEssaiService.EstAllume(modele)) continue;
                modeles[code] = modele!;
            }

            if (modeles.Count == 0) return null;

            var delai = Math.Max(1, _configuration.GetValue("Courrier:Bienvenue:DelaiMinutes", Bienvenue.DelaiMinutes));
            var ageMax = Math.Max(1, _configuration.GetValue("Courrier:Bienvenue:AgeMaxHeures", Bienvenue.AgeMaxHeures));
            var limite = Math.Max(1, _configuration.GetValue("Courrier:Bienvenue:ParPassage", 50));
            var depuis = maintenantUtc.AddHours(-ageMax);
            var avant = maintenantUtc.AddMinutes(-delai);
            var exclues = AdressesExclues();

            var candidats = await _envois.GetBienvenueAsync(depuis, avant, exclues, limite, null, ct);
            if (candidats.Count == 0) return null;

            var site = (_options.UrlSite ?? "https://mimia.fr").TrimEnd('/');
            var pieces = new Dictionary<int, IReadOnlyList<PieceModeleMailContenu>>();
            int sans = 0, avec = 0, echecs = 0, annules = 0, reportes = 0;
            ISessionEnvoi? session = null;

            try
            {
                foreach (var candidat in candidats)
                {
                    ct.ThrowIfCancellationRequested();
                    if (EstDeTest(candidat.Mail)) continue;

                    // REVÉRIFICATION JUSTE AVANT L'ENVOI (point 2) : la règle relue pour CE parent, et SURTOUT son nombre
                    // d'enfants à cet instant — c'est lui qui choisit la version.
                    var relu = (await _envois.GetBienvenueAsync(depuis, avant, exclues, 1, candidat.ParentId, ct)).FirstOrDefault();
                    if (relu is null)
                    {
                        _logger.LogInformation("Accueil : annule : condition (parent {Parent}).", candidat.ParentId);
                        annules++;
                        continue;
                    }

                    var code = Bienvenue.Code(relu.NombreEnfants);
                    if (!modeles.TryGetValue(code, out var modele)) continue;

                    // UN COURRIEL NON TRANSACTIONNEL PAR 24 H (point 3) : reporté au passage suivant (dans la fenêtre de 6 h).
                    if (await _plafond.DejaServiAsync(relu.ParentId, relu.Mail, DateTime.UtcNow, null, ct) is not null)
                    {
                        reportes++;
                        continue;
                    }

                    var reservation = await _envois.ReserverAsync(
                        Bienvenue.CodeJournal, relu.ParentId, Bienvenue.Cle(relu.ParentId), maintenantUtc, ct);
                    if (reservation is null) continue;

                    bool parti;
                    try
                    {
                        if (!pieces.TryGetValue(modele.Id, out var sesPieces))
                        {
                            sesPieces = await _modeles.GetPiecesAsync(modele.Id, ct);
                            pieces[modele.Id] = sesPieces;
                        }

                        var courriel = _composeur.Composer(SansPrenomVide(modele, relu.Prenom), sesPieces, Variables(relu, site));
                        session ??= _email.OuvrirSession();
                        parti = await session.EnvoyerAsync(
                            relu.Mail, courriel.Sujet, PlafondMarketing.GabaritDiffusion, courriel.Valeurs, courriel.Images,
                            courriel.Documents, null, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Accueil : echec vers le parent {Parent}.", relu.ParentId);
                        parti = false;
                    }

                    if (parti)
                    {
                        await _envois.MarquerAsync(reservation.Value, StatutEnvoiAutomatique.Envoye, ct);
                        if (relu.NombreEnfants > 0) avec++;
                        else sans++;
                    }
                    else
                    {
                        await _envois.LibererApresEchecAsync(reservation.Value, ct);
                        echecs++;
                    }
                }
            }
            finally
            {
                if (session is not null) await session.DisposeAsync();
            }

            if (annules + reportes > 0)
            {
                _logger.LogInformation("Accueil : {Annules} annule(s) : condition, {Reportes} reporte(s) : plafond 24 h.", annules, reportes);
            }

            if (sans + avec + echecs == 0) return null;

            var resultat = $"{sans} sans enfant, {avec} avec enfant, {echecs} échec(s)";
            _logger.LogInformation("Accueil : {Resultat}.", resultat);
            foreach (var modele in modeles.Values)
            {
                await _modeles.NoterEnvoiAsync(modele.Id, DateTime.UtcNow, resultat, ct);
            }

            return resultat;
        }

        /// <summary>
        /// Les variables des deux versions : `{{prenom}}`, `{{lienEnfant}}` (créer le profil), `{{lienCours}}` (ses enfants,
        /// pour lancer le 1er cours), `{{lienTarifs}}`. Passage par /connexion : ouvert depuis la messagerie, l'onglet est
        /// neuf, donc déconnecté, et une page réservée renverrait à l'accueil (même règle que l'ancien mail).
        /// </summary>
        public static IReadOnlyDictionary<string, ValeurVariable> Variables(CandidatBienvenue candidat, string site)
        {
            var variables = new Dictionary<string, ValeurVariable>
            {
                ["prenom"] = new(candidat.Prenom?.Trim() ?? string.Empty),
                ["lienEnfant"] = new("créer le profil de mon enfant", $"{site}/connexion?suite=%2Feleves%2Fnouveau"),
                ["lienCours"] = new("lancer son 1er cours", $"{site}/connexion?suite=%2Feleves"),
                ["lienTarifs"] = new("voir les formules", $"{site}/tarifs"),
            };

            // Un courriel de service : jamais de marqueur brut `{{lien_desinscription}}` chez le parent.
            DiffusionService.RetirerLienDesinscription(variables);
            return variables;
        }

        private static readonly System.Text.RegularExpressions.Regex PrenomPrecede = new(
            @"(?:[ \t\u00A0]|&nbsp;)*\{\{\s*prenom\s*\}\}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>
        /// PRÉNOM VIDE (Slimane, point 4 ; Omar 13/12) : « Bonjour {{prenom}}, » donnerait « Bonjour , ». Sans prénom, la
        /// variable est retirée AVEC l'espace qui la précède (espace, insécable, `&amp;nbsp;`) → « Bonjour, ». Fait sur une
        /// COPIE du modèle (le modèle lu sert aux autres parents du lot), dans l'objet, le titre et le texte (HTML compris).
        /// </summary>
        public static ModeleMailDetail SansPrenomVide(ModeleMailDetail modele, string? prenom)
        {
            if (!string.IsNullOrWhiteSpace(prenom)) return modele;

            var copie = System.Text.Json.JsonSerializer.Deserialize<ModeleMailDetail>(System.Text.Json.JsonSerializer.Serialize(modele))!;
            copie.Sujet = RetirerPrenom(copie.Sujet);
            copie.Titre = RetirerPrenom(copie.Titre);
            copie.Texte = RetirerPrenom(copie.Texte);
            return copie;
        }

        public static string RetirerPrenom(string? texte) => PrenomPrecede.Replace(texte ?? string.Empty, string.Empty);

        private IReadOnlyCollection<string> AdressesExclues()
        {
            var section = _configuration.GetSection("Courrier:EssaiNonCommence:AdressesExclues");
            var liste = section.GetChildren().Select(c => c.Value).ToList();
            if (!string.IsNullOrWhiteSpace(section.Value)) liste.AddRange(section.Value.Split(',', ';'));
            liste.Add(_configuration["Admin:CompteTest:Email"]);

            return liste.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a!.Trim()).ToList();
        }

        private static bool EstDeTest(string mail) =>
            DomainesDeTest.Any(d => mail.EndsWith(d, StringComparison.OrdinalIgnoreCase));
    }
}
