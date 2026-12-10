using System.Net;
using Anthropic;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.PiecesJointes;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// INCIDENT OOM DU 10/12/2026 : deux PDF d'examen blanc de 153 et 164 Mo étaient recodés en base64/JSON
    /// à chaque essai (API à 4,3 Go, serveur étouffé, en boucle à chaque redémarrage). Un document plus lourd
    /// que <see cref="TranscripteurDocuments.OctetsMaxParEnvoi"/> n'est plus jamais envoyé au modèle, et il
    /// est abandonné dès le premier essai.
    /// </summary>
    public class ExamensBlancsDocumentTropLourdTests
    {
        private sealed class AucunAppel : HttpMessageHandler
        {
            public int Appels;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Appels++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }
        }

        private static (TranscripteurDocuments, AucunAppel, AnthropicClient, IOptions<OptionsClaude>) Transcripteur()
        {
            var handler = new AucunAppel();
            var client = new AnthropicClient { ApiKey = "test-sans-cle", HttpClient = new HttpClient(handler), MaxRetries = 0 };
            var options = Options.Create(new OptionsClaude());
            return (new TranscripteurDocuments(client, options, new Mock<IJournalClaudeRepository>().Object), handler, client, options);
        }

        [Theory]
        [InlineData("application/pdf")]
        [InlineData("image/jpeg")]
        public async Task Document_trop_lourd_refuse_sans_appel_au_modele(string typeMime)
        {
            var (transcripteur, handler, _, _) = Transcripteur();
            var octets = new byte[TranscripteurDocuments.OctetsMaxParEnvoi + 1];

            var ex = await Assert.ThrowsAsync<DocumentTropLourdException>(
                () => transcripteur.TranscrireAsync(octets, typeMime, "scan.pdf", "test", CancellationToken.None));

            Assert.Equal(octets.Length, ex.Octets);
            Assert.Equal(0, handler.Appels);
        }

        [Fact]
        public async Task Examen_blanc_document_trop_lourd_abandonne_des_le_premier_essai()
        {
            var (transcripteur, handler, client, options) = Transcripteur();
            var document = new DocumentALire(87, 1, 11, "11/87.jpg", "image/jpeg", "scan.jpg");

            var examens = new Mock<IExamenBlancRepository>();
            examens.Setup(e => e.GetDocumentsALireAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DocumentALire> { document });
            var stockage = new Mock<IStockageExamensBlancs>();
            stockage.Setup(s => s.LireAsync(document.Chemin, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new byte[TranscripteurDocuments.OctetsMaxParEnvoi + 1]);

            var lecteur = new LecteurExamensBlancs(
                client, options, new Mock<IJournalClaudeRepository>().Object, transcripteur,
                stockage.Object, examens.Object, new Mock<IMaitriseRepository>().Object,
                NullLogger<LecteurExamensBlancs>.Instance);

            var marques = await lecteur.LireAsync(5, CancellationToken.None);

            Assert.Equal(1, marques);
            Assert.Equal(0, handler.Appels);
            examens.Verify(e => e.EnregistrerLectureAsync(87, DocumentControle.MentionTropLourd, It.IsAny<CancellationToken>()), Times.Once);
            examens.Verify(e => e.SignalerEchecLectureAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.StartsWith(DocumentControle.PrefixeIllisible, DocumentControle.MentionTropLourd);
        }
    }
}
