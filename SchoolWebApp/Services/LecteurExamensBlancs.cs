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
using UglyToad.PdfPig.Graphics.Colors;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Writer;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// EXAMENS BLANCS, ÉTAPE 2 — Camara, le 23/11/2026 : « l'élève envoie simplement tous ses documents ; le
    /// professeur extrait les notions, les organise en dossiers ». Deux gestes, en tâche de fond
    /// (<c>ExamensBlancsWorker</c>) :
    ///
    /// 1. LIRE chaque photo et chaque PDF. Le texte d'un PDF numérique (exporté de Word, téléchargé sur l'ENT) est
    ///    extrait GRATUITEMENT, page par page, par PdfPig ; seules les pages sans texte (scans, photos enregistrées
    ///    en PDF) passent par le modèle de lecture, par paquets de <see cref="PagesParPaquet"/> : un PDF de 80 pages
    ///    ne tient pas dans une seule réponse (4 000 jetons), et serait coupé. Les photos passent par le modèle.
    ///    Word, Excel et PowerPoint sont lus à l'envoi (ExamensBlancsService).
    ///
    /// 2. RANGER les documents d'une matière en dossiers, une fois tous lus et l'envoi calmé : un appel au modèle
    ///    reçoit un extrait de chaque document et la liste FERMÉE des notions du programme de la classe, et rend les
    ///    dossiers. Un code absent de la liste est ignoré (la notion reste en texte libre) ; un document peut être
    ///    dans plusieurs dossiers.
    ///
    /// AUCUN PLAFOND DE PAGES (Camara : « je pourrais perdre des clients ») : le coût se mesure dans le journal des
    /// appels, origines « transcription-examen-blanc » et « examen-blanc-dossiers ».
    /// </summary>
    public class LecteurExamensBlancs
    {
        /// <summary>Pages scannées lues ensemble : ~600 à 900 jetons rendus par page, sous les 4 000 de la réponse.</summary>
        public const int PagesParPaquet = 4;

        /// <summary>Une page « numérique » porte au moins ce texte ; en dessous, c'est un scan à lire au modèle.</summary>
        private const int TexteMinimalParPage = 40;

        /// <summary>Le texte gardé d'un document (une base de données n'est pas un manuel de 300 pages en entier).</summary>
        private const int CaracteresMax = 200_000;

        /// <summary>Ce que le rangement voit de chaque document : son début, assez pour en dire la notion.</summary>
        private const int ExtraitParDocument = 3_500;

        /// <summary>Douze dossiers au plus : un examen blanc porte sur des chapitres, pas sur l'année entière.</summary>
        private const int DossiersMax = 12;

        private readonly AnthropicClient _client;
        private readonly OptionsClaude _options;
        private readonly IJournalClaudeRepository _journal;
        private readonly TranscripteurDocuments _transcripteur;
        private readonly IStockageExamensBlancs _stockage;
        private readonly IExamenBlancRepository _examens;
        private readonly IMaitriseRepository _maitrises;
        private readonly ILogger<LecteurExamensBlancs> _logger;

        public LecteurExamensBlancs(
            AnthropicClient client,
            IOptions<OptionsClaude> options,
            IJournalClaudeRepository journal,
            TranscripteurDocuments transcripteur,
            IStockageExamensBlancs stockage,
            IExamenBlancRepository examens,
            IMaitriseRepository maitrises,
            ILogger<LecteurExamensBlancs> logger)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _journal = journal ?? throw new ArgumentNullException(nameof(journal));
            _transcripteur = transcripteur ?? throw new ArgumentNullException(nameof(transcripteur));
            _stockage = stockage ?? throw new ArgumentNullException(nameof(stockage));
            _examens = examens ?? throw new ArgumentNullException(nameof(examens));
            _maitrises = maitrises ?? throw new ArgumentNullException(nameof(maitrises));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        // ------------------------------------------------------------------------------------------ 1. lire

        /// <summary>Lit un lot de documents. Rend le nombre de documents MARQUÉS (lus ou abandonnés), pas tentés.</summary>
        public async Task<int> LireAsync(int lot, CancellationToken ct)
        {
            var aLire = await _examens.GetDocumentsALireAsync(lot, ct);
            var marques = 0;

            foreach (var document in aLire)
            {
                ct.ThrowIfCancellationRequested();

                // GROS PDF (10/12/2026, documents de 153 et 164 Mo) : lu EN FLUX depuis le disque, jamais chargé en
                // entier ; seules les pages lues passent en mémoire, une à la fois.
                var flux = document.TypeMime == ValidationPieceJointe.TypePdf ? _stockage.OuvrirLecture(document.Chemin) : null;
                if (flux is { Length: 0 }) { flux.Dispose(); flux = null; }
                var octets = flux is null ? await _stockage.LireAsync(document.Chemin, ct) : null;
                if (flux is null && octets is not { Length: > 0 })
                {
                    marques += await EchecAsync(document, null, ct) ? 1 : 0;
                    continue;
                }

                try
                {
                    using var fluxPdf = flux;
                    var typeMime = document.TypeMime;

                    // PHOTO LOURDE (10/12/2026) : réduite comme une page scannée ; indécodable, elle part telle quelle
                    // (le transcripteur refuse toujours au-delà de 20 Mo).
                    if (octets is not null && typeMime.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                        && octets.Length > ReducteurImages.OctetsLourds && ReducteurImages.Reduire(octets) is { } photo)
                    {
                        octets = photo;
                        typeMime = "image/jpeg";
                    }

                    var texte = typeMime == ValidationPieceJointe.TypePdf
                        ? await LirePdfAsync(fluxPdf ?? new MemoryStream(octets!, writable: false), document, ct)
                        : await _transcripteur.TranscrireAsync(octets!, typeMime, document.NomFichier, "transcription-examen-blanc", ct, imagesOffice: true);

                    if (string.IsNullOrWhiteSpace(texte)) texte = DocumentControle.MentionVide;
                    if (texte.Length > CaracteresMax) texte = texte[..CaracteresMax];

                    await _examens.EnregistrerLectureAsync(document.Id, texte.Trim(), ct);
                    marques++;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (DocumentTropLourdException ex)
                {
                    // Pas de 2e ni de 3e essai : le fichier ne maigrira pas (incident OOM du 10/12/2026).
                    _logger.LogWarning(
                        "Examen blanc {ExamenBlancId}, document {Id} : ABANDONNE, trop lourd pour le modele ({Octets} octets).",
                        document.ExamenBlancId, document.Id, ex.Octets);
                    await _examens.EnregistrerLectureAsync(document.Id, DocumentControle.MentionTropLourd, ct);
                    marques++;
                }
                catch (Exception ex)
                {
                    marques += await EchecAsync(document, ex, ct) ? 1 : 0;
                }
            }

            return marques;
        }

        private async Task<bool> EchecAsync(DocumentALire document, Exception? ex, CancellationToken ct)
        {
            var abandon = await _examens.SignalerEchecLectureAsync(document.Id, DocumentControle.MentionAbandon, ct);

            _logger.LogWarning(ex,
                "Examen blanc {ExamenBlancId}, document {Id} : lecture {Resultat}.",
                document.ExamenBlancId, document.Id, abandon ? "ABANDONNEE apres trois echecs" : "ratee, on reessaiera");

            return abandon;
        }

        /// <summary>
        /// Le texte d'un PDF : page par page, extrait sans modèle quand la page en porte ; les pages scannées sont lues
        /// par le modèle, par paquets de pages consécutives, puis remises à leur place.
        /// </summary>
        private async Task<string> LirePdfAsync(Stream source, DocumentALire document, CancellationToken ct)
        {
            var nom = document.NomFichier;
            using var pdf = PdfDocument.Open(source);
            var pages = new string?[pdf.NumberOfPages + 1];
            var scannees = new List<int>();
            var lourdes = new List<int>();

            for (var n = 1; n <= pdf.NumberOfPages; n++)
            {
                string texte;
                long poidsImages = 0;
                try
                {
                    var page = pdf.GetPage(n);
                    texte = page.Text ?? string.Empty;
                    if (texte.Trim().Length < TexteMinimalParPage)
                        poidsImages = page.GetImages().Sum(i => (long)i.RawMemory.Length);
                }
                catch (Exception)
                {
                    texte = string.Empty;
                }

                if (texte.Trim().Length >= TexteMinimalParPage) pages[n] = texte.Trim();
                else if (poidsImages > ReducteurImages.OctetsLourds)
                {
                    lourdes.Add(n);
                    LibererPageLourde();
                }
                else scannees.Add(n);
            }

            // PAGES SCANNÉES LOURDES (Min's, 10/12/2026, suite de l'incident OOM) : repérées dès ici par le poids de
            // leurs images, elles ne sont JAMAIS recopiées en PDF (un paquet de 4 pages de 30 Mo = 120 Mo de plus) :
            // chacune part seule, en IMAGE RÉDUITE (~2 000 px, JPEG 80, ~1 Mo), puis est libérée avant la suivante.
            var aLire = new Queue<List<int>>(Paquets(scannees).Concat(lourdes.Select(n => new List<int> { n })));
            var aReduire = lourdes.ToHashSet();
            var tropLourdes = 0;
            while (aLire.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var paquet = aLire.Dequeue();

                byte[]? extrait = null;
                var typeMime = ValidationPieceJointe.TypePdf;

                if (paquet.Count == 1 && aReduire.Contains(paquet[0])
                    && ImageReduiteDeLaPage(pdf, paquet[0], _logger, document.ExamenBlancId, document.Id) is { } reduite
                    && reduite.Length <= TranscripteurDocuments.OctetsMaxParEnvoi)
                {
                    _logger.LogInformation("Page {Page} scannee lue en image reduite ({Octets} octets).", paquet[0], reduite.Length);
                    extrait = reduite;
                    typeMime = "image/jpeg";
                }

                if (extrait is null)
                {
                    var builder = new PdfDocumentBuilder();
                    foreach (var n in paquet) builder.AddPage(pdf, n);
                    extrait = builder.Build();

                    // TROP LOURD POUR UN ENVOI (incident OOM du 10/12/2026) : le paquet repart page par page ;
                    // une page seule encore trop lourde (sans image réductible) n'est pas envoyée, elle est signalée.
                    if (extrait.Length > TranscripteurDocuments.OctetsMaxParEnvoi)
                    {
                        if (paquet.Count > 1)
                        {
                            foreach (var n in paquet) aLire.Enqueue([n]);
                            continue;
                        }

                        pages[paquet[0]] = $"(page {paquet[0]} trop lourde pour être lue)";
                        tropLourdes++;
                        continue;
                    }
                }

                var lu = await _transcripteur.TranscrireAsync(
                    extrait, typeMime, $"{nom} (pages {paquet[0]}–{paquet[^1]})",
                    "transcription-examen-blanc", ct);

                // Le paquet rendu d'un bloc : placé sur sa première page, les suivantes vides.
                pages[paquet[0]] = lu?.Trim();
                foreach (var n in paquet.Skip(1)) pages[n] ??= string.Empty;

                extrait = null;
                if (paquet.Count == 1 && aReduire.Contains(paquet[0])) LibererPageLourde();
            }

            // Rien de lisible : toutes les pages étaient scannées ET trop lourdes → abandon immédiat.
            if (tropLourdes > 0 && tropLourdes == pdf.NumberOfPages)
                throw new DocumentTropLourdException(nom, source.Length);

            _logger.LogInformation(
                "PDF d'examen blanc lu : {Pages} page(s), dont {Scannees} scannee(s) lue(s) par le modele.",
                pdf.NumberOfPages, scannees.Count + lourdes.Count);

            var sortie = new StringBuilder();
            for (var n = 1; n < pages.Length; n++)
            {
                if (string.IsNullOrWhiteSpace(pages[n])) continue;
                sortie.AppendLine($"— Page {n} —").AppendLine(pages[n]).AppendLine();
            }

            return sortie.ToString();
        }

        /// <summary>
        /// L'image d'une page scannée, réduite (voir <see cref="ReducteurImages"/>), ou null : pas d'image couvrant
        /// au moins la moitié de la page (scan découpé en bandes, page vectorielle), image indécodable, ou page à
        /// PLUSIEURS images utiles (contrôle Omar, 10/12/2026 : n'envoyer que la plus grande perdait les autres sans
        /// le dire → la page repart en PDF entier, chemin de 95c5b72).
        /// </summary>
        /// <remarks>
        /// ÉCHEC JOURNALISÉ (contrôle Omar, 10/12/2026) : une exception (mémoire, image indécodable…) n'est plus
        /// avalée en silence — sans trace, la page repartait en PDF puis finissait « trop lourde », message trompeur.
        /// Elle est écrite au journal (examen, document, page, filtre, espace couleur, type et message), puis repli
        /// comme avant (null → PDF de la page).
        /// </remarks>
        internal static byte[]? ImageReduiteDeLaPage(
            PdfDocument pdf, int numero, ILogger? journal = null, int examenBlancId = 0, int documentId = 0)
        {
            UglyToad.PdfPig.Content.IPdfImage? image = null;
            try
            {
                var page = pdf.GetPage(numero);
                var aire = page.Width * page.Height;
                var images = page.GetImages().ToList();
                image = images.MaxBy(i => i.Bounds.Width * i.Bounds.Height);
                if (image is null || aire <= 0 || image.Bounds.Width * image.Bounds.Height < aire / 2) return null;

                // UNE SEULE IMAGE UTILE : la plus grande porte au moins 90 % du poids des images de la page, et les
                // autres (logos, tampons) couvrent ensemble moins de 5 % de la page. Sinon : null → PDF de la page.
                var autres = images.Where(i => !ReferenceEquals(i, image)).ToList();
                long poidsTotal = images.Sum(i => (long)i.RawMemory.Length);
                if (image.RawMemory.Length < poidsTotal * 0.9
                    || autres.Sum(i => i.Bounds.Width * i.Bounds.Height) >= aire * 0.05) return null;

                // Un scan est souvent un JPEG brut (lu tel quel, décodé à l'échelle réduite). SCAN EN PIXELS BRUTS
                // (Aperçu macOS, documents 87/88 du 10/12/2026 : FlateDecode RVB 5712×4284, ICC) : les pixels
                // décompressés sont réduits DIRECTEMENT (≈ 73 Mo lus, ≈ 12 Mo produits), sans passer par un PNG pleine
                // taille (TryGetPng : PNG de 73 Mo + décodage RGBA de 98 Mo, plus d'1 Go de pic → page perdue).
                var reduite = ReducteurImages.Reduire(image.RawMemory.Span) ?? PixelsBrutsReduits(image);
                if (reduite is null && image.TryGetPng(out var png)) reduite = ReducteurImages.Reduire(png);
                return reduite;
            }
            catch (Exception ex)
            {
                journal?.LogWarning(ex,
                    "Examen blanc {ExamenBlancId}, document {Id}, page {Page} : reduction de l'image ECHOUEE "
                    + "(filtre {Filtre}, espace couleur {EspaceCouleur}, {Largeur}x{Hauteur}) : {TypeException} {Message}. Repli : PDF de la page.",
                    examenBlancId, documentId, numero, Filtre(image), image?.ColorSpaceDetails?.Type.ToString() ?? "?",
                    image?.WidthInSamples, image?.HeightInSamples, ex.GetType().Name, ex.Message);
                return null;
            }
        }

        private static string Filtre(UglyToad.PdfPig.Content.IPdfImage? image)
        {
            try
            {
                return image?.ImageDictionary is { } dico && dico.TryGet(NameToken.Filter, out var filtre)
                    ? filtre.ToString() ?? "?"
                    : "aucun";
            }
            catch (Exception)
            {
                return "?";
            }
        }

        /// <summary>
        /// Les pixels décompressés d'une image 8 bits en gris ou en couleur (DeviceGray/RGB, CalGray/RGB, ICC à 1 ou
        /// 3 composantes), réduits ; null pour tout le reste (CMJN, palette, masque, tableau Decode inversé…).
        /// </summary>
        private static byte[]? PixelsBrutsReduits(UglyToad.PdfPig.Content.IPdfImage image)
        {
            var details = image.ColorSpaceDetails;
            if (image.IsImageMask || image.BitsPerComponent != 8 || details is null) return null;

            var composantes = details.NumberOfColorComponents;
            var accepte = details.Type switch
            {
                ColorSpace.DeviceGray or ColorSpace.CalGray => composantes == 1,
                ColorSpace.DeviceRGB or ColorSpace.CalRGB => composantes == 3,
                ColorSpace.ICCBased => composantes is 1 or 3,
                _ => false,
            };
            if (!accepte) return null;
            if (image.Decode is { Count: > 0 } decode && decode.Where((v, i) => v != (i % 2 == 0 ? 0 : 1)).Any()) return null;

            return image.TryGetBytesAsMemory(out var pixels)
                ? ReducteurImages.ReduirePixels(pixels.Span, image.WidthInSamples, image.HeightInSamples, composantes)
                : null;
        }

        /// <summary>
        /// LIBÉRER AVANT LA PAGE SUIVANTE (Min's, 10/12/2026) : chaque accès à une page scannée lourde recopie son
        /// flux (~30 Mo) dans le tas des gros objets, que le ramasse-miettes ne vide pas de lui-même entre deux
        /// pages : mesuré à +500 Mo pour 5 pages de 30 Mo sans ce geste, contre +200 Mo avec. Seulement après une
        /// page LOURDE (rare) : quelques dizaines de millisecondes.
        /// </summary>
        private static void LibererPageLourde() => GC.Collect(2, GCCollectionMode.Forced, blocking: true);

        /// <summary>Les pages scannées, en paquets de pages CONSÉCUTIVES (au plus <see cref="PagesParPaquet"/>).</summary>
        private static IEnumerable<List<int>> Paquets(List<int> pages)
        {
            var courant = new List<int>();
            foreach (var n in pages)
            {
                if (courant.Count > 0 && (n != courant[^1] + 1 || courant.Count >= PagesParPaquet))
                {
                    yield return courant;
                    courant = [];
                }

                courant.Add(n);
            }

            if (courant.Count > 0) yield return courant;
        }

        // ---------------------------------------------------------------------------------------- 2. ranger

        /// <summary>
        /// Range les documents d'une matière en dossiers. Rend faux si l'appel n'a rien donné d'exploitable (le
        /// travailleur réessaiera, puis abandonnera : voir ExamensBlancsWorker).
        /// </summary>
        public async Task<bool> RangerAsync(MatiereANotionner matiere, CancellationToken ct)
        {
            var referentiel = matiere.NiveauScolaireId is int niveau
                ? (await _maitrises.GetNotionsDuNiveauAsync(matiere.MatiereId, niveau, ct)).ToList()
                : [];

            var lisibles = matiere.Documents
                .Where(d => !d.Texte.StartsWith(DocumentControle.PrefixeIllisible, StringComparison.Ordinal))
                .ToList();

            if (lisibles.Count == 0)
            {
                await _examens.PoserNotionsAsync(matiere.LigneId, [], DateTime.UtcNow, ct);
                return true;
            }

            var corpus = new StringBuilder();
            corpus.AppendLine($"MATIÈRE : {matiere.MatiereLibelle}");
            corpus.AppendLine();
            corpus.AppendLine("NOTIONS DU PROGRAMME DE LA CLASSE (choisis les codes uniquement là-dedans) :");
            if (referentiel.Count == 0) corpus.AppendLine("(aucune : donne des libellés libres, code null)");
            foreach (var c in referentiel) corpus.AppendLine($"- {c.Code} | {c.Domaine} | {c.Libelle}");
            corpus.AppendLine();
            corpus.AppendLine("DOCUMENTS DE L'ÉLÈVE (début de chacun) :");

            foreach (var (id, nom, texte) in lisibles)
            {
                var extrait = texte.Length > ExtraitParDocument ? texte[..ExtraitParDocument] + " […]" : texte;
                corpus.AppendLine($"## Document {id} — {nom}");
                corpus.AppendLine(extrait);
                corpus.AppendLine();
            }

            var reponse = await AppelerAsync(corpus.ToString(), ct);
            var dossiers = Analyser(reponse, referentiel, lisibles.Select(d => d.Id).ToHashSet());
            if (dossiers is null) return false;

            await _examens.PoserNotionsAsync(matiere.LigneId, dossiers, DateTime.UtcNow, ct);

            _logger.LogInformation(
                "Examen blanc : matiere {LigneId} rangee en {Dossiers} dossier(s) pour {Documents} document(s).",
                matiere.LigneId, dossiers.Count, lisibles.Count);

            return true;
        }

        private static List<NotionProposee>? Analyser(string reponse, List<CompetenceCandidate> referentiel, HashSet<int> documents)
        {
            var debut = reponse.IndexOf('{');
            var fin = reponse.LastIndexOf('}');
            if (debut < 0 || fin <= debut) return null;

            var connus = referentiel
                .Where(c => c.Code is not null)
                .GroupBy(c => c.Code!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            try
            {
                using var json = JsonDocument.Parse(reponse[debut..(fin + 1)]);
                if (!json.RootElement.TryGetProperty("dossiers", out var liste) || liste.ValueKind != JsonValueKind.Array) return null;

                var sortie = new List<NotionProposee>();
                var dejaVus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var element in liste.EnumerateArray())
                {
                    if (sortie.Count >= DossiersMax) break;

                    var code = element.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                    var libelle = element.TryGetProperty("libelle", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString()?.Trim() : null;

                    var ids = element.TryGetProperty("documents", out var d) && d.ValueKind == JsonValueKind.Array
                        ? d.EnumerateArray()
                            .Where(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out _))
                            .Select(x => x.GetInt32())
                            .Where(documents.Contains)
                            .Distinct()
                            .ToList()
                        : [];

                    // UN CODE INVENTÉ EST IGNORÉ : la notion reste, en texte libre.
                    var competence = code is not null && connus.TryGetValue(code, out var cand) ? cand : null;
                    libelle = string.IsNullOrWhiteSpace(libelle) ? competence?.Libelle : libelle;

                    if (string.IsNullOrWhiteSpace(libelle) || ids.Count == 0) continue;
                    if (!dejaVus.Add(competence?.Code ?? libelle)) continue;

                    sortie.Add(new NotionProposee(competence?.Id, libelle, ids));
                }

                return sortie;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private async Task<string> AppelerAsync(string corpus, CancellationToken ct)
        {
            // LE MÊME MODÈLE QUE LE RATTACHEMENT DES NOTIONS D'UN CONTRÔLE (PlanificateurControleService), pour le
            // même travail : rapprocher des textes d'une liste fermée de notions.
            var parametres = new MessageCreateParams
            {
                Model = _options.Modele(TypeTache.Dialogue),
                MaxTokens = 2000,
                System = new List<TextBlockParam> { new() { Text = Consigne } },
                Messages = new List<MessageParam> { new() { Role = Role.User, Content = corpus } },
                OutputConfig = new OutputConfig { Effort = Effort.Low },
            };

            var reponse = await _client.Messages.Create(parametres, cancellationToken: ct);

            await _journal.EnregistrerAsync(
                "examen-blanc-dossiers", reponse.Model,
                reponse.Usage.InputTokens, reponse.Usage.OutputTokens,
                reponse.Usage.CacheReadInputTokens ?? 0,
                reponse.Usage.CacheCreationInputTokens ?? 0,
                ct: ct);

            return string.Join("\n", reponse.Content
                .Where(b => b.TryPickText(out _))
                .Select(b => { b.TryPickText(out var t); return t!.Text; }));
        }

        private const string Consigne = """
            Tu es le professeur de cette matière. Un élève prépare un examen blanc et t'a envoyé TOUS ses cours.
            Range ses documents en DOSSIERS : un dossier par notion qu'ils travaillent.

            Règles :
            - Une notion = une compétence du programme, prise dans la liste fournie quand elle y est (son code).
              Si un document travaille une notion absente de la liste, mets "code": null et un libellé court.
            - N'invente AUCUN code : un code absent de la liste sera ignoré.
            - Le libellé est pour l'élève : court et clair (« Le théorème de Thalès », « Les fractions »), 60
              caractères au plus.
            - Un document peut aller dans plusieurs dossiers s'il travaille plusieurs notions.
            - Un document qui ne travaille aucune notion de la matière (brouillon, page blanche) ne va nulle part.
            - 12 dossiers au plus. Regroupe plutôt que d'émietter : un examen blanc porte sur quelques chapitres.
            - Les dossiers dans l'ordre du cours, du plus simple au plus avancé.

            Réponds UNIQUEMENT par ce JSON, sans rien autour :
            {"dossiers": [{"code": "MATH_3E_THALES", "libelle": "Le théorème de Thalès", "documents": [12, 15]}]}
            """;
    }
}
