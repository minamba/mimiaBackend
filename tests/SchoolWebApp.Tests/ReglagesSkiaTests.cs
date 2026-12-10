using System.Net;
using System.Text;
using Anthropic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.PiecesJointes;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;
using SkiaSharp;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// CONTRÔLE OMAR DU 10/12/2026 : le natif Skia réparé pour les examens blancs ne doit PAS réveiller les
    /// usages des séances. Réglage absent = chaque fonction rend exactement ce qu'elle rendait en prod avant
    /// (planche d'origine, null, aucune image). Les cas « actif » prouvent que c'est bien le réglage qui coupe.
    /// </summary>
    public class ReglagesSkiaTests
    {
        private const string Svg =
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 100 50\" width=\"100\" height=\"50\">"
            + "<rect x=\"10\" y=\"10\" width=\"80\" height=\"30\" fill=\"red\"/></svg>";

        private static byte[] Png()
        {
            using var bitmap = new SKBitmap(200, 100);
            bitmap.Erase(SKColors.Green);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        [Fact]
        public void Reglages_absents_tout_est_eteint()
        {
            ReglagesSkia.Charger(new ConfigurationBuilder().Build());

            Assert.False(ReglagesSkia.PlanchesSeances);
            Assert.False(ReglagesSkia.ImagesOffice);
        }

        [Fact]
        public void MarqueurPlanche_eteint_rend_la_planche_d_origine()
        {
            var planche = Png();

            var (donnees, type) = MarqueurPlanche.Marquer(planche, 0.5, 0.5);

            Assert.Same(planche, donnees);
            Assert.Equal("image/png", type);

            // Allumé, la planche est bien redessinée : c'est le réglage qui coupe.
            Assert.NotSame(planche, MarqueurPlanche.Marquer(planche, 0.5, 0.5, actif: true).Donnees);
        }

        [Fact]
        public void RasteriseurSvg_eteint_rend_null_et_laisse_passer_les_images()
        {
            var svg = Encoding.UTF8.GetBytes(Svg);

            Assert.Null(RasteriseurSvg.EnPng(svg));
            Assert.Null(RasteriseurSvg.PourLaVision(svg, "image/svg+xml"));

            // Une planche déjà en image n'a jamais eu besoin de Skia : inchangée.
            var png = Png();
            var vue = RasteriseurSvg.PourLaVision(png, "image/png");
            Assert.NotNull(vue);
            Assert.Same(png, vue.Value.Donnees);

            Assert.NotNull(RasteriseurSvg.EnPng(svg, actif: true));
        }

        [Fact]
        public void ExtracteurTexteOffice_eteint_ne_rend_aucune_image()
        {
            var word = ExtracteurImagesOfficeTests.Word();

            Assert.Empty(ExtracteurTexteOffice.Images(word, ExtracteurTexteOffice.TypeWord));
            Assert.NotEmpty(ExtracteurTexteOffice.Images(word, ExtracteurTexteOffice.TypeWord, actif: true));
        }

        private sealed class CompteAppels : HttpMessageHandler
        {
            public int Appels;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Appels++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }
        }

        private static (TranscripteurDocuments, CompteAppels) Transcripteur()
        {
            var handler = new CompteAppels();
            var client = new AnthropicClient { ApiKey = "test-sans-cle", HttpClient = new HttpClient(handler), MaxRetries = 0 };
            return (new TranscripteurDocuments(client, Options.Create(new OptionsClaude()), new Mock<IJournalClaudeRepository>().Object), handler);
        }

        [Fact]
        public async Task Word_fait_d_images_hors_examen_blanc_reste_sans_contenu_et_sans_appel()
        {
            var (transcripteur, handler) = Transcripteur();

            var texte = await transcripteur.TranscrireAsync(
                ExtracteurImagesOfficeTests.Word(), ExtracteurTexteOffice.TypeWord, "cours.docx", "test", CancellationToken.None);

            Assert.Equal(DocumentControle.MentionSansContenu, texte);
            Assert.Equal(0, handler.Appels);
        }

        [Fact]
        public async Task Word_fait_d_images_d_un_examen_blanc_lit_ses_images()
        {
            var (transcripteur, handler) = Transcripteur();

            try
            {
                await transcripteur.TranscrireAsync(
                    ExtracteurImagesOfficeTests.Word(), ExtracteurTexteOffice.TypeWord, "examen.docx", "test",
                    CancellationToken.None, imagesOffice: true);
            }
            catch (Exception)
            {
                // Le faux modèle répond 500 : seul compte le fait que les images lui soient parties.
            }

            Assert.True(handler.Appels > 0);
        }
    }
}
