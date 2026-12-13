using Microsoft.Extensions.Options;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Notifications
{
    public interface IDemandeAvis1hService
    {
        /// <summary>
        /// Un passage : modèle éteint ou absent, rien (pas même la requête). Sinon écrit « Demande d'avis : 1 h offerte »
        /// aux parents qui viennent de passer 1 h de cours. Rend le résultat en une phrase, ou nul s'il n'y avait rien à faire.
        /// </summary>
        Task<string?> ExecuterAsync(DateTime maintenantUtc, CancellationToken ct = default);
    }

    /// <summary>
    /// LA DEMANDE D'AVIS APRÈS 1 H DE COURS — Min's, le 08/12/2026 (5445/5447). Règles dans <see cref="DemandeAvis1h"/>.
    ///
    /// - PASSÉE PAR LE PLANIFICATEUR (5 min), pas par la fin de séance : une séance coupée net (onglet fermé) ne la perd
    ///   pas, et le décompte du cours n'attend jamais un envoi de courriel.
    /// - AU JOURNAL AVANT D'ENVOYER, clé `parent:{id}` (index unique) : deux passages, deux serveurs ou un redémarrage ne
    ///   l'envoient jamais deux fois. Un échec rend la clé : le passage suivant retente.
    /// - CATÉGORIE « DEMANDES D'AVIS » (Slimane) : lien de désinscription, en-têtes `List-Unsubscribe`, mention de pied.
    /// - MODÈLE SEMÉ ÉTEINT : rien ne part avant que Min's l'allume dans Admin › Mails › Automatique. Aucun appel à l'IA.
    /// </summary>
    public class DemandeAvis1hService : IDemandeAvis1hService
    {
        /// <summary>
        /// Les adresses de test reconnues sans réglage. Déjà écartées par la requête (avant la limite du lot) ; ce filtre
        /// n'est qu'une seconde garde.
        /// </summary>
        private static readonly string[] DomainesDeTest =
            [DemandeAvis1h.DomaineTest1, DemandeAvis1h.DomaineTest2, DemandeAvis1h.DomaineTest3, DemandeAvis1h.DomaineTest4];

        private readonly IModeleMailRepository _modeles;
        private readonly IEnvoiAutomatiqueRepository _envois;
        private readonly IComposeurModeleMail _composeur;
        private readonly IDiffusionService _diffusion;
        private readonly IJetonDesabonnement _jetons;
        private readonly IServiceEmail _email;
        private readonly IConfiguration _configuration;
        private readonly OptionsEmail _options;
        private readonly ILogger<DemandeAvis1hService> _logger;
        private readonly ISuiviEssaiRepository? _suivi;
        private readonly IPlafondMarketing? _plafond;

        public DemandeAvis1hService(
            IModeleMailRepository modeles,
            IEnvoiAutomatiqueRepository envois,
            IComposeurModeleMail composeur,
            IDiffusionService diffusion,
            IJetonDesabonnement jetons,
            IServiceEmail email,
            IConfiguration configuration,
            IOptions<OptionsEmail> options,
            ILogger<DemandeAvis1hService> logger,
            ISuiviEssaiRepository? suivi = null,
            IPlafondMarketing? plafond = null)
        {
            _modeles = modeles;
            _envois = envois;
            _composeur = composeur;
            _diffusion = diffusion;
            _jetons = jetons;
            _email = email;
            _configuration = configuration;
            _options = options.Value;
            _logger = logger;
            _suivi = suivi;
            _plafond = plafond;
        }

        public async Task<string?> ExecuterAsync(DateTime maintenantUtc, CancellationToken ct = default)
        {
            var modele = await _modeles.GetParCodeAsync(CodeModeleMail.AvisDemande1h, ct);
            if (modele is not { Actif: true }
                || string.IsNullOrWhiteSpace(modele.Sujet) || string.IsNullOrWhiteSpace(modele.Texte))
            {
                return null;
            }

            // UN HTML SANS SON MARQUEUR « HTML COMPLET » partirait en code brut chez le parent : il ne part pas.
            if (modele.Texte.TrimStart().StartsWith('<') && !HtmlComplet.Est(modele.Texte))
            {
                _logger.LogWarning("Demande d'avis 1 h : template en HTML sans marqueur, non envoye.");
                return null;
            }

            // SANS CLÉ DE DÉSABONNEMENT, PAS D'ENVOI : le lien de désinscription est obligatoire (Slimane).
            if (!_jetons.Disponible)
            {
                _logger.LogWarning("Demande d'avis 1 h : cle de desabonnement absente, rien n'est envoye.");
                return null;
            }

            var limite = Math.Max(1, _configuration.GetValue("Courrier:AvisDemande1h:ParPassage", 50));
            var candidats = await _envois.GetDemandeAvis1hAsync(AdressesExclues(), ParentsExclus(), maintenantUtc, limite, ct);
            if (candidats.Count == 0) return null;

            // RÈGLE COMMUNE « UN COURRIEL PAR JOUR » (12/12/2026) : un parent qui a déjà reçu un courriel aujourd'hui (Paris)
            // attend demain pour sa demande d'avis.
            var dejaServis = new HashSet<int>();
            if (_suivi is not null)
            {
                var (debutJour, finJour) = PremierCoursEssaiService.JourDeParis(HeureFrance.Locale(maintenantUtc));
                var rappelActif = await PremierCoursEssaiService.RappelActifAsync(_modeles, ct);
                dejaServis = await _suivi.GetParentsDejaServisAsync(
                    candidats.Select(c => c.ParentId).ToList(), debutJour, finJour, rappelActif, ct);
            }

            var site = (_options.UrlSite ?? "https://mimia.fr").TrimEnd('/');
            var pieces = await _modeles.GetPiecesAsync(modele.Id, ct);
            var categorie = CategorieDesabonnement.Avis;

            int envoyes = 0, echecs = 0, annules = 0, reportes = 0;
            ISessionEnvoi? session = null;

            try
            {
                foreach (var candidat in candidats)
                {
                    ct.ThrowIfCancellationRequested();

                    if (EstDeTest(candidat.Mail)) continue;
                    if (dejaServis.Contains(candidat.ParentId)) continue;

                    // REVÉRIFICATION JUSTE AVANT L'ENVOI (13/12/2026, oui 7231 point 2) : la règle relue pour CE parent (un avis
                    // déposé, une désinscription, un envoi à la main entre la requête du lot et maintenant).
                    if (!await _envois.RelireDemandeAvis1hAsync(candidat.ParentId, AdressesExclues(), ParentsExclus(), DateTime.UtcNow, ct))
                    {
                        _logger.LogInformation("Demande d'avis 1 h : annule : condition (parent {Parent}).", candidat.ParentId);
                        annules++;
                        continue;
                    }

                    // UN COURRIEL NON TRANSACTIONNEL PAR 24 H (point 3) : reporté au passage suivant, pas abandonné.
                    if (_plafond is not null
                        && await _plafond.DejaServiAsync(candidat.ParentId, candidat.Mail, DateTime.UtcNow, null, ct) is not null)
                    {
                        reportes++;
                        continue;
                    }

                    var reservation = await _envois.ReserverAsync(
                        CodeModeleMail.AvisDemande1h, candidat.ParentId, DemandeAvis1h.Cle(candidat.ParentId), maintenantUtc, ct);
                    if (reservation is null) continue;

                    bool parti;
                    try
                    {
                        var lien = _jetons.Lien(candidat.ParentId, categorie);
                        var courriel = _composeur.Composer(
                            modele, pieces, Variables(candidat, site, lien),
                            lien is null ? null : _diffusion.ComposerMentionPied(lien, categorie));

                        session ??= _email.OuvrirSession();
                        parti = await session.EnvoyerAsync(
                            candidat.Mail, courriel.Sujet, "diffusion", courriel.Valeurs, courriel.Images, courriel.Documents,
                            _jetons.EnTetes(candidat.ParentId, categorie), ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Demande d'avis 1 h : echec vers le parent {Parent}.", candidat.ParentId);
                        parti = false;
                    }

                    if (parti)
                    {
                        await _envois.MarquerAsync(reservation.Value, StatutEnvoiAutomatique.Envoye, ct);
                        envoyes++;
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
                _logger.LogInformation("Demande d'avis 1 h : {Annules} annule(s) : condition, {Reportes} reporte(s) : plafond 24 h.", annules, reportes);
            }

            if (envoyes + echecs == 0) return null;

            var resultat = $"{envoyes} envoyé(s), {echecs} échec(s)";
            _logger.LogInformation("Demande d'avis 1 h : {Resultat}.", resultat);
            await _modeles.NoterEnvoiAsync(modele.Id, DateTime.UtcNow, resultat, ct);
            return resultat;
        }

        private static IReadOnlyDictionary<string, ValeurVariable> Variables(
            DestinataireAutomatique destinataire, string site, string? lienDesinscription)
        {
            var variables = new Dictionary<string, ValeurVariable>
            {
                ["prenom"] = new(destinataire.Prenom?.Trim() ?? string.Empty),
                ["lienTarifs"] = new("voir les formules", $"{site}/tarifs"),
                ["lienAvis"] = new("donner mon avis", $"{site}{EnvoisAutomatiquesService.CheminAvis}"),
            };

            if (lienDesinscription is null) DiffusionService.RetirerLienDesinscription(variables);
            else DiffusionService.AjouterLienDesinscription(variables, lienDesinscription);
            return variables;
        }

        /// <summary>
        /// LES COMPTES DE TEST : la même liste que la relance « essai non commencé »
        /// (`Courrier:EssaiNonCommence:AdressesExclues`, liste ou « a,b ») et `Admin:CompteTest:Email`.
        /// </summary>
        private IReadOnlyCollection<string> AdressesExclues()
        {
            var section = _configuration.GetSection("Courrier:EssaiNonCommence:AdressesExclues");
            var liste = section.GetChildren().Select(c => c.Value).ToList();
            if (!string.IsNullOrWhiteSpace(section.Value)) liste.AddRange(section.Value.Split(',', ';'));
            liste.Add(_configuration["Admin:CompteTest:Email"]);

            return liste.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a!.Trim()).ToList();
        }

        /// <summary>Les comptes internes par identifiant (Othman) : `Courrier:AvisDemande1h:ParentsExclus`, sinon la liste par défaut.</summary>
        private IReadOnlyCollection<int> ParentsExclus()
        {
            var lus = _configuration.GetSection("Courrier:AvisDemande1h:ParentsExclus").Get<int[]>();
            return lus is { Length: > 0 } ? lus : DemandeAvis1h.ParentsExclusParDefaut;
        }

        private static bool EstDeTest(string mail) =>
            DomainesDeTest.Any(d => mail.EndsWith(d, StringComparison.OrdinalIgnoreCase));
    }
}
