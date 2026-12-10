using System.Net;
using System.Text;
using Anthropic;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.PiecesJointes;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SUITE DE L'INCIDENT OOM DU 10/12/2026 (Min's : « découper ET réduire ») : une page scannée lourde
    /// (~30 Mo) n'est plus abandonnée, elle est envoyée au modèle en image réduite (~2 000 px, JPEG 80).
    /// Pages synthétiques : bruit coloré en JPEG qualité 100 (incompressible, comme un scan couleur haute définition).
    /// </summary>
    public class ExamensBlancsPagesScanneesReduitesTests
    {
        /// <summary>Faux modèle : garde la taille et le type de chaque envoi, rend une transcription.</summary>
        private sealed class FauxModele : HttpMessageHandler
        {
            public readonly List<(long Octets, bool Image, bool Pdf)> Envois = [];

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                var corps = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct);
                Envois.Add((corps.Length, corps.Contains("\"image/jpeg\""), corps.Contains("\"application/pdf\"")));

                const string json = """
                    {"id":"msg_test","type":"message","role":"assistant","model":"claude-haiku-4-5",
                     "content":[{"type":"text","text":"EXERCICE 1 : calculer 3 + 4."}],
                     "stop_reason":"end_turn","stop_sequence":null,
                     "usage":{"input_tokens":1650,"output_tokens":12}}
                    """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json"),
                };
            }
        }

        /// <summary>Un JPEG de bruit coloré, qualité 100 : ~3 octets par pixel, comme un scan lourd.</summary>
        private static byte[] JpegLourd(int largeur, int hauteur, int graine = 1)
        {
            var aleatoire = new Random(graine);
            using var bitmap = new SKBitmap(new SKImageInfo(largeur, hauteur, SKColorType.Rgba8888, SKAlphaType.Opaque));
            var pixels = new byte[largeur * hauteur * 4];
            aleatoire.NextBytes(pixels);
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 100);
            return data.ToArray();
        }

        private static byte[] PdfDePagesScannees(params byte[][] jpegs)
        {
            var builder = new PdfDocumentBuilder();
            foreach (var jpeg in jpegs)
            {
                var page = builder.AddPage(595, 842); // A4
                page.AddJpeg(jpeg, new PdfRectangle(0, 0, 595, 842));
            }

            return builder.Build();
        }

        private static (LecteurExamensBlancs, FauxModele, Mock<IExamenBlancRepository>) Lecteur(
            DocumentALire document, byte[] octets, IStockageExamensBlancs? stockageImpose = null)
        {
            var modele = new FauxModele();
            var client = new AnthropicClient { ApiKey = "test-sans-cle", HttpClient = new HttpClient(modele), MaxRetries = 0 };
            var options = Options.Create(new OptionsClaude());
            var journal = new Mock<IJournalClaudeRepository>().Object;
            var transcripteur = new TranscripteurDocuments(client, options, journal);

            var examens = new Mock<IExamenBlancRepository>();
            examens.Setup(e => e.GetDocumentsALireAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DocumentALire> { document });
            var stockage = new Mock<IStockageExamensBlancs>();
            stockage.Setup(s => s.LireAsync(document.Chemin, It.IsAny<CancellationToken>())).ReturnsAsync(octets);

            var lecteur = new LecteurExamensBlancs(
                client, options, journal, transcripteur, stockageImpose ?? stockage.Object, examens.Object,
                new Mock<IMaitriseRepository>().Object, NullLogger<LecteurExamensBlancs>.Instance);

            return (lecteur, modele, examens);
        }

        [Fact]
        public void Reduire_rend_un_jpeg_de_2000_px_au_plus_et_leger()
        {
            var lourd = JpegLourd(4000, 5600);
            Assert.True(lourd.Length > ReducteurImages.OctetsLourds, $"page synthétique trop légère : {lourd.Length}");

            var reduite = ReducteurImages.Reduire(lourd);

            Assert.NotNull(reduite);
            using var codec = SKCodec.Create(new MemoryStream(reduite!));
            Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
            Assert.Equal(ReducteurImages.CoteMax, Math.Max(codec.Info.Width, codec.Info.Height));
            Assert.InRange(codec.Info.Width / (double)codec.Info.Height, 4000 / 5600.0 - 0.01, 4000 / 5600.0 + 0.01);
            Assert.True(reduite!.Length < 4 * 1024 * 1024, $"réduite : {reduite.Length} octets");
        }

        [Fact]
        public void Reduire_rend_null_sur_des_octets_qui_ne_sont_pas_une_image()
        {
            Assert.Null(ReducteurImages.Reduire(new byte[1000]));
            Assert.Null(ReducteurImages.Reduire(ReadOnlySpan<byte>.Empty));
        }

        [Fact]
        public void Petite_image_garde_sa_taille()
        {
            var petite = JpegLourd(800, 600);
            var reduite = ReducteurImages.Reduire(petite);
            using var codec = SKCodec.Create(new MemoryStream(reduite!));
            Assert.Equal(800, codec.Info.Width);
            Assert.Equal(600, codec.Info.Height);
        }

        /// <summary>Le cas des documents 87/88 : des pages scannées de PLUS de 20 Mo chacune sont LUES, en images réduites.</summary>
        [Fact]
        public async Task Pdf_de_pages_scannees_de_plus_de_20_Mo_lu_page_par_page_en_images_reduites()
        {
            var page = JpegLourd(5200, 7300);
            Assert.True(page.Length > TranscripteurDocuments.OctetsMaxParEnvoi, $"page synthétique : {page.Length} octets");
            var pdf = PdfDePagesScannees(page, page);

            var document = new DocumentALire(87, 1, 11, "11/87.pdf", ValidationPieceJointe.TypePdf, "scan.pdf");
            var (lecteur, modele, examens) = Lecteur(document, pdf);

            var marques = await lecteur.LireAsync(5, CancellationToken.None);

            Assert.Equal(1, marques);
            Assert.Equal(2, modele.Envois.Count);
            Assert.All(modele.Envois, e =>
            {
                Assert.True(e.Image);
                Assert.False(e.Pdf);
                Assert.True(e.Octets < 6 * 1024 * 1024, $"envoi de {e.Octets} caractères");
            });
            examens.Verify(e => e.EnregistrerLectureAsync(87,
                It.Is<string>(t => t.Contains("— Page 1 —") && t.Contains("— Page 2 —") && t.Contains("EXERCICE 1") && !t.Contains("trop lourde")),
                It.IsAny<CancellationToken>()), Times.Once);
            examens.Verify(e => e.SignalerEchecLectureAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        /// <summary>Non-régression : des pages scannées LÉGÈRES partent toujours en un seul paquet PDF (rien ne change).</summary>
        [Fact]
        public async Task Pages_scannees_legeres_toujours_en_un_paquet_pdf()
        {
            var page = JpegLourd(600, 850);
            var pdf = PdfDePagesScannees(page, page, page);

            var document = new DocumentALire(90, 1, 11, "11/90.pdf", ValidationPieceJointe.TypePdf, "scan.pdf");
            var (lecteur, modele, _) = Lecteur(document, pdf);

            await lecteur.LireAsync(5, CancellationToken.None);

            var envoi = Assert.Single(modele.Envois);
            Assert.True(envoi.Pdf);
            Assert.False(envoi.Image);
        }

        [Fact]
        public async Task Photo_lourde_reduite_avant_lecture()
        {
            var photo = JpegLourd(4000, 3000);
            Assert.True(photo.Length > ReducteurImages.OctetsLourds);

            var document = new DocumentALire(91, 1, 11, "11/91.jpg", "image/jpeg", "photo.jpg");
            var (lecteur, modele, examens) = Lecteur(document, photo);

            await lecteur.LireAsync(5, CancellationToken.None);

            var envoi = Assert.Single(modele.Envois);
            Assert.True(envoi.Image);
            Assert.True(envoi.Octets < 6 * 1024 * 1024, $"envoi de {envoi.Octets} caractères");
            examens.Verify(e => e.EnregistrerLectureAsync(91, It.Is<string>(t => t.Contains("EXERCICE 1")), It.IsAny<CancellationToken>()), Times.Once);
        }

        /// <summary>Page lourde sans image réductible (pas une image couvrant la page) : comportement de 95c5b72 inchangé.</summary>
        [Fact]
        public void Page_sans_image_couvrante_pas_de_reduction()
        {
            var petite = JpegLourd(200, 200);
            var builder = new PdfDocumentBuilder();
            var p = builder.AddPage(595, 842);
            p.AddJpeg(petite, new PdfRectangle(0, 0, 100, 100)); // 2 % de la page
            using var pdf = PdfDocument.Open(builder.Build());

            Assert.Null(LecteurExamensBlancs.ImageReduiteDeLaPage(pdf, 1));
        }

        /// <summary>Journal de test : garde chaque message écrit, avec son exception.</summary>
        private sealed class JournalCapture : ILogger
        {
            public readonly List<(LogLevel Niveau, string Message, Exception? Exception)> Lignes = [];
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => Lignes.Add((logLevel, formatter(state, exception), exception));
        }

        /// <summary>
        /// CONTRÔLE OMAR (10/12/2026) : un échec de la réduction n'est plus avalé en silence. Échec forcé (page
        /// inexistante → exception) : null comme avant (repli PDF), ET un avertissement avec examen, document, page,
        /// type et message de l'exception.
        /// </summary>
        [Fact]
        public void Echec_de_reduction_journalise_puis_repli()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(595, 842).AddJpeg(JpegLourd(200, 200), new PdfRectangle(0, 0, 595, 842));
            using var pdf = PdfDocument.Open(builder.Build());
            var journal = new JournalCapture();

            Assert.Null(LecteurExamensBlancs.ImageReduiteDeLaPage(pdf, 2, journal, examenBlancId: 11, documentId: 87));

            var ligne = Assert.Single(journal.Lignes);
            Assert.Equal(LogLevel.Warning, ligne.Niveau);
            Assert.NotNull(ligne.Exception);
            Assert.Contains("Examen blanc 11, document 87, page 2", ligne.Message);
            Assert.Contains("ECHOUEE", ligne.Message);
            Assert.Contains(ligne.Exception!.GetType().Name, ligne.Message);
            Assert.Contains(ligne.Exception.Message, ligne.Message);
        }

        /// <summary>Réduction réussie : aucun avertissement.</summary>
        [Fact]
        public void Reduction_reussie_sans_avertissement()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(595, 842).AddJpeg(JpegLourd(2400, 3000), new PdfRectangle(0, 0, 595, 842));
            using var pdf = PdfDocument.Open(builder.Build());
            var journal = new JournalCapture();

            Assert.NotNull(LecteurExamensBlancs.ImageReduiteDeLaPage(pdf, 1, journal, 11, 87));
            Assert.Empty(journal.Lignes);
        }

        /// <summary>
        /// CONTRÔLE OMAR (10/12/2026) : page lourde à DEUX photos de copie (≈ 4 Mo sur 60 % + ≈ 3 Mo sur 35 %).
        /// Pas de raccourci « plus grande image » (la 2e serait perdue) : la page part en PDF entier.
        /// </summary>
        [Fact]
        public async Task Page_lourde_a_deux_images_envoyee_en_pdf_sans_perte()
        {
            var grande = JpegLourd(1750, 1700, graine: 2);
            var seconde = JpegLourd(1500, 1450, graine: 3);
            Assert.True(grande.Length + seconde.Length > ReducteurImages.OctetsLourds, $"total : {grande.Length + seconde.Length}");

            var builder = new PdfDocumentBuilder();
            var p = builder.AddPage(595, 842);
            p.AddJpeg(grande, new PdfRectangle(0, 842 - 505, 595, 842));  // 60 % de la page
            p.AddJpeg(seconde, new PdfRectangle(0, 0, 595, 295));         // 35 % de la page
            var octets = builder.Build();

            using (var pdf = PdfDocument.Open(octets))
                Assert.Null(LecteurExamensBlancs.ImageReduiteDeLaPage(pdf, 1));

            var document = new DocumentALire(92, 1, 11, "11/92.pdf", ValidationPieceJointe.TypePdf, "scan.pdf");
            var (lecteur, modele, examens) = Lecteur(document, octets);

            await lecteur.LireAsync(5, CancellationToken.None);

            var envoi = Assert.Single(modele.Envois);
            Assert.True(envoi.Pdf);
            Assert.False(envoi.Image);
            Assert.True(envoi.Octets > (grande.Length + seconde.Length) * 4L / 3, $"PDF envoyé incomplet : {envoi.Octets} caractères");
            examens.Verify(e => e.EnregistrerLectureAsync(92, It.Is<string>(t => t.Contains("EXERCICE 1") && !t.Contains("trop lourde")), It.IsAny<CancellationToken>()), Times.Once);
        }

        /// <summary>Contre-épreuve : un grand scan + un petit logo (léger, &lt; 5 % de la page) reste lu en image réduite.</summary>
        [Fact]
        public async Task Page_lourde_scan_plus_petit_logo_toujours_en_image_reduite()
        {
            var scan = JpegLourd(2600, 3600, graine: 4);
            var logo = JpegLourd(60, 60, graine: 5);
            Assert.True(scan.Length > ReducteurImages.OctetsLourds);

            var builder = new PdfDocumentBuilder();
            var p = builder.AddPage(595, 842);
            p.AddJpeg(scan, new PdfRectangle(0, 0, 595, 842));
            p.AddJpeg(logo, new PdfRectangle(10, 800, 40, 830)); // ~0,2 % de la page
            var octets = builder.Build();

            var document = new DocumentALire(93, 1, 11, "11/93.pdf", ValidationPieceJointe.TypePdf, "scan.pdf");
            var (lecteur, modele, _) = Lecteur(document, octets);

            await lecteur.LireAsync(5, CancellationToken.None);

            var envoi = Assert.Single(modele.Envois);
            Assert.True(envoi.Image);
            Assert.False(envoi.Pdf);
        }

        // ------------------------------------------------------------------ scans en PIXELS BRUTS (Aperçu macOS)

        /// <summary>
        /// Un PDF comme les documents 87/88 (153 et 164 Mo, Aperçu macOS) : chaque page = UNE image FlateDecode
        /// (pixels bruts compressés, PAS un JPEG), 8 bits, espace ICCBased à 3 composantes. Bruit = incompressible.
        /// </summary>
        private static byte[] PdfDeScansFlate(int largeur, int hauteur, int pages, int amplitude = 256)
        {
            using var o = new MemoryStream();
            var offsets = new List<long>();
            void Ecrire(string s) => o.Write(Encoding.ASCII.GetBytes(s));
            void Objet(int n, Action corps)
            {
                while (offsets.Count < n) offsets.Add(0);
                offsets[n - 1] = o.Position;
                Ecrire($"{n} 0 obj\n");
                corps();
                Ecrire("\nendobj\n");
            }

            var icc = 3 + pages * 3;
            Ecrire("%PDF-1.4\n");
            Objet(1, () => Ecrire("<< /Type /Catalog /Pages 2 0 R >>"));
            Objet(2, () => Ecrire($"<< /Type /Pages /Count {pages} /Kids [{string.Join(" ", Enumerable.Range(0, pages).Select(i => $"{3 + i * 3} 0 R"))}] >>"));
            var aleatoire = new Random(3);
            var ligne = new byte[largeur * 3];
            for (var p = 0; p < pages; p++)
            {
                int np = 3 + p * 3, nc = np + 1, ni = np + 2;
                Objet(np, () => Ecrire($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /Im0 {ni} 0 R >> >> /Contents {nc} 0 R >>"));
                const string contenu = "q 595 0 0 842 0 0 cm /Im0 Do Q";
                Objet(nc, () => Ecrire($"<< /Length {contenu.Length} >>\nstream\n{contenu}\nendstream"));
                var image = new MemoryStream();
                using (var z = new System.IO.Compression.ZLibStream(image, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
                    for (var y = 0; y < hauteur; y++)
                    {
                        for (var x = 0; x < ligne.Length; x++) ligne[x] = (byte)(256 - amplitude + aleatoire.Next(amplitude));
                        z.Write(ligne);
                    }
                Objet(ni, () =>
                {
                    Ecrire($"<< /Type /XObject /Subtype /Image /Width {largeur} /Height {hauteur} /ColorSpace {icc + 1} 0 R /Interpolate true /BitsPerComponent 8 /Filter /FlateDecode /Length {image.Length} >>\nstream\n");
                    image.Position = 0;
                    image.CopyTo(o);
                    Ecrire("\nendstream");
                });
            }
            Objet(icc, () => Ecrire("<< /N 3 /Alternate /DeviceRGB /Length 4 >>\nstream\nABCD\nendstream"));
            Objet(icc + 1, () => Ecrire($"[ /ICCBased {icc} 0 R ]"));
            var xref = o.Position;
            Ecrire($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
            foreach (var x in offsets) Ecrire($"{x:D10} 00000 n \n");
            Ecrire($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            return o.ToArray();
        }

        [Fact]
        public void ReduirePixels_rvb_et_gris_vers_2000_px_au_plus()
        {
            var rvb = new byte[4500 * 3000 * 3];
            new Random(1).NextBytes(rvb);
            var reduite = ReducteurImages.ReduirePixels(rvb, 4500, 3000, 3);
            using (var codec = SKCodec.Create(new MemoryStream(reduite!)))
            {
                Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
                Assert.Equal(1500, codec.Info.Width); // 4500 / 3 : moyenne de blocs 3×3
                Assert.Equal(1000, codec.Info.Height);
            }

            var gris = ReducteurImages.ReduirePixels(new byte[2500 * 1000], 2500, 1000, 1);
            using (var codec = SKCodec.Create(new MemoryStream(gris!)))
            {
                Assert.True(Math.Max(codec.Info.Width, codec.Info.Height) <= ReducteurImages.CoteMax);
            }

            Assert.Null(ReducteurImages.ReduirePixels(new byte[10], 100, 100, 3)); // trop court
            Assert.Null(ReducteurImages.ReduirePixels(new byte[100 * 100 * 4], 100, 100, 4)); // CMJN : non
        }

        /// <summary>
        /// BUG APRÈS MEP 10g (documents 87/88) : des pages scannées FlateDecode de plus de 20 Mo, lues EN FLUX depuis le
        /// disque (jamais chargées en entier), partent toutes en image réduite : 0 « trop lourde », 0 abandon.
        /// </summary>
        [Fact]
        public async Task Gros_pdf_de_scans_flate_lu_en_flux_toutes_pages_en_image_reduite()
        {
            var pdf = PdfDeScansFlate(3200, 2400, pages: 2); // ~22 Mo de pixels incompressibles par page
            var document = new DocumentALire(88, 1, 11, "11/88.pdf", ValidationPieceJointe.TypePdf, "scan.pdf");
            using (var pdfDoc = PdfDocument.Open(pdf))
                Assert.All(pdfDoc.GetPages(), p => Assert.True(p.GetImages().Single().RawMemory.Length > TranscripteurDocuments.OctetsMaxParEnvoi));

            // Le stockage sait ouvrir le fichier en flux : LireAsync (tout en mémoire) ne doit PAS servir.
            var stockage = new Mock<IStockageExamensBlancs>();
            stockage.Setup(s => s.OuvrirLecture(document.Chemin)).Returns(() => new MemoryStream(pdf, writable: false));
            var (lecteur, modele, examens) = Lecteur(document, [], stockage.Object);

            var marques = await lecteur.LireAsync(5, CancellationToken.None);

            Assert.Equal(1, marques);
            Assert.Equal(2, modele.Envois.Count);
            Assert.All(modele.Envois, e => { Assert.True(e.Image); Assert.False(e.Pdf); });
            stockage.Verify(s => s.LireAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            examens.Verify(e => e.EnregistrerLectureAsync(88,
                It.Is<string>(t => t.Contains("— Page 2 —") && !t.Contains("trop lourd") && !t.Contains("illisible")),
                It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
