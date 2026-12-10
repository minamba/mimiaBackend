using SkiaSharp;

namespace SchoolWebApp.Api.Services.PiecesJointes
{
    /// <summary>
    /// RÉDUIRE UNE PAGE SCANNÉE AVANT DE LA FAIRE LIRE (Min's, 10/12/2026, suite de l'incident OOM) : deux PDF
    /// d'examen blanc de 5 pages scannées à ~30 Mo chacune étaient abandonnés comme « trop lourds ». Le modèle
    /// n'a pas besoin de 30 Mo : il ramène de toute façon une image à ~1 568 px de côté long avant de la lire
    /// (le coût en jetons ne dépend que de cette taille). On rend un JPEG de <see cref="CoteMax"/> px au plus,
    /// qualité <see cref="QualiteJpeg"/> : ~0,3 à 2 Mo, lisible comme l'original.
    ///
    /// MÉMOIRE : un JPEG est décodé DIRECTEMENT à l'échelle réduite (1/2, 1/4, 1/8 : décodage échantillonné de
    /// libjpeg), jamais en pleine taille ; une image grise reste en 1 octet par pixel. Une image qui demanderait
    /// plus de <see cref="PixelsMax"/> pixels décodés est refusée (null) plutôt que d'étouffer le serveur.
    /// </summary>
    public static class ReducteurImages
    {
        /// <summary>Côté long de l'image envoyée (le modèle de lecture la ramène lui-même vers ~1 568 px).</summary>
        public const int CoteMax = 2000;

        public const int QualiteJpeg = 80;

        /// <summary>Au-delà, une page scannée (ou une photo) est réduite avant d'être envoyée au modèle.</summary>
        public const int OctetsLourds = 5 * 1024 * 1024;

        /// <summary>Plafond du décodage (≈ 160 Mo en couleur) : au-delà, on ne décode pas.</summary>
        public const long PixelsMax = 40_000_000;

        /// <summary>
        /// PIXELS BRUTS (10/12/2026, scans FlateDecode d'Aperçu macOS) : <paramref name="pixels"/> = lignes de
        /// <paramref name="largeur"/> pixels de <paramref name="composantes"/> octets (1 = gris, 3 = RVB), sans
        /// remplissage. Réduits par MOYENNE DE BLOCS directement vers ≤ <see cref="CoteMax"/> px : aucune image pleine
        /// taille n'est construite (≈ 12 Mo au plus en mémoire en plus des pixels lus). JPEG ou null si incohérent.
        /// </summary>
        public static byte[]? ReduirePixels(ReadOnlySpan<byte> pixels, int largeur, int hauteur, int composantes)
        {
            if (largeur <= 0 || hauteur <= 0 || composantes is not (1 or 3)) return null;
            if (pixels.Length < (long)largeur * hauteur * composantes) return null;

            try
            {
                var k = Math.Max(1, (int)Math.Ceiling((double)Math.Max(largeur, hauteur) / CoteMax));
                var l = (largeur + k - 1) / k;
                var h = (hauteur + k - 1) / k;
                var sortieComp = composantes == 1 ? 1 : 4;
                var sortie = new byte[l * h * sortieComp];
                var sommes = new int[l * composantes];
                var ligne = largeur * composantes;

                for (var yo = 0; yo < h; yo++)
                {
                    Array.Clear(sommes);
                    var y0 = yo * k;
                    var y1 = Math.Min(hauteur, y0 + k);
                    for (var y = y0; y < y1; y++)
                    {
                        var src = pixels.Slice(y * ligne, ligne);
                        for (var x = 0; x < largeur; x++)
                        {
                            var b = (x / k) * composantes;
                            var s = x * composantes;
                            for (var c = 0; c < composantes; c++) sommes[b + c] += src[s + c];
                        }
                    }

                    for (var xo = 0; xo < l; xo++)
                    {
                        var n = (y1 - y0) * (Math.Min(largeur, (xo + 1) * k) - xo * k);
                        var d = (yo * l + xo) * sortieComp;
                        for (var c = 0; c < composantes; c++) sortie[d + c] = (byte)(sommes[xo * composantes + c] / n);
                        if (sortieComp == 4) sortie[d + 3] = 255;
                    }
                }

                var info = new SKImageInfo(l, h, composantes == 1 ? SKColorType.Gray8 : SKColorType.Rgba8888, SKAlphaType.Opaque);
                using var bitmap = new SKBitmap(info);
                System.Runtime.InteropServices.Marshal.Copy(sortie, 0, bitmap.GetPixels(), sortie.Length);
                using var image = SKImage.FromBitmap(bitmap);
                using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, QualiteJpeg);
                return jpeg?.ToArray();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Le JPEG réduit, ou null si l'image ne se décode pas (format inconnu de Skia, JPEG 2000, JBIG2…).</summary>
        public static byte[]? Reduire(ReadOnlySpan<byte> donnees)
        {
            if (donnees.IsEmpty) return null;

            try
            {
                using var data = SKData.CreateCopy(donnees);
                using var codec = SKCodec.Create(data);
                if (codec is null) return null;

                var info = codec.Info;
                var cote = Math.Max(info.Width, info.Height);
                if (cote <= 0) return null;

                // Décodage échantillonné : la plus petite échelle native encore ≥ à la cible (JPEG), sinon pleine taille.
                var echelle = cote > CoteMax ? (float)CoteMax / cote : 1f;
                var taille = codec.GetScaledDimensions(echelle);
                if ((long)taille.Width * taille.Height > PixelsMax) return null;

                var couleur = info.ColorType == SKColorType.Gray8 ? SKColorType.Gray8 : SKColorType.Rgba8888;
                var cible = new SKImageInfo(taille.Width, taille.Height, couleur, SKAlphaType.Opaque);

                using var decode = new SKBitmap(cible);
                var resultat = codec.GetPixels(cible, decode.GetPixels());
                if (resultat is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) return null;

                var final = decode;
                SKBitmap? redim = null;
                var coteDecode = Math.Max(taille.Width, taille.Height);
                if (coteDecode > CoteMax)
                {
                    var r = (double)CoteMax / coteDecode;
                    var l = Math.Max(1, (int)Math.Round(taille.Width * r));
                    var h = Math.Max(1, (int)Math.Round(taille.Height * r));
                    redim = decode.Resize(
                        new SKImageInfo(l, h, couleur, SKAlphaType.Opaque),
                        new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                    if (redim is null) return null;
                    final = redim;
                }

                try
                {
                    using var image = SKImage.FromBitmap(final);
                    using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, QualiteJpeg);
                    return jpeg?.ToArray();
                }
                finally
                {
                    redim?.Dispose();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
