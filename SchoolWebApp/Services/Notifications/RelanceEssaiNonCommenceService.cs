using Microsoft.Extensions.Options;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Notifications
{
    public interface IRelanceEssaiNonCommenceService
    {
        /// <summary>
        /// Un passage : hors de 18 h – 21 h (Paris), ou les deux templates éteints, rien. Sinon envoie le premier courriel
        /// (J+1) et la relance (J+3) à qui les attend. Rend le résultat en une phrase, ou nul s'il n'y avait rien à faire.
        /// </summary>
        Task<string?> ExecuterAsync(DateTime maintenantUtc, CancellationToken ct = default);
    }

    /// <summary>
    /// LA RELANCE « ESSAI PAS ENCORE COMMENCÉ » — Min's, le 07/12/2026 (Telegram 5236, « fais les 2 ») : le courriel envoyé
    /// à la main le 07/12, en automatique pour tous les suivants. Les règles sont dans <see cref="RelanceEssaiNonCommence"/>.
    ///
    /// - LES TEMPLATES SONT CEUX DE MINS (créés depuis l'écran le 07/12) : adoptés au premier passage par leurs liens, ils
    ///   prennent leur code et passent dans « Automatique ». Leur interrupteur, un par version, arrête l'envoi.
    /// - AU JOURNAL AVANT D'ENVOYER, clé `parent:{id}:etape:{1|2}` (index unique) : deux passages ou un redémarrage ne
    ///   renvoient jamais la même étape. Un échec rend la clé : le passage suivant (même soir) retente.
    /// - COURRIEL DE SERVICE (activation d'un essai déjà ouvert, aucune offre) : sans case Promotion ni lien de
    ///   désinscription, comme l'envoi manuel validé par Min's. Aucun appel au modèle d'IA.
    /// - UN PLAFOND PAR PASSAGE (`Courrier:EssaiNonCommence:ParPassage`, 100) : le reste part au passage suivant.
    /// </summary>
    public class RelanceEssaiNonCommenceService : IRelanceEssaiNonCommenceService
    {
        /// <summary>Les adresses de test reconnues sans réglage (comptes du banc d'essai de l'équipe).</summary>
        private static readonly string[] DomainesDeTest = ["@exemple.test", "@exemple.invalid", "@example.com", "@example.org"];

        private readonly IModeleMailRepository _modeles;
        private readonly IEnvoiAutomatiqueRepository _envois;
        private readonly IComposeurModeleMail _composeur;
        private readonly IServiceEmail _email;
        private readonly IConfiguration _configuration;
        private readonly OptionsEmail _options;
        private readonly ILogger<RelanceEssaiNonCommenceService> _logger;
        private readonly ISuiviEssaiRepository? _suivi;
        private readonly IPlafondMarketing? _plafond;

        public RelanceEssaiNonCommenceService(
            IModeleMailRepository modeles,
            IEnvoiAutomatiqueRepository envois,
            IComposeurModeleMail composeur,
            IServiceEmail email,
            IConfiguration configuration,
            IOptions<OptionsEmail> options,
            ILogger<RelanceEssaiNonCommenceService> logger,
            ISuiviEssaiRepository? suivi = null,
            IPlafondMarketing? plafond = null)
        {
            _modeles = modeles;
            _envois = envois;
            _composeur = composeur;
            _email = email;
            _configuration = configuration;
            _options = options.Value;
            _logger = logger;
            _suivi = suivi;
            _plafond = plafond;
        }

        public async Task<string?> ExecuterAsync(DateTime maintenantUtc, CancellationToken ct = default)
        {
            var paris = HeureFrance.Locale(maintenantUtc);
            if (!RelanceEssaiNonCommence.DansLaFenetre(paris)) return null;

            // LES DEUX VERSIONS : A (au moins un enfant), B (aucun). Une version éteinte ou absente ne part pas.
            var modeles = new Dictionary<bool, ModeleMailDetail>();
            foreach (var avecEnfant in new[] { true, false })
            {
                var code = RelanceEssaiNonCommence.Code(avecEnfant);
                await _modeles.AdopterAsync(
                    code, [RelanceEssaiNonCommence.MarqueurCampagne, RelanceEssaiNonCommence.Marqueur(code)], ct);

                var modele = await _modeles.GetParCodeAsync(code, ct);
                if (modele is not { Actif: true }
                    || string.IsNullOrWhiteSpace(modele.Sujet) || string.IsNullOrWhiteSpace(modele.Texte))
                {
                    continue;
                }

                // UN HTML SANS SON MARQUEUR « HTML COMPLET » partirait en code brut chez le parent : il ne part pas.
                if (modele.Texte.TrimStart().StartsWith('<') && !HtmlComplet.Est(modele.Texte))
                {
                    _logger.LogWarning("Relance « essai non commence » : template {Code} en HTML sans marqueur, non envoye.", code);
                    continue;
                }

                modeles[avecEnfant] = modele;
            }

            if (modeles.Count == 0) return null;

            // « DÉJÀ REÇU » : les objets fixes (envoi manuel du 07/12, relances) ET ceux des templates du jour (modifiables).
            var objets = RelanceEssaiNonCommence.Objets.Concat(modeles.Values.Select(m => m.Sujet.Trim())).ToList();

            var aujourdhui = DateOnly.FromDateTime(paris);
            var inscritDepuis = HeureFrance.VersUtc(paris.Date.AddDays(-RelanceEssaiNonCommence.AgeMaxJours));
            var inscritAvant = HeureFrance.VersUtc(paris.Date);
            var exclues = AdressesExclues();
            var candidats = await _envois.GetEssaiNonCommenceAsync(inscritDepuis, inscritAvant, objets, exclues, maintenantUtc, ct);

            // L'ACCUEIL NE REPOUSSE PAS CETTE RELANCE (oui 7231, point 1) : elle reste à J+1 18 h « comme aujourd'hui ».
            var objetsAccueil = new List<string>();
            if (_plafond is not null)
            {
                foreach (var code in new[] { CodeModeleMail.BienvenueSansEnfant, CodeModeleMail.BienvenueAvecEnfant })
                {
                    var accueil = await _modeles.GetParCodeAsync(code, ct);
                    if (!string.IsNullOrWhiteSpace(accueil?.Sujet)) objetsAccueil.Add(accueil.Sujet);
                }
            }

            var limite = Math.Max(1, _configuration.GetValue("Courrier:EssaiNonCommence:ParPassage", 100));
            var site = (_options.UrlSite ?? "https://mimia.fr").TrimEnd('/');
            var pieces = new Dictionary<int, IReadOnlyList<PieceModeleMailContenu>>();

            // LE 1ER COURS DE L'ESSAI (12/12/2026) : un parent qui a choisi l'heure de son 1er cours voit sa relance J+1 décalée
            // au lendemain, et personne ne reçoit cette relance le jour où un autre courriel lui est déjà parti.
            var ids = candidats.Select(c => c.ParentId).ToList();
            var (debutJour, finJour) = PremierCoursEssaiService.JourDeParis(paris);
            // RAPPEL ÉTEINT (contrôle d'Ismail S2) : une heure « programmée » ne décale rien et ne bloque rien.
            var rappelActif = _suivi is not null && ids.Count > 0 && await PremierCoursEssaiService.RappelActifAsync(_modeles, ct);
            var dejaServis = _suivi is null || ids.Count == 0 ? [] : await _suivi.GetParentsDejaServisAsync(ids, debutJour, finJour, rappelActif, ct);
            var avecHeure = _suivi is null || ids.Count == 0 ? [] : await _suivi.GetParentsAvecHeureChoisieAsync(ids, rappelActif, ct);

            int premiers = 0, relances = 0, echecs = 0, traites = 0, annules = 0, reportes = 0;
            ISessionEnvoi? session = null;

            try
            {
                foreach (var candidat in candidats)
                {
                    ct.ThrowIfCancellationRequested();

                    if (EstDeTest(candidat.Mail)) continue;

                    var etape = RelanceEssaiNonCommence.Etape(
                        aujourdhui,
                        DateOnly.FromDateTime(HeureFrance.Locale(candidat.InscritLeUtc)),
                        candidat.DejaRecus,
                        candidat.DernierEnvoiUtc is { } dernier ? DateOnly.FromDateTime(HeureFrance.Locale(dernier)) : null);

                    var inscription = DateOnly.FromDateTime(HeureFrance.Locale(candidat.InscritLeUtc));
                    etape = PremierCoursEssai.EtapeRelance(
                        etape, aujourdhui.DayNumber - inscription.DayNumber, avecHeure.Contains(candidat.ParentId));

                    if (etape == 0) continue;
                    if (dejaServis.Contains(candidat.ParentId)) continue;

                    var avecEnfant = candidat.NombreEnfants > 0;
                    if (!modeles.TryGetValue(avecEnfant, out var modele)) continue;

                    if (traites >= limite) break;

                    // REVÉRIFICATION JUSTE AVANT L'ENVOI (13/12/2026, oui 7231 point 2) : la règle relue pour CE parent. Un
                    // cours commencé, un abonnement, une désinscription, un envoi à la main ou un enfant ajouté depuis la
                    // requête du lot : pas d'envoi maintenant (le passage suivant reprend la bonne version s'il y a lieu).
                    var relu = await _envois.RelireEssaiNonCommenceAsync(
                        candidat.ParentId, inscritDepuis, inscritAvant, objets, exclues, DateTime.UtcNow, ct);
                    if (relu is null || relu.DejaRecus != candidat.DejaRecus || relu.NombreEnfants > 0 != avecEnfant)
                    {
                        _logger.LogInformation("Relance « essai non commence » : annule : condition (parent {Parent}).", candidat.ParentId);
                        annules++;
                        continue;
                    }

                    // UN COURRIEL NON TRANSACTIONNEL PAR 24 H (point 3) : reporté au lendemain (rattrapage J+2 / J+5).
                    if (_plafond is not null
                        && await _plafond.DejaServiAsync(candidat.ParentId, candidat.Mail, DateTime.UtcNow, objetsAccueil, ct) is not null)
                    {
                        reportes++;
                        continue;
                    }
                    traites++;

                    var reservation = await _envois.ReserverAsync(
                        CodeModeleMail.EssaiNonCommence, candidat.ParentId, $"parent:{candidat.ParentId}:etape:{etape}",
                        maintenantUtc, ct);
                    if (reservation is null) continue;

                    bool parti;
                    try
                    {
                        if (!pieces.TryGetValue(modele.Id, out var sesPieces))
                        {
                            sesPieces = await _modeles.GetPiecesAsync(modele.Id, ct);
                            pieces[modele.Id] = sesPieces;
                        }

                        var courriel = _composeur.Composer(modele, sesPieces, Variables(candidat, site));

                        // LA RELANCE A SON PROPRE OBJET (Slimane, objets « B ») : même message, autre accroche.
                        var sujet = etape == 2 ? RelanceEssaiNonCommence.ObjetRelance(avecEnfant) : courriel.Sujet;

                        session ??= _email.OuvrirSession();
                        parti = await session.EnvoyerAsync(
                            candidat.Mail, sujet, "diffusion", courriel.Valeurs, courriel.Images, courriel.Documents, null, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Relance « essai non commence » : echec vers le parent {Parent}.", candidat.ParentId);
                        parti = false;
                    }

                    if (parti)
                    {
                        await _envois.MarquerAsync(reservation.Value, StatutEnvoiAutomatique.Envoye, ct);
                        if (etape == 1) premiers++;
                        else relances++;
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
                _logger.LogInformation(
                    "Relance « essai non commence » : {Annules} annule(s) : condition, {Reportes} reporte(s) : plafond 24 h.", annules, reportes);
            }

            if (premiers + relances + echecs == 0) return null;

            var resultat = $"{premiers} premier(s) courriel(s), {relances} relance(s), {echecs} échec(s)";
            _logger.LogInformation("Relance « essai non commence » : {Resultat}.", resultat);

            foreach (var modele in modeles.Values)
            {
                await _modeles.NoterEnvoiAsync(modele.Id, DateTime.UtcNow, resultat, ct);
            }

            return resultat;
        }

        private static IReadOnlyDictionary<string, ValeurVariable> Variables(CandidatEssaiNonCommence candidat, string site)
        {
            var variables = new Dictionary<string, ValeurVariable>
            {
                ["prenom"] = new(candidat.Prenom?.Trim() ?? string.Empty),
                ["lienTarifs"] = new("voir les formules", $"{site}/tarifs"),
            };

            // Un courriel de service : jamais de marqueur brut `{{lien_desinscription}}` chez le parent.
            DiffusionService.RetirerLienDesinscription(variables);
            return variables;
        }

        /// <summary>
        /// LES COMPTES DE TEST (Adam, démonstration) : `Courrier:EssaiNonCommence:AdressesExclues` (liste ou « a,b ») et
        /// `Admin:CompteTest:Email`. Les enfants nommés « Test » sont écartés par la requête.
        /// </summary>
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
