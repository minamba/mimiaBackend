using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services.PiecesJointes;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;
using UglyToad.PdfPig;
using M = SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Api.Services.AnnalesExamens
{
    /// <summary>
    /// LES ANNALES, DE LA PAGE OFFICIELLE À LA FICHE (29/11/2026) — voir <see cref="M.Annales"/>.
    ///
    /// 1. LA PAGE : cherchée dans l'index de l'Internet Archive par son titre annuel (le site du ministère refuse les
    ///    robots : 403), ou collée par l'administrateur. Lue en direct si possible, sinon par sa copie archivée.
    /// 2. LES PDF : ceux de métropole, téléchargés EN DIRECT chez le ministère (les fichiers ne sont pas bloqués),
    ///    à défaut par l'Internet Archive. Gratuit.
    /// 3. LE RATTACHEMENT : chaque PDF est rattaché à une de nos épreuves d'après l'EN-TÊTE de sa première page (code
    ///    « 26GENMATME1 », matière, série, durée), par Claude Haiku en un seul appel (≈ 1 centime). Les titres de la
    ///    page mentent parfois (maths rangées sous « Sciences » en 2026).
    /// 4. LA FICHE : Claude Sonnet lit le sujet et la définition officielle de l'épreuve de la session suivante, et
    ///    écrit la fiche de structure SANS recopier d'énoncé (≈ 0,06 $ mesuré sur le brevet de maths 2026).
    /// </summary>
    public class AnnalesService
    {
        public const string NomClientHttp = "Annales";

        private readonly IHttpClientFactory _http;
        private readonly AnthropicClient _client;
        private readonly OptionsClaude _options;
        private readonly IJournalClaudeRepository _journal;
        private readonly IAnnaleRepository _annales;
        private readonly IStockageAnnales _stockage;
        private readonly ILogger<AnnalesService> _logger;

        public AnnalesService(
            IHttpClientFactory http,
            AnthropicClient client,
            IOptions<OptionsClaude> options,
            IJournalClaudeRepository journal,
            IAnnaleRepository annales,
            IStockageAnnales stockage,
            ILogger<AnnalesService> logger)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _journal = journal ?? throw new ArgumentNullException(nameof(journal));
            _annales = annales ?? throw new ArgumentNullException(nameof(annales));
            _stockage = stockage ?? throw new ArgumentNullException(nameof(stockage));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>Ce qu'une recherche a fait, pour l'administrateur et l'alerte.</summary>
        public sealed record Bilan(bool PageTrouvee, string? PageUrl, int Candidats, int Telecharges, int Sujets, string? Erreur);

        // ------------------------------------------------------------------ 1 à 3 : la campagne d'une année

        /// <summary>
        /// La recherche d'une année : page, PDF, rattachement, sujets en base (statut « à générer »). Le lien collé par
        /// l'administrateur passe avant la recherche. Met la campagne à jour. Ne génère AUCUNE fiche.
        /// </summary>
        public async Task<Bilan> ChercherAsync(int annee, string? lienManuel, CancellationToken ct)
        {
            var campagne = await _annales.GetCampagneAsync(annee, ct) ?? new AnnaleCampagne { Annee = annee };
            campagne.DerniereTentativeLe = DateTime.UtcNow;

            if (!string.IsNullOrWhiteSpace(lienManuel))
            {
                campagne.PageUrl = lienManuel.Trim();
                campagne.LienManuel = true;
            }

            Bilan bilan;
            try
            {
                bilan = await TraiterAsync(annee, campagne, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Annales {Annee} : recherche en echec.", annee);
                bilan = new Bilan(campagne.PageTrouveeLe is not null, campagne.PageUrl, 0, 0, 0, ex.Message);
            }

            campagne.Erreur = bilan.Erreur;
            if (bilan.PageTrouvee)
            {
                campagne.PageUrl = bilan.PageUrl;
                campagne.PageTrouveeLe ??= DateTime.UtcNow;
            }

            if (bilan.Sujets > 0)
            {
                campagne.TraiteeLe = DateTime.UtcNow;
                campagne.Sujets = bilan.Sujets;
            }

            await _annales.EnregistrerCampagneAsync(campagne, ct);

            _logger.LogInformation(
                "Annales {Annee} : page {Page}, {Candidats} PDF de metropole, {Telecharges} telecharge(s), {Sujets} sujet(s) rattache(s){Erreur}.",
                annee, bilan.PageUrl ?? "introuvable", bilan.Candidats, bilan.Telecharges, bilan.Sujets,
                bilan.Erreur is null ? string.Empty : " — " + bilan.Erreur);

            return bilan;
        }

        private async Task<Bilan> TraiterAsync(int annee, AnnaleCampagne campagne, CancellationToken ct)
        {
            if (!_stockage.Preparer()) return new Bilan(false, campagne.PageUrl, 0, 0, 0, "Disque des annales non prêt (marque STOCKAGE-MIMIA absente).");

            // LA PAGE : le lien collé, sinon la recherche dans l'index de l'Internet Archive.
            var adresse = campagne.LienManuel && !string.IsNullOrWhiteSpace(campagne.PageUrl)
                ? campagne.PageUrl!
                : await ChercherPageAsync(annee, ct);

            if (adresse is null) return new Bilan(false, null, 0, 0, 0, "Page des sujets introuvable dans l'index de l'Internet Archive.");

            var html = await LirePageAsync(adresse, ct);
            if (html is null) return new Bilan(false, adresse, 0, 0, 0, "Page des sujets illisible (site et Internet Archive).");

            var liens = PageAnnales.Liens(html);
            var candidats = PageAnnales.Candidats(liens);
            if (candidats.Count == 0)
            {
                return new Bilan(true, Origine(adresse), 0, 0, 0,
                    $"Aucun sujet de métropole sur la page ({liens.Count} PDF en tout) : est-ce la bonne page ?");
            }

            // LES PDF ET LEUR EN-TÊTE.
            var lus = new List<(int Id, PageAnnales.Lien Lien, byte[] Octets, string EnTete)>();
            foreach (var lien in candidats)
            {
                ct.ThrowIfCancellationRequested();
                var octets = await TelechargerAsync(lien.Url, ct);
                if (octets is null) continue;
                lus.Add((lus.Count + 1, lien, octets, EnTete(octets)));
            }

            if (lus.Count == 0) return new Bilan(true, Origine(adresse), candidats.Count, 0, 0, "Aucun PDF n'a pu être téléchargé.");

            // LE RATTACHEMENT.
            var epreuves = await _annales.GetEpreuvesAsync(annee, ct);
            if (epreuves.Count == 0) return new Bilan(true, Origine(adresse), candidats.Count, lus.Count, 0, "Aucune épreuve en base.");

            var reponse = await AppelerAsync(
                _options.ModeleTranscription, 4000, ConsigneRattachement,
                [new TextBlockParam { Text = CorpusRattachement(annee, epreuves, lus.Select(l => (l.Id, l.Lien, l.EnTete))) }],
                "annales-rattachement", ct);

            var rattachements = AnalyserRattachement(reponse, epreuves.Select(e => e.Code), lus.Select(l => l.Id));
            if (rattachements is null) return new Bilan(true, Origine(adresse), candidats.Count, lus.Count, 0, "Rattachement illisible (réponse du modèle).");

            var parId = lus.ToDictionary(l => l.Id);
            var sujets = 0;

            foreach (var (code, ids) in rattachements)
            {
                var documents = new List<AnnaleDocument>();
                foreach (var id in ids.Take(M.Annales.DocumentsMax))
                {
                    var l = parId[id];
                    var chemin = await _stockage.EcrireAsync(annee, l.Octets, l.Lien.NomFichier, ct);
                    documents.Add(new AnnaleDocument { Nom = l.Lien.NomFichier, Url = l.Lien.Url, Chemin = chemin, Taille = l.Octets.Length });
                }

                var (cree, remplaces) = await _annales.AjouterSujetAsync(new AnnaleSujet
                {
                    Annee = annee,
                    EpreuveCode = code,
                    Source = Origine(adresse),
                    Documents = documents,
                }, ct);

                if (cree is null)
                {
                    // Déjà validé : les PDF tout juste écrits ne servent à rien.
                    foreach (var d in documents) _stockage.Supprimer(d.Chemin);
                    continue;
                }

                foreach (var chemin in remplaces) _stockage.Supprimer(chemin);
                sujets++;
            }

            return new Bilan(true, Origine(adresse), candidats.Count, lus.Count, sujets, sujets == 0 ? "Aucun sujet rattaché à nos épreuves." : null);
        }

        /// <summary>L'adresse officielle d'une page, même lue par l'Internet Archive.</summary>
        private static string Origine(string adresse)
        {
            var m = System.Text.RegularExpressions.Regex.Match(adresse, @"web\.archive\.org/web/\d+[a-z_]*/(?<o>.+)$");
            return m.Success ? m.Groups["o"].Value : adresse;
        }

        /// <summary>La page de l'année dans l'index de l'Internet Archive : son adresse officielle, ou null.</summary>
        private async Task<string?> ChercherPageAsync(int annee, CancellationToken ct)
        {
            var url = "https://web.archive.org/cdx/search/cdx?output=json&fl=timestamp,original,statuscode"
                + "&filter=statuscode:200&url=" + Uri.EscapeDataString(M.Annales.MotifPage(annee) + "*");

            var json = await LireTexteAsync(url, ct);
            return json is null ? null : PageAnnales.DerniereCopie(json)?.Url;
        }

        /// <summary>Le HTML de la page : en direct (le site refuse souvent les robots), sinon sa dernière copie archivée.</summary>
        private async Task<string?> LirePageAsync(string adresse, CancellationToken ct)
        {
            if (adresse.Contains("web.archive.org", StringComparison.OrdinalIgnoreCase)) return await LireTexteAsync(adresse, ct);

            var direct = await LireTexteAsync(adresse, ct);
            if (direct is not null && direct.Contains(".pdf", StringComparison.OrdinalIgnoreCase)) return direct;

            var cdx = await LireTexteAsync(
                "https://web.archive.org/cdx/search/cdx?output=json&fl=timestamp,original,statuscode&filter=statuscode:200&url="
                + Uri.EscapeDataString(adresse), ct);
            var copie = cdx is null ? null : PageAnnales.DerniereCopie(cdx);

            return copie is null ? null : await LireTexteAsync($"https://web.archive.org/web/{copie.Value.Horodatage}id_/{copie.Value.Url}", ct);
        }

        private async Task<string?> LireTexteAsync(string url, CancellationToken ct)
        {
            try
            {
                using var reponse = await _http.CreateClient(NomClientHttp).GetAsync(url, ct);
                if (!reponse.IsSuccessStatusCode)
                {
                    _logger.LogInformation("Annales : {Url} a repondu {Statut}.", url, (int)reponse.StatusCode);
                    return null;
                }

                return await reponse.Content.ReadAsStringAsync(ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                _logger.LogInformation("Annales : {Url} injoignable ({Erreur}).", url, ex.Message);
                return null;
            }
        }

        /// <summary>Un PDF : en direct chez le ministère, sinon par l'Internet Archive. Null si ce n'est pas un PDF.</summary>
        private async Task<byte[]?> TelechargerAsync(string url, CancellationToken ct)
        {
            foreach (var adresse in new[] { url, $"https://web.archive.org/web/2030id_/{url}" })
            {
                try
                {
                    using var reponse = await _http.CreateClient(NomClientHttp).GetAsync(adresse, ct);
                    if (!reponse.IsSuccessStatusCode) continue;

                    var octets = await reponse.Content.ReadAsByteArrayAsync(ct);
                    if (EstUnPdf(octets) && octets.Length <= M.Annales.PdfMax) return octets;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    _logger.LogInformation("Annales : PDF {Url} injoignable ({Erreur}).", adresse, ex.Message);
                }
            }

            return null;
        }

        public static bool EstUnPdf(byte[] octets) =>
            octets.Length > 5 && octets[0] == '%' && octets[1] == 'P' && octets[2] == 'D' && octets[3] == 'F';

        /// <summary>Le début du texte du PDF (sa première page, et la deuxième si la première est une couverture).</summary>
        public static string EnTete(byte[] octets)
        {
            try
            {
                using var pdf = PdfDocument.Open(octets);
                var texte = new StringBuilder();
                for (var n = 1; n <= Math.Min(2, pdf.NumberOfPages) && texte.Length < 700; n++)
                {
                    texte.Append(pdf.GetPage(n).Text).Append(' ');
                }

                var propre = System.Text.RegularExpressions.Regex.Replace(texte.ToString(), @"\s+", " ").Trim();
                return propre.Length <= 700 ? propre : propre[..700];
            }
            catch (Exception)
            {
                return "(texte illisible)";
            }
        }

        // ------------------------------------------------------------------ le rattachement

        private const string ConsigneRattachement = """
            Tu ranges des sujets officiels d'examen (brevet, bac) sous les épreuves d'une application de soutien scolaire.

            On te donne : la liste de NOS épreuves (code, examen, libellé), puis les PDF de la zone MÉTROPOLE de la page
            officielle des sujets (numéro, titre de la page, nom du fichier, début du texte du PDF).

            Règles :
            - Rattache d'après l'EN-TÊTE DU TEXTE (matière, série, intitulé de l'épreuve), jamais d'après le seul titre
              de la page : il peut être faux.
            - Brevet (DNB) : série GÉNÉRALE seulement. Le brevet de français a plusieurs PDF (compréhension et
              grammaire, dictée, rédaction) : rattache-les TOUS à l'épreuve de français. Le brevet de sciences : le
              sujet de sciences (deux disciplines).
            - Bac : un PDF va à l'épreuve de la même voie et de la même série (générale, technologique STMG, ST2S,
              STL, STI2D, professionnelle). Une spécialité a souvent deux sujets (jour 1 et jour 2) : rattache les deux.
              Philosophie générale et philosophie technologique sont deux épreuves distinctes. Les épreuves anticipées
              de première (français, mathématiques) vont aux épreuves anticipées.
            - Un PDF va à UNE épreuve au plus ; une épreuve reçoit au plus 4 PDF. Dans le doute, ne rattache pas.
            - Ignore les versions aménagées, les annexes à rendre si elles sont isolées, les sujets d'autres zones.

            Réponds UNIQUEMENT par ce JSON, sans texte autour :
            {"rattachements":[{"epreuve":"CODE","documents":[1,2]}]}
            """;

        private static string CorpusRattachement(
            int annee, IEnumerable<EpreuvePourAnnale> epreuves, IEnumerable<(int Id, PageAnnales.Lien Lien, string EnTete)> pdfs)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"SUJETS DE L'ANNÉE {annee}.");
            sb.AppendLine();
            sb.AppendLine("NOS ÉPREUVES :");
            foreach (var e in epreuves) sb.AppendLine($"- {e.Code} | {e.ExamenLibelle} | {e.Libelle}");
            sb.AppendLine();
            sb.AppendLine("LES PDF :");
            foreach (var (id, lien, entete) in pdfs)
            {
                sb.AppendLine($"[{id}] titre : {lien.Groupe} / {lien.Libelle} | fichier : {lien.NomFichier}");
                sb.AppendLine($"     texte : {entete}");
            }

            return sb.ToString();
        }

        /// <summary>
        /// Le JSON du modèle, vérifié : seules nos épreuves et les numéros fournis passent ; un PDF ne va qu'à la
        /// première épreuve qui le cite. Null si le JSON est illisible. Public pour être testé sans réseau.
        /// </summary>
        public static IReadOnlyList<(string Code, IReadOnlyList<int> Ids)>? AnalyserRattachement(
            string reponse, IEnumerable<string> codes, IEnumerable<int> ids)
        {
            var debut = reponse.IndexOf('{');
            var fin = reponse.LastIndexOf('}');
            if (debut < 0 || fin <= debut) return null;

            var connus = new HashSet<string>(codes, StringComparer.OrdinalIgnoreCase);
            var valides = new HashSet<int>(ids);
            var pris = new HashSet<int>();
            var sortie = new List<(string, IReadOnlyList<int>)>();

            try
            {
                using var doc = JsonDocument.Parse(reponse[debut..(fin + 1)]);
                if (!doc.RootElement.TryGetProperty("rattachements", out var liste) || liste.ValueKind != JsonValueKind.Array) return null;

                foreach (var r in liste.EnumerateArray())
                {
                    var code = r.TryGetProperty("epreuve", out var c) ? c.GetString()?.Trim().ToUpperInvariant() : null;
                    if (code is null || !connus.Contains(code) || sortie.Any(s => s.Item1 == code)) continue;
                    if (!r.TryGetProperty("documents", out var docs) || docs.ValueKind != JsonValueKind.Array) continue;

                    var siens = docs.EnumerateArray()
                        .Where(d => d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out _))
                        .Select(d => d.GetInt32())
                        .Where(id => valides.Contains(id) && pris.Add(id))
                        .Take(M.Annales.DocumentsMax)
                        .ToList();

                    if (siens.Count > 0) sortie.Add((code, siens));
                }
            }
            catch (JsonException)
            {
                return null;
            }

            return sortie;
        }

        // ------------------------------------------------------------------ 4 : la fiche

        /// <summary>Écrit la fiche d'un sujet (statut « à valider »), ou note l'erreur. Rend vrai si la fiche est écrite.</summary>
        public async Task<bool> GenererFicheAsync(int sujetId, CancellationToken ct)
        {
            var sujet = await _annales.GetSujetAsync(sujetId, ct);
            if (sujet is null) return false;

            try
            {
                var epreuve = (await _annales.GetEpreuvesAsync(sujet.Annee, ct)).FirstOrDefault(e => e.Code == sujet.EpreuveCode)
                    ?? (await _annales.GetEpreuvesAsync(sujet.Annee - 1, ct)).FirstOrDefault(e => M.Annales.CleStable(e.Code) == sujet.Cle);

                var blocs = new List<ContentBlockParam>();
                foreach (var d in sujet.Documents)
                {
                    var octets = await _stockage.LireAsync(d.Chemin, ct);
                    if (octets is null) continue;
                    blocs.Add(new DocumentBlockParam { Source = new Base64PdfSource { Data = Convert.ToBase64String(octets) }, Title = d.Nom });
                }

                if (blocs.Count == 0)
                {
                    await _annales.EnregistrerFicheAsync(sujetId, null, M.Annales.AGenerer, "PDF absents du disque : relancez la recherche ou déposez le sujet.", ct);
                    return false;
                }

                blocs.Add(new TextBlockParam { Text = ConsigneFiche(sujet.Annee, epreuve) });

                var (texte, arret) = await AppelerAvecArretAsync(_options.Modele(TypeTache.Dialogue), 6000, null, blocs, "annales-fiche", ct);
                var fiche = texte.Trim();
                if (fiche.Length < 200)
                {
                    await _annales.EnregistrerFicheAsync(sujetId, null, M.Annales.AGenerer, "Fiche vide ou trop courte : relancez la génération.", ct);
                    return false;
                }

                // UNE FICHE COUPÉE N'EST PAS « À VALIDER » (#92) : réponse arrêtée avant sa fin (plafond, refus en cours
                // de route…) ou fiche visiblement inachevée. Elle reste « à écrire », avec l'erreur affichée.
                var coupure = RaisonDeCoupure(arret, fiche);
                if (coupure is not null)
                {
                    _logger.LogWarning("Annales : fiche du sujet {SujetId} coupee ({Raison}).", sujetId, coupure);
                    await _annales.EnregistrerFicheAsync(sujetId, null, M.Annales.AGenerer, $"Fiche coupée ({coupure}) : relancez la génération.", ct);
                    return false;
                }

                await _annales.EnregistrerFicheAsync(sujetId, fiche, M.Annales.AValider, null, ct);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Annales : fiche du sujet {SujetId} impossible.", sujetId);
                await _annales.EnregistrerFicheAsync(sujetId, null, M.Annales.AGenerer, "Génération en échec : " + ex.Message, ct);
                return false;
            }
        }

        /// <summary>Les fiches pas encore écrites d'une année (sans erreur), une par une. Rend le nombre écrit.</summary>
        public async Task<int> GenererFichesManquantesAsync(int annee, bool memeEnErreur, CancellationToken ct)
        {
            var aFaire = (await _annales.GetSujetsAsync(ct))
                .Where(s => s.Annee == annee && s.Statut == M.Annales.AGenerer && (memeEnErreur || s.Erreur is null))
                .Select(s => s.Id)
                .ToList();

            var ecrites = 0;
            foreach (var id in aFaire)
            {
                ct.ThrowIfCancellationRequested();
                if (await GenererFicheAsync(id, ct)) ecrites++;
            }

            return ecrites;
        }

        /// <summary>La consigne de la fiche : sujet de l'année, définition officielle de l'épreuve suivante. Public pour être testée.</summary>
        public static string ConsigneFiche(int annee, EpreuvePourAnnale? epreuve)
        {
            var definition = epreuve is null
                ? "(définition officielle indisponible : décris le sujet tel qu'il est)"
                : $"{epreuve.ExamenLibelle} {epreuve.Session} — {epreuve.Libelle} : {epreuve.Description}"
                    + (string.IsNullOrWhiteSpace(epreuve.Remarque) ? string.Empty : $" {epreuve.Remarque}");

            return $"""
                Tu prépares un professeur de soutien scolaire à écrire des exercices ORIGINAUX « type examen ».
                Ci-joint : le sujet officiel de {annee}. Ci-dessous : la définition officielle de l'épreuve que l'élève passera.

                {definition}

                Écris la FICHE DE STRUCTURE de l'épreuve, qui servira de modèle au professeur. Règles :
                - Ne recopie AUCUN énoncé, AUCUN texte ni document du sujet (ni chiffres, ni situation, ni extrait, ni
                  nom d'auteur ou d'œuvre) : décris la forme, pas le contenu. Le professeur inventera ses propres supports.
                - Si la définition officielle diffère du sujet de {annee}, c'est la définition officielle qui l'emporte :
                  signale l'écart en une ligne, en tête.
                - N'invente pas : ce que le sujet ne dit pas (barème détaillé absent, par exemple), dis-le.
                - Contenu attendu, en Markdown concis (900 mots au plus) :
                  1. Déroulé : parties, durées, points, matériel autorisé.
                  2. Pour chaque partie : le type d'exercices (nature des questions, nombre, enchaînement), les notions
                     du programme mobilisées, les verbes de consigne employés, le niveau et sa progression.
                  3. Barème : comment les points se répartissent, ce qui est exigé pour avoir tous les points.
                  4. Pièges et attendus typiques que le professeur doit reproduire dans ses exercices.
                  5. Gabarit : un squelette d'exercice type par partie, avec des emplacements [situation], [donnée], [texte
                     support], sans contenu réel.
                """;
        }

        // ------------------------------------------------------------------ validation, dépôt manuel, suppression

        /// <summary>Valide la fiche et efface du disque les PDF des années précédentes de cette épreuve.</summary>
        public async Task<bool> ValiderAsync(int sujetId, CancellationToken ct)
        {
            // Une fiche coupée ne sert jamais aux professeurs (#92) : la compléter à la main ou la réécrire d'abord.
            var sujet = await _annales.GetSujetAsync(sujetId, ct);
            if (sujet is null || M.Annales.FicheCoupee(sujet.Fiche) is not null) return false;

            var chemins = await _annales.ValiderAsync(sujetId, DateTime.UtcNow, ct);
            if (chemins is null) return false;

            foreach (var chemin in chemins) _stockage.Supprimer(chemin);
            if (chemins.Count > 0) _logger.LogInformation("Annales : sujet {SujetId} valide, {N} PDF d'annees precedentes effaces.", sujetId, chemins.Count);
            return true;
        }

        // ------------------------------------------------------------------ les actions groupées (29/11/2026)
        // Camara : « un bouton qui valide tout d'un coup, un bouton qui permet de tout refaire et un bouton qui me
        // permet de supprimer toutes les fiches d'un coup ».

        /// <summary>
        /// Valide toutes les fiches « à valider », des années les plus anciennes aux plus récentes : valider la plus
        /// récente d'une épreuve efface ses années précédentes, dans le bon ordre. Rend le nombre validé.
        /// </summary>
        public async Task<int> ValiderToutAsync(CancellationToken ct)
        {
            var aValider = (await _annales.GetSujetsAsync(ct))
                .Where(s => s.Statut == M.Annales.AValider && !string.IsNullOrWhiteSpace(s.Fiche) && M.Annales.FicheCoupee(s.Fiche) is null)
                .OrderBy(s => s.Annee).ThenBy(s => s.Id)
                .Select(s => s.Id)
                .ToList();

            var validees = 0;
            foreach (var id in aValider)
            {
                ct.ThrowIfCancellationRequested();
                if (await ValiderAsync(id, ct)) validees++;
            }

            _logger.LogInformation("Annales : {N} fiche(s) validee(s) d'un coup.", validees);
            return validees;
        }

        /// <summary>
        /// Réécrit TOUTES les fiches (≈ 0,06 $ pièce), validées comprises : chacune repasse « à valider ». Rend le
        /// nombre écrit.
        /// </summary>
        public async Task<int> RegenererToutAsync(CancellationToken ct)
        {
            var tous = (await _annales.GetSujetsAsync(ct)).OrderBy(s => s.Annee).ThenBy(s => s.Id).Select(s => s.Id).ToList();

            var ecrites = 0;
            foreach (var id in tous)
            {
                ct.ThrowIfCancellationRequested();
                if (await GenererFicheAsync(id, ct)) ecrites++;
            }

            _logger.LogInformation("Annales : {N} fiche(s) reecrite(s) sur {Total}.", ecrites, tous.Count);
            return ecrites;
        }

        /// <summary>
        /// Supprime TOUS les sujets, leurs fiches et leurs PDF (base et disque). Les campagnes restent : la recherche
        /// se relance par « Chercher les sujets ». Rend le nombre supprimé.
        /// </summary>
        public async Task<int> SupprimerToutAsync(CancellationToken ct)
        {
            var tous = (await _annales.GetSujetsAsync(ct)).Select(s => s.Id).ToList();

            var supprimes = 0;
            foreach (var id in tous)
            {
                ct.ThrowIfCancellationRequested();
                if (await SupprimerAsync(id, ct)) supprimes++;
            }

            _logger.LogInformation("Annales : {N} sujet(s) supprime(s) d'un coup.", supprimes);
            return supprimes;
        }

        public async Task<bool> SupprimerAsync(int sujetId, CancellationToken ct)
        {
            var chemins = await _annales.SupprimerAsync(sujetId, ct);
            if (chemins is null) return false;

            foreach (var chemin in chemins) _stockage.Supprimer(chemin);
            return true;
        }

        /// <summary>
        /// LE DÉPÔT MANUEL d'un sujet pour une épreuve (secours : recherche ratée, mauvais rattachement). Remplace le
        /// sujet non validé de la même épreuve et de la même année. Rend le sujet, ou null (pas un PDF, déjà validé).
        /// </summary>
        public async Task<AnnaleSujet?> DeposerAsync(string epreuveCode, int annee, IReadOnlyList<(string Nom, byte[] Octets)> fichiers, CancellationToken ct)
        {
            if (fichiers.Count == 0 || fichiers.Any(f => !EstUnPdf(f.Octets) || f.Octets.Length > M.Annales.PdfMax)) return null;
            if (!_stockage.Preparer()) throw new IOException("Disque des annales non prêt.");

            var documents = new List<AnnaleDocument>();
            foreach (var (nom, octets) in fichiers.Take(M.Annales.DocumentsMax))
            {
                var chemin = await _stockage.EcrireAsync(annee, octets, nom, ct);
                documents.Add(new AnnaleDocument { Nom = Path.GetFileName(nom), Chemin = chemin, Taille = octets.Length });
            }

            var (cree, remplaces) = await _annales.AjouterSujetAsync(new AnnaleSujet
            {
                Annee = annee,
                EpreuveCode = epreuveCode,
                Source = "dépôt manuel",
                Documents = documents,
            }, ct);

            if (cree is null)
            {
                foreach (var d in documents) _stockage.Supprimer(d.Chemin);
                return null;
            }

            foreach (var chemin in remplaces) _stockage.Supprimer(chemin);
            return cree;
        }

        // ------------------------------------------------------------------ l'appel au modèle

        /// <summary>
        /// Pourquoi une fiche écrite par le modèle est coupée, ou null. <paramref name="arret"/> = la raison d'arrêt
        /// de l'API (« end_turn » pour une réponse finie). Public pour être testée.
        /// </summary>
        public static string? RaisonDeCoupure(string? arret, string fiche)
        {
            if (!string.IsNullOrEmpty(arret) && arret != "end_turn")
                return arret switch
                {
                    "max_tokens" => "réponse arrêtée au plafond de longueur",
                    "refusal" => "réponse interrompue par le modèle",
                    _ => "réponse arrêtée avant la fin : " + arret,
                };

            return M.Annales.FicheCoupee(fiche);
        }

        private async Task<string> AppelerAsync(
            string modele, int maxTokens, string? systeme, List<ContentBlockParam> contenu, string origine, CancellationToken ct) =>
            (await AppelerAvecArretAsync(modele, maxTokens, systeme, contenu, origine, ct)).Texte;

        private async Task<(string Texte, string? Arret)> AppelerAvecArretAsync(
            string modele, int maxTokens, string? systeme, List<ContentBlockParam> contenu, string origine, CancellationToken ct)
        {
            var parametres = systeme is null
                ? new MessageCreateParams
                {
                    Model = modele,
                    MaxTokens = maxTokens,
                    Messages = new List<MessageParam> { new() { Role = Role.User, Content = contenu } },
                }
                : new MessageCreateParams
                {
                    Model = modele,
                    MaxTokens = maxTokens,
                    System = new List<TextBlockParam> { new() { Text = systeme } },
                    Messages = new List<MessageParam> { new() { Role = Role.User, Content = contenu } },
                };

            var reponse = await _client.Messages.Create(parametres, cancellationToken: ct);

            await _journal.EnregistrerAsync(
                origine, reponse.Model,
                reponse.Usage.InputTokens, reponse.Usage.OutputTokens,
                reponse.Usage.CacheReadInputTokens ?? 0,
                reponse.Usage.CacheCreationInputTokens ?? 0,
                ct: ct);

            var texte = string.Join("\n", reponse.Content
                .Where(b => b.TryPickText(out _))
                .Select(b => { b.TryPickText(out var t); return t!.Text; }));

            return (texte, reponse.StopReason?.Raw());
        }
    }
}
