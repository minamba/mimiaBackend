using System.Text.RegularExpressions;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Notifications
{
    /// <summary>
    /// LES ADRESSES EN COPIE REÇOIVENT TOUT — Camara, le 13/12/2026 : « ils peuvent recevoir tous les mails ». Une
    /// enveloppe, la plus extérieure : tout courriel de l'API adressé à un compte qui a des adresses en copie part aussi,
    /// à l'identique, à chacune d'elles (un message par adresse : aucune ne voit les autres).
    ///
    /// UN SEUL ENDROIT, et c'est voulu : une liste de courriels « à copier » se serait périmée au premier courriel ajouté.
    ///
    /// CE QUI N'EST PAS COPIÉ : ce que le serveur d'identité envoie lui-même (confirmation de l'adresse, réinitialisation
    /// du mot de passe). Il ne passe pas par ici, et c'est la bonne frontière : un lien qui ouvre le compte ne doit
    /// arriver qu'à l'adresse qui s'y connecte.
    ///
    /// LES COPIES PASSENT PAR LA SUITE DE LA CHAÎNE (bannis, historique), jamais par cette enveloppe : une copie n'en
    /// déclenche pas d'autre. LE RÉSULTAT RENDU EST CELUI DE L'ADRESSE DU COMPTE : une copie en échec ne fait pas croire
    /// que le courriel n'est pas parti, et les compteurs d'une diffusion restent ceux des parents.
    /// UNE PANNE DE LECTURE DES COPIES N'EMPÊCHE RIEN : journalisée, le courriel part à l'adresse du compte.
    ///
    /// JAMAIS DE LIEN DE DÉSINSCRIPTION DANS UNE COPIE (Camara, 13/12/2026) : le lien est signé au nom du PARENT, une
    /// copie qui cliquerait désinscrirait le compte. La copie perd l'en-tête `List-Unsubscribe`, tout lien vers
    /// `/desabonnement` du corps, et sa mention de pied dit qu'elle est en copie : pour ne plus rien recevoir, elle
    /// demande au titulaire du compte de retirer son adresse.
    /// </summary>
    public class ServiceEmailCopies : IServiceEmail
    {
        private readonly IServiceEmail _service;
        private readonly IParentRepository _parents;
        private readonly ILogger<ServiceEmailCopies> _logger;

        public ServiceEmailCopies(IServiceEmail service, IParentRepository parents, ILogger<ServiceEmailCopies> logger)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _parents = parents ?? throw new ArgumentNullException(nameof(parents));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public bool Disponible => _service.Disponible;

        public async Task<bool> EnvoyerAsync(
            string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs, CancellationToken ct = default)
        {
            var parti = await _service.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, ct);

            foreach (var copie in await CopiesDeAsync(destinataire, ct))
            {
                await _service.EnvoyerAsync(copie, sujet, gabarit, PourUneCopie(valeurs), ct);
            }

            return parti;
        }

        public async Task<ResultatDiffusion> DiffuserAsync(
            IReadOnlyList<string> destinataires,
            string sujet,
            string gabarit,
            IDictionary<string, string> valeurs,
            IReadOnlyList<PieceMail>? imagesIntegrees = null,
            IReadOnlyList<PieceMail>? piecesJointes = null,
            IProgress<int>? avancement = null,
            CancellationToken ct = default,
            Expediteur? expediteur = null,
            IReadOnlyList<string>? copies = null,
            IReadOnlyList<string>? copiesCachees = null,
            IReadOnlyDictionary<string, string>? enTetes = null)
        {
            var resultat = await _service.DiffuserAsync(
                destinataires, sujet, gabarit, valeurs, imagesIntegrees, piecesJointes, avancement, ct, expediteur,
                copies, copiesCachees, enTetes);

            // UN SECOND PASSAGE POUR LES ADRESSES EN COPIE, sans les Cc / Cci du message d'origine (ils les ont déjà
            // reçus) ni la progression (elle compte les parents). Les adresses déjà dans la liste ne reçoivent rien de plus.
            var dejaServies = new HashSet<string>(
                destinataires.Concat(copies ?? []).Concat(copiesCachees ?? []).Select(Cle));
            var enPlus = new List<string>();

            foreach (var liste in (await CopiesDeAsync(destinataires, ct)).Values)
            {
                foreach (var copie in liste)
                {
                    if (dejaServies.Add(Cle(copie))) enPlus.Add(copie);
                }
            }

            if (enPlus.Count > 0)
            {
                var deCopie = await _service.DiffuserAsync(
                    enPlus, sujet, gabarit, PourUneCopie(valeurs), imagesIntegrees, piecesJointes, null, ct, expediteur,
                    null, null, null);

                _logger.LogInformation(
                    "Courriel « {Sujet} » : {Envoyes} adresse(s) en copie servie(s), {Echecs} echec(s).",
                    sujet, deCopie.Envoyes, deCopie.Echecs);
            }

            return resultat;
        }

        public Task<string> ComposerAsync(string sujet, string gabarit, IDictionary<string, string> valeurs) =>
            _service.ComposerAsync(sujet, gabarit, valeurs);

        public Task<string> RendreAsync(string sujet, string gabarit, IDictionary<string, string> valeurs) =>
            _service.RendreAsync(sujet, gabarit, valeurs);

        public ISessionEnvoi OuvrirSession() => new SessionCopies(_service.OuvrirSession(), this);

        private static string Cle(string adresse) => adresse.Trim().ToLowerInvariant();

        /// <summary>La mention de pied d'une copie : ni compte ni lien, la marche à suivre pour ne plus rien recevoir.</summary>
        public const string MentionCopie =
            "Vous recevez ce message en copie, à la demande du titulaire d'un compte Mimia. "
            + "Pour ne plus le recevoir, demandez-lui de retirer votre adresse de son compte.";

        // Un lien <a …href="…/desabonnement…">…</a> (page du site ou désinscription en un clic), puis toute adresse nue
        // qui y mène encore (texte brut, attribut resté hors d'une balise <a>).
        private static readonly Regex LienDesinscription = new(
            @"<a\s[^>]*href\s*=\s*[""'][^""']*/desabonnement[^""']*[""'][^>]*>.*?</a>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex AdresseDesinscription = new(
            @"https?://[^\s""'<>]*/desabonnement[^\s""'<>]*",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Les valeurs du courriel, SANS LIEN DE DÉSINSCRIPTION, pour une adresse en copie. Une copie : les valeurs du
        /// parent ne sont pas touchées (il peut encore les réutiliser après).
        /// </summary>
        public static IDictionary<string, string> PourUneCopie(IDictionary<string, string> valeurs)
        {
            var copie = new Dictionary<string, string>(valeurs.Count + 1);

            foreach (var (cle, valeur) in valeurs)
            {
                copie[cle] = string.IsNullOrEmpty(valeur)
                    ? valeur
                    : AdresseDesinscription.Replace(LienDesinscription.Replace(valeur, string.Empty), string.Empty);
            }

            copie["mentionPied"] = MentionCopie;
            return copie;
        }

        private async Task<string[]> CopiesDeAsync(string? destinataire, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(destinataire)) return [];
            var trouvees = await CopiesDeAsync([destinataire], ct);
            return trouvees.TryGetValue(Cle(destinataire), out var liste) ? liste : [];
        }

        private async Task<IReadOnlyDictionary<string, string[]>> CopiesDeAsync(
            IReadOnlyCollection<string> destinataires, CancellationToken ct)
        {
            try
            {
                var trouvees = await _parents.GetAdressesCopieParMailAsync(destinataires, ct);

                // Jamais l'adresse du compte elle-même en copie (la validation l'interdit, la garde coûte une ligne).
                return trouvees.ToDictionary(
                    p => p.Key,
                    p => p.Value.Where(c => Cle(c) != p.Key).ToArray());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Adresses en copie illisibles : le courriel part a l'adresse du compte seulement.");
                return new Dictionary<string, string[]>();
            }
        }

        /// <summary>La session d'envoi (plusieurs courriels sur une connexion) : chaque message part aussi aux copies.</summary>
        private sealed class SessionCopies : ISessionEnvoi
        {
            private readonly ISessionEnvoi _session;
            private readonly ServiceEmailCopies _service;

            public SessionCopies(ISessionEnvoi session, ServiceEmailCopies service)
            {
                _session = session;
                _service = service;
            }

            // LES COMPTEURS DE LA SESSION COMPTENT AUSSI LES COPIES (un message envoyé est un message envoyé) ; les
            // appelants s'en servent pour journaliser, jamais pour décider.
            public int Envoyes => _session.Envoyes;

            public int Echecs => _session.Echecs;

            public async Task<bool> EnvoyerAsync(
                string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs, CancellationToken ct = default)
            {
                var parti = await _session.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, ct);

                foreach (var copie in await _service.CopiesDeAsync(destinataire, ct))
                {
                    await _session.EnvoyerAsync(copie, sujet, gabarit, PourUneCopie(valeurs), ct);
                }

                return parti;
            }

            public async Task<bool> EnvoyerAsync(
                string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                IReadOnlyList<PieceMail>? images, IReadOnlyList<PieceMail>? documents,
                IReadOnlyDictionary<string, string>? enTetes, CancellationToken ct = default)
            {
                var parti = await _session.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, images, documents, enTetes, ct);

                foreach (var copie in await _service.CopiesDeAsync(destinataire, ct))
                {
                    // Sans `enTetes` : c'est là que voyage `List-Unsubscribe`.
                    await _session.EnvoyerAsync(copie, sujet, gabarit, PourUneCopie(valeurs), images, documents, null, ct);
                }

                return parti;
            }

            public ValueTask DisposeAsync() => _session.DisposeAsync();
        }
    }
}
