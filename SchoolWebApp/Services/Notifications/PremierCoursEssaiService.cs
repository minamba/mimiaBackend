using Microsoft.Extensions.Options;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Notifications
{
    public interface IPremierCoursEssaiService
    {
        /// <summary>5 b : les rappels du 1er cours à l'heure choisie. Rend le résultat en une phrase, ou nul.</summary>
        Task<string?> RappelsAsync(DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>5 a : les comptes rendus 1 h après le 1er cours. Rend le résultat en une phrase, ou nul.</summary>
        Task<string?> ComptesRendusAsync(DateTime maintenantUtc, CancellationToken ct = default);
    }

    /// <summary>
    /// LE 1ER COURS DE L'ESSAI — Min's, le 12/12/2026 (oui 6820). Règles dans <see cref="PremierCoursEssai"/>.
    /// - MODÈLES SEMÉS ÉTEINTS (textes provisoires) : rien ne part tant que Min's n'a pas dit oui sur l'aperçu et allumé.
    /// - COURRIELS DE SERVICE (relation client, aucune offre) : sans lien de désinscription, comme la relance de l'essai.
    /// - UNE FOIS PAR FOYER : journal `EnvoiAutomatique` (clé `parent:{id}`), écrit AVANT l'envoi ; un échec rend la place.
    /// - RÈGLE COMMUNE : le rappel passe en premier et n'est jamais bloqué ; le compte rendu attend le lendemain si le parent
    ///   a déjà reçu un courriel aujourd'hui (ou si son rappel est programmé aujourd'hui).
    /// - Aucun appel au modèle d'IA.
    /// </summary>
    public class PremierCoursEssaiService : IPremierCoursEssaiService
    {
        private static readonly string[] DomainesDeTest = ["@exemple.test", "@exemple.invalid", "@example.com", "@example.org"];

        private readonly IModeleMailRepository _modeles;
        private readonly IEnvoiAutomatiqueRepository _envois;
        private readonly ISuiviEssaiRepository _suivi;
        private readonly IComposeurModeleMail _composeur;
        private readonly IServiceEmail _email;
        private readonly IConfiguration _configuration;
        private readonly OptionsEmail _options;
        private readonly ILogger<PremierCoursEssaiService> _logger;
        private readonly IPlafondMarketing? _plafond;

        public PremierCoursEssaiService(
            IModeleMailRepository modeles,
            IEnvoiAutomatiqueRepository envois,
            ISuiviEssaiRepository suivi,
            IComposeurModeleMail composeur,
            IServiceEmail email,
            IConfiguration configuration,
            IOptions<OptionsEmail> options,
            ILogger<PremierCoursEssaiService> logger,
            IPlafondMarketing? plafond = null)
        {
            _plafond = plafond;
            _modeles = modeles;
            _envois = envois;
            _suivi = suivi;
            _composeur = composeur;
            _email = email;
            _configuration = configuration;
            _options = options.Value;
            _logger = logger;
        }

        private string Site => (_options.UrlSite ?? "https://mimia.fr").TrimEnd('/');

        // ------------------------------------------------------------------ 5 b : rappel
        public async Task<string?> RappelsAsync(DateTime maintenantUtc, CancellationToken ct = default)
        {
            var modele = await ModeleAllumeAsync(CodeModeleMail.RappelPremierCours, ct);

            // MODÈLE ÉTEINT : les rappels restent « programmés » (rien n'est clos, rien ne part). Quand il sera allumé, seuls
            // ceux encore dans leur demi-heure partiront ; les autres passeront « manqué ».
            if (modele is null) return null;

            var limite = Math.Max(1, _configuration.GetValue("Courrier:PremierCours:ParPassage", 100));
            var rappels = await _suivi.GetRappelsAsync(maintenantUtc, AdressesExclues(), limite, ct);
            if (rappels.Count == 0) return null;

            IReadOnlyList<PieceModeleMailContenu>? pieces = null;
            int envoyes = 0, annules = 0, manques = 0, echecs = 0;
            ISessionEnvoi? session = null;

            try
            {
                foreach (var rappel in rappels)
                {
                    ct.ThrowIfCancellationRequested();

                    var essaiActif = rappel.EssaiActif && !EstDeTest(rappel.Mail);
                    switch (PremierCoursEssai.Rappel(rappel.HeureUtc, maintenantUtc, rappel.UnCoursACommence, essaiActif))
                    {
                        case PremierCoursEssai.DecisionRappel.Attendre:
                            continue;
                        case PremierCoursEssai.DecisionRappel.Annuler:
                            await _suivi.CloreRappelAsync(rappel.LigneId, PremierCoursEssai.StatutAnnule, ct);
                            annules++;
                            continue;
                        case PremierCoursEssai.DecisionRappel.Manquer:
                            await _suivi.CloreRappelAsync(rappel.LigneId, PremierCoursEssai.StatutManque, ct);
                            manques++;
                            continue;
                    }

                    // REVÉRIFICATION JUSTE AVANT L'ENVOI (13/12/2026, oui 7231 point 2) : le rappel relu (un cours commencé,
                    // un essai fini ou une heure changée depuis la requête du lot → pas d'envoi). Le rappel, demandé par le
                    // parent, n'est pas soumis au plafond de 24 h (règle du 12/12 : « sauf le rappel du 1er cours »).
                    var reluRappel = (await _suivi.GetRappelsAsync(DateTime.UtcNow, AdressesExclues(), 500, ct))
                        .FirstOrDefault(r => r.LigneId == rappel.LigneId);
                    if (reluRappel is null || reluRappel.UnCoursACommence || !reluRappel.EssaiActif
                        || reluRappel.HeureUtc != rappel.HeureUtc)
                    {
                        _logger.LogInformation("Rappel du 1er cours : annule : condition (parent {Parent}).", rappel.ParentId);
                        continue;
                    }

                    // PRISE AVANT L'ENVOI : un autre passage, ou un parent qui vient de changer d'heure, l'emporte.
                    if (!await _suivi.PrendreRappelAsync(rappel.LigneId, rappel.HeureUtc, ct)) continue;

                    bool parti;
                    try
                    {
                        pieces ??= await _modeles.GetPiecesAsync(modele.Id, ct);
                        var heure = HeureFrance.Locale(rappel.HeureUtc);
                        var variables = Variables(rappel.Prenom, rappel.PrenomEnfant, new Dictionary<string, string>
                        {
                            ["heure"] = heure.Minute == 0 ? $"{heure.Hour} h" : $"{heure.Hour} h {heure.Minute:00}",
                        });
                        var courriel = _composeur.Composer(modele, pieces, variables);

                        session ??= _email.OuvrirSession();
                        parti = await session.EnvoyerAsync(
                            rappel.Mail, courriel.Sujet, "diffusion", courriel.Valeurs, courriel.Images, courriel.Documents, null, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Rappel du 1er cours : echec vers le parent {Parent}.", rappel.ParentId);
                        parti = false;
                    }

                    if (parti)
                    {
                        await _envois.MarquerAsync(rappel.LigneId, StatutEnvoiAutomatique.Envoye, ct);
                        envoyes++;
                    }
                    else
                    {
                        // Pas de nouvel essai : « à 18 h 30 » renvoyé une demi-heure plus tard serait faux.
                        await _envois.MarquerAsync(rappel.LigneId, StatutEnvoiAutomatique.Echec, ct);
                        echecs++;
                    }
                }
            }
            finally
            {
                if (session is not null) await session.DisposeAsync();
            }

            if (envoyes + annules + manques + echecs == 0) return null;

            var resultat = $"{envoyes} rappel(s) envoyé(s), {annules} annulé(s), {manques} manqué(s), {echecs} échec(s)";
            _logger.LogInformation("Rappel du 1er cours : {Resultat}.", resultat);
            if (envoyes + echecs > 0) await _modeles.NoterEnvoiAsync(modele.Id, DateTime.UtcNow, resultat, ct);
            return resultat;
        }

        // ------------------------------------------------------------------ 5 a : compte rendu
        public async Task<string?> ComptesRendusAsync(DateTime maintenantUtc, CancellationToken ct = default)
        {
            var paris = HeureFrance.Locale(maintenantUtc);
            if (!PremierCoursEssai.DansLaJournee(paris)) return null;

            var modeles = new Dictionary<bool, ModeleMailDetail>();
            foreach (var avecRapport in new[] { true, false })
            {
                var code = avecRapport ? CodeModeleMail.CompteRenduPremierCours : CodeModeleMail.CompteRenduPremierCoursSansRapport;
                if (await ModeleAllumeAsync(code, ct) is { } modele) modeles[avecRapport] = modele;
            }

            if (modeles.Count == 0) return null;

            var limite = Math.Max(1, _configuration.GetValue("Courrier:PremierCours:ParPassage", 100));
            var candidats = await _suivi.GetCandidatsCompteRenduAsync(
                maintenantUtc.AddDays(-PremierCoursEssai.AgeMaxCompteRenduJours),
                maintenantUtc - PremierCoursEssai.DelaiCompteRendu,
                AdressesExclues(), maintenantUtc, limite, ct);
            if (candidats.Count == 0) return null;

            var (debut, fin) = JourDeParis(paris);
            var rappelActif = await RappelActifAsync(_modeles, ct);
            var dejaServis = await _suivi.GetParentsDejaServisAsync(candidats.Select(c => c.ParentId).ToList(), debut, fin, rappelActif, ct);

            var pieces = new Dictionary<int, IReadOnlyList<PieceModeleMailContenu>>();
            int avec = 0, sans = 0, reportes = 0, echecs = 0;
            ISessionEnvoi? session = null;

            try
            {
                foreach (var candidat in candidats)
                {
                    ct.ThrowIfCancellationRequested();

                    if (EstDeTest(candidat.Mail)) continue;
                    if (!PremierCoursEssai.CompteRenduDu(
                            maintenantUtc, paris, candidat.PremierCoursUtc, candidat.DernierMessageUtc, candidat.SecondesUtilisees))
                    {
                        continue;
                    }

                    // RÈGLE COMMUNE : déjà un courriel aujourd'hui → demain.
                    if (dejaServis.Contains(candidat.ParentId))
                    {
                        reportes++;
                        continue;
                    }

                    var avecRapport = candidat.DernierRapport is { } r
                                      && (!string.IsNullOrWhiteSpace(r.Travaille) || !string.IsNullOrWhiteSpace(r.ARevoir));
                    if (!modeles.TryGetValue(avecRapport, out var modele)) continue;

                    // REVÉRIFICATION JUSTE AVANT L'ENVOI (13/12/2026, oui 7231 point 2) : la règle relue (toujours en essai,
                    // minutes restantes, pas encore servi, même version) ; sinon pas d'envoi.
                    var relu = (await _suivi.GetCandidatsCompteRenduAsync(
                            DateTime.UtcNow.AddDays(-PremierCoursEssai.AgeMaxCompteRenduJours),
                            DateTime.UtcNow - PremierCoursEssai.DelaiCompteRendu,
                            AdressesExclues(), DateTime.UtcNow, 500, ct))
                        .FirstOrDefault(c => c.ParentId == candidat.ParentId);
                    var reluAvecRapport = relu?.DernierRapport is { } rr
                                          && (!string.IsNullOrWhiteSpace(rr.Travaille) || !string.IsNullOrWhiteSpace(rr.ARevoir));
                    if (relu is null || reluAvecRapport != avecRapport)
                    {
                        _logger.LogInformation("Compte rendu du 1er cours : annule : condition (parent {Parent}).", candidat.ParentId);
                        continue;
                    }

                    // UN COURRIEL NON TRANSACTIONNEL PAR 24 H (point 3) : reporté au passage suivant.
                    if (_plafond is not null
                        && await _plafond.DejaServiAsync(candidat.ParentId, candidat.Mail, DateTime.UtcNow, null, ct) is not null)
                    {
                        reportes++;
                        continue;
                    }

                    // UNE FOIS PAR FOYER, les deux versions sous la même clé : chaque version a son code au journal, et la
                    // requête écarte un foyer qui a l'une OU l'autre.
                    var reservation = await _envois.ReserverAsync(
                        modele.Code!, candidat.ParentId, PremierCoursEssai.Cle(candidat.ParentId), maintenantUtc, ct);
                    if (reservation is null) continue;

                    bool parti;
                    try
                    {
                        if (!pieces.TryGetValue(modele.Id, out var sesPieces))
                        {
                            sesPieces = await _modeles.GetPiecesAsync(modele.Id, ct);
                            pieces[modele.Id] = sesPieces;
                        }

                        var restantes = PremierCoursEssai.MinutesRestantes(candidat.SecondesAllouees, candidat.SecondesUtilisees);
                        var variables = Variables(candidat.Prenom, candidat.PrenomEnfant, new Dictionary<string, string>
                        {
                            ["minutesRestantes"] = restantes.ToString(),
                            ["matiere"] = candidat.DernierRapport?.Matiere?.Trim() ?? string.Empty,
                            ["travaille"] = candidat.DernierRapport?.Travaille?.Trim() ?? string.Empty,
                            ["aRevoir"] = candidat.DernierRapport?.ARevoir?.Trim() ?? string.Empty,
                        });
                        var courriel = _composeur.Composer(modele, sesPieces, variables);

                        session ??= _email.OuvrirSession();
                        parti = await session.EnvoyerAsync(
                            candidat.Mail, courriel.Sujet, "diffusion", courriel.Valeurs, courriel.Images, courriel.Documents, null, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Compte rendu du 1er cours : echec vers le parent {Parent}.", candidat.ParentId);
                        parti = false;
                    }

                    if (parti)
                    {
                        await _envois.MarquerAsync(reservation.Value, StatutEnvoiAutomatique.Envoye, ct);
                        if (avecRapport) avec++;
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

            if (avec + sans + echecs == 0) return null;

            var resultat = $"{avec} compte(s) rendu(s) avec rapport, {sans} sans rapport, {reportes} reporté(s), {echecs} échec(s)";
            _logger.LogInformation("Compte rendu du 1er cours : {Resultat}.", resultat);
            foreach (var modele in modeles.Values) await _modeles.NoterEnvoiAsync(modele.Id, DateTime.UtcNow, resultat, ct);
            return resultat;
        }

        // ------------------------------------------------------------------ outils
        /// <summary>Le jour de Paris qui contient `paris`, en bornes UTC [début, fin[.</summary>
        public static (DateTime Debut, DateTime Fin) JourDeParis(DateTime paris) =>
            (HeureFrance.VersUtc(paris.Date), HeureFrance.VersUtc(paris.Date.AddDays(1)));

        private async Task<ModeleMailDetail?> ModeleAllumeAsync(string code, CancellationToken ct)
        {
            var modele = await _modeles.GetParCodeAsync(code, ct);
            if (EstAllume(modele)) return modele;

            if (modele is { Actif: true, Texte: { } texte } && !string.IsNullOrWhiteSpace(modele.Sujet) && HtmlSansMarqueur(texte))
            {
                _logger.LogWarning("1er cours de l'essai : template {Code} en HTML sans marqueur, non envoye.", code);
            }

            return null;
        }

        /// <summary>
        /// Un modèle « allumé » : actif, sujet et texte non vides, et pas un HTML sans son marqueur « HTML COMPLET » (il
        /// partirait en code brut chez le parent). La même règle pour l'envoi et pour `rappelActif`.
        /// </summary>
        public static bool EstAllume(ModeleMailDetail? modele) =>
            modele is { Actif: true }
            && !string.IsNullOrWhiteSpace(modele.Sujet) && !string.IsNullOrWhiteSpace(modele.Texte)
            && !HtmlSansMarqueur(modele.Texte);

        private static bool HtmlSansMarqueur(string texte) => texte.TrimStart().StartsWith('<') && !HtmlComplet.Est(texte);

        /// <summary>
        /// LE RAPPEL DU 1ER COURS EST-IL ALLUMÉ ? (contrôle d'Ismail S2, 12/12/2026) Tant qu'il est éteint, une heure
        /// « programmée » ne décale pas la relance J+1 et ne bloque aucun courriel du jour ; l'écran masque le choix de l'heure.
        /// </summary>
        public static async Task<bool> RappelActifAsync(IModeleMailRepository modeles, CancellationToken ct = default) =>
            EstAllume(await modeles.GetParCodeAsync(CodeModeleMail.RappelPremierCours, ct));

        private IReadOnlyDictionary<string, ValeurVariable> Variables(
            string? prenom, string? prenomEnfant, IReadOnlyDictionary<string, string> autres)
        {
            var variables = new Dictionary<string, ValeurVariable>
            {
                ["prenom"] = new(prenom?.Trim() ?? string.Empty),
                ["prenomEnfant"] = new(string.IsNullOrWhiteSpace(prenomEnfant) ? "votre enfant" : prenomEnfant.Trim()),
                ["lienCours"] = new("continuer avec son professeur",
                    $"{Site}/connexion?suite=%2Feleves&utm_source=mail&utm_medium=service&utm_campaign=premier-cours"),
            };
            foreach (var (cle, valeur) in autres) variables[cle] = new(valeur);

            // Un courriel de service : jamais de marqueur brut `{{lien_desinscription}}` chez le parent.
            DiffusionService.RetirerLienDesinscription(variables);
            return variables;
        }

        /// <summary>Les comptes de test : la même liste que la relance « essai non commencé ».</summary>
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
