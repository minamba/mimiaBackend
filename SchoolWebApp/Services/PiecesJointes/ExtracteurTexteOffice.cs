using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using SkiaSharp;

namespace SchoolWebApp.Api.Services.PiecesJointes
{
    /// <summary>
    /// LE TEXTE D'UN DOCUMENT WORD, EXCEL OU POWERPOINT, SANS MODÈLE — Camara, le 04/11/2026 :
    /// le cours d'un contrôle « peut être une image, un PDF, Word, Excel, PowerPoint ». Les
    /// formats récents (.docx, .xlsx, .pptx) sont des archives ZIP de XML : on en sort le texte
    /// ici, en quelques millisecondes, et c'est cette extraction qui tient lieu de transcription
    /// pour le professeur. Rien ne part chez un fournisseur pour ces fichiers.
    ///
    /// LES ANCIENS FORMATS (.doc, .xls, .ppt) SONT REFUSÉS : fichiers binaires fermés, qu'il
    /// faudrait une bibliothèque entière pour lire. L'élève les enregistre « au format récent ».
    /// </summary>
    public static class ExtracteurTexteOffice
    {
        public const string TypeWord = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        public const string TypeExcel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        public const string TypePowerPoint = "application/vnd.openxmlformats-officedocument.presentationml.presentation";

        /// <summary>Dix mégaoctets : un cours avec ses images, pas un manuel.</summary>
        public const int TailleMax = 10 * 1024 * 1024;

        /// <summary>
        /// Au-delà, le texte est coupé : il part dans le contexte de chaque séance de
        /// préparation, et un cours de contrôle n'a pas cinquante pages.
        /// </summary>
        public const int CaracteresMax = 40_000;

        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace V = "urn:schemas-microsoft-com:vml";
        private static readonly XNamespace Rels = "http://schemas.openxmlformats.org/package/2006/relationships";

        // ------------------------------------------------------------------ les cours faits d'images (28/11/2026)
        //
        // « CH1 - L'homme dans l'univers.docx » : un paragraphe, aucun caractère de texte, cinq photos du cahier
        // collées dans Word. L'extraction rendait un texte vide, et le professeur n'avait rien. Un Word ou un
        // PowerPoint qui n'a presque pas de texte mais des images est donc lu IMAGE PAR IMAGE, comme des photos
        // (TranscripteurDocuments). Un document qui a du texte reste lu sans modèle, gratuitement, comme avant.

        /// <summary>Sous ce nombre de caractères, le texte ne suffit pas : on lit les images.</summary>
        public const int TexteMinimal = 300;

        /// <summary>Au plus vingt images lues par document (≈ 0,007 $ l'image avec Haiku 4.5).</summary>
        public const int ImagesMax = 20;

        /// <summary>Le côté le plus long envoyé au modèle : au-delà, il réduit l'image lui-même.</summary>
        private const int CoteMax = 1568;

        /// <summary>Sous ce côté, c'est une puce, une icône, un logo : rien à transcrire.</summary>
        private const int CoteMin = 80;

        /// <summary>Une image plus lourde est réencodée, même si ses dimensions conviennent (limite de 5 Mo).</summary>
        private const int OctetsMaxTelQuel = 3_500_000;

        /// <summary>Une image prête pour le modèle : JPEG, PNG, GIF ou WebP.</summary>
        public sealed record ImageOffice(byte[] Octets, string TypeMime);

        /// <summary>Vrai si ce texte porte le cours à lui seul (assez long pour ne pas lire les images).</summary>
        public static bool TexteSuffisant(string? texte) => (texte?.Trim().Length ?? 0) >= TexteMinimal;

        /// <summary>
        /// Vrai si le document est à LIRE EN IMAGES : trop peu de texte, et au moins une image dans son corps.
        /// Sert au dépôt, qui laisse alors la transcription vide pour que la lecture de fond s'en charge.
        /// </summary>
        public static bool ALireEnImages(byte[] octets, string typeMime, string? texte)
        {
            if (TexteSuffisant(texte)) return false;

            try
            {
                using var archive = new ZipArchive(new MemoryStream(octets, writable: false), ZipArchiveMode.Read);
                return EntreesImages(archive, typeMime).Any();
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }

        /// <summary>
        /// Les images du document, dans l'ordre où elles apparaissent (paragraphes de Word, diapositives de
        /// PowerPoint), prêtes pour le modèle : réduites à <see cref="CoteMax"/> au plus long, les icônes écartées,
        /// les formats que le modèle ne lit pas (EMF, WMF, TIFF…) écartés s'ils ne se décodent pas. Au plus
        /// <paramref name="max"/>. Excel n'en rend aucune.
        /// </summary>
        /// <remarks>
        /// <paramref name="actif"/> absent = <see cref="ReglagesSkia.ImagesOffice"/>. Éteint : aucune image, sans
        /// appeler Skia (la prod d'avant le 10/12, où chaque décodage échouait). Les examens blancs passent true.
        /// </remarks>
        public static List<ImageOffice> Images(byte[] octets, string typeMime, int max = ImagesMax, bool? actif = null)
        {
            var sortie = new List<ImageOffice>();
            if (!(actif ?? ReglagesSkia.ImagesOffice)) return sortie;

            using var archive = new ZipArchive(new MemoryStream(octets, writable: false), ZipArchiveMode.Read);

            foreach (var nom in EntreesImages(archive, typeMime))
            {
                if (sortie.Count >= max) break;

                var entree = archive.GetEntry(nom);
                if (entree is null || entree.Length is <= 0 or > TailleMax) continue;

                byte[] brut;
                using (var flux = entree.Open())
                using (var memoire = new MemoryStream())
                {
                    flux.CopyTo(memoire);
                    brut = memoire.ToArray();
                }

                var image = Preparer(brut);
                if (image is not null) sortie.Add(image);
            }

            return sortie;
        }

        /// <summary>Les entrées d'images référencées par le corps du document, dans l'ordre, sans doublon.</summary>
        private static IEnumerable<string> EntreesImages(ZipArchive archive, string typeMime)
        {
            var parties = typeMime switch
            {
                TypeWord => new List<string> { "word/document.xml" },
                TypePowerPoint => Diapositives(archive),
                _ => new List<string>(),
            };

            var vues = new HashSet<string>(StringComparer.Ordinal);

            foreach (var partie in parties)
            {
                var xml = Lire(archive, partie);
                if (xml is null) continue;

                var dossier = partie[..(partie.LastIndexOf('/') + 1)];
                var relations = Relations(archive, dossier + "_rels/" + partie[dossier.Length..] + ".rels", dossier);

                foreach (var noeud in xml.Descendants())
                {
                    // <a:blip r:embed="rId5"/> (images modernes) ; <v:imagedata r:id="rId5"/> (anciennes formes,
                    // et la version de secours d'un <mc:AlternateContent> : même image, écartée par le doublon).
                    var id = noeud.Name == A + "blip" ? (string?)noeud.Attribute(R + "embed")
                        : noeud.Name == V + "imagedata" ? (string?)noeud.Attribute(R + "id")
                        : null;

                    if (id is null || !relations.TryGetValue(id, out var cible)) continue;
                    if (archive.GetEntry(cible) is null || !vues.Add(cible)) continue;

                    yield return cible;
                }
            }
        }

        /// <summary>Les relations d'une partie : identifiant → entrée de l'archive (les liens externes exclus).</summary>
        private static Dictionary<string, string> Relations(ZipArchive archive, string fichierRels, string dossier)
        {
            var sortie = new Dictionary<string, string>(StringComparer.Ordinal);
            var xml = Lire(archive, fichierRels);
            if (xml is null) return sortie;

            foreach (var relation in xml.Descendants(Rels + "Relationship"))
            {
                if (string.Equals((string?)relation.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;

                var id = (string?)relation.Attribute("Id");
                var cible = (string?)relation.Attribute("Target");
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(cible)) continue;

                sortie[id] = Resoudre(dossier, cible);
            }

            return sortie;
        }

        /// <summary>« ../media/image1.png » vu de « ppt/slides/ » → « ppt/media/image1.png » ; « /word/x » → « word/x ».</summary>
        internal static string Resoudre(string dossier, string cible)
        {
            var morceaux = new List<string>();
            var chemin = cible.StartsWith('/') ? cible[1..] : dossier + cible;

            foreach (var morceau in chemin.Split('/'))
            {
                if (morceau.Length == 0 || morceau == ".") continue;
                if (morceau == "..")
                {
                    if (morceaux.Count > 0) morceaux.RemoveAt(morceaux.Count - 1);
                    continue;
                }

                morceaux.Add(morceau);
            }

            return string.Join('/', morceaux);
        }

        /// <summary>
        /// L'image prête à partir, ou null : indécodable (EMF, WMF…) ou trop petite pour porter du texte. Gardée
        /// telle quelle si le modèle la lit déjà et qu'elle est raisonnable ; sinon réduite et réencodée en JPEG,
        /// SUR FOND BLANC — une encre noire sur fond transparent deviendrait noire sur noire.
        /// </summary>
        private static ImageOffice? Preparer(byte[] brut)
        {
            SKBitmap? bitmap;
            try
            {
                bitmap = SKBitmap.Decode(brut);
            }
            catch (Exception)
            {
                return null;
            }

            if (bitmap is null) return null;

            using (bitmap)
            {
                if (bitmap.Width < CoteMin || bitmap.Height < CoteMin) return null;

                var cote = Math.Max(bitmap.Width, bitmap.Height);
                var type = TypeImage(brut);
                if (type is not null && cote <= CoteMax && brut.Length <= OctetsMaxTelQuel) return new ImageOffice(brut, type);

                var echelle = Math.Min(1.0, (double)CoteMax / cote);
                var largeur = Math.Max(1, (int)Math.Round(bitmap.Width * echelle));
                var hauteur = Math.Max(1, (int)Math.Round(bitmap.Height * echelle));

                using var surface = SKSurface.Create(new SKImageInfo(largeur, hauteur));
                if (surface is null) return null;

                surface.Canvas.Clear(SKColors.White);
                using (var image = SKImage.FromBitmap(bitmap))
                {
                    surface.Canvas.DrawImage(
                        image, new SKRect(0, 0, largeur, hauteur),
                        new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                }

                using var rendu = surface.Snapshot();
                using var encode = rendu.Encode(SKEncodedImageFormat.Jpeg, 85);
                return encode is null ? null : new ImageOffice(encode.ToArray(), "image/jpeg");
            }
        }

        /// <summary>Le type d'une image que le modèle lit telle quelle, d'après ses premiers octets ; null sinon.</summary>
        internal static string? TypeImage(byte[] o)
        {
            if (o.Length >= 3 && o[0] == 0xFF && o[1] == 0xD8 && o[2] == 0xFF) return "image/jpeg";
            if (o.Length >= 8 && o[0] == 0x89 && o[1] == 0x50 && o[2] == 0x4E && o[3] == 0x47) return "image/png";
            if (o.Length >= 6 && o[0] == 0x47 && o[1] == 0x49 && o[2] == 0x46 && o[3] == 0x38) return "image/gif";
            if (o.Length >= 12 && o[0] == 0x52 && o[1] == 0x49 && o[2] == 0x46 && o[3] == 0x46
                && o[8] == 0x57 && o[9] == 0x45 && o[10] == 0x42 && o[11] == 0x50) return "image/webp";
            return null;
        }

        /// <summary>Le type réel d'une archive Office, lu dans ses entrées ; null si ce n'en est pas une.</summary>
        public static string? ReconnaitreType(byte[] octets)
        {
            // Une archive ZIP commence par « PK\003\004 » ; un .doc/.xls/.ppt par D0 CF 11 E0.
            if (octets.Length < 4 || octets[0] != 0x50 || octets[1] != 0x4B || octets[2] != 0x03 || octets[3] != 0x04) return null;

            try
            {
                using var archive = new ZipArchive(new MemoryStream(octets, writable: false), ZipArchiveMode.Read);
                if (archive.GetEntry("word/document.xml") is not null) return TypeWord;
                if (archive.GetEntry("xl/workbook.xml") is not null) return TypeExcel;
                if (archive.GetEntry("ppt/presentation.xml") is not null) return TypePowerPoint;
            }
            catch (InvalidDataException)
            {
            }

            return null;
        }

        /// <summary>Un ancien format Office (Word 97-2003…) : à refuser avec le bon conseil.</summary>
        public static bool EstAncienFormatOffice(byte[] octets) =>
            octets.Length >= 8 && octets[0] == 0xD0 && octets[1] == 0xCF && octets[2] == 0x11 && octets[3] == 0xE0;

        public static bool EstOffice(string? typeMime) => typeMime is TypeWord or TypeExcel or TypePowerPoint;

        /// <summary>Le texte du document, par paragraphes, lignes ou diapositives ; vide si rien de lisible.</summary>
        public static string Extraire(byte[] octets, string typeMime)
        {
            using var archive = new ZipArchive(new MemoryStream(octets, writable: false), ZipArchiveMode.Read);

            var texte = typeMime switch
            {
                TypeWord => Word(archive),
                TypeExcel => Excel(archive),
                TypePowerPoint => PowerPoint(archive),
                _ => string.Empty,
            };

            texte = texte.Trim();
            return texte.Length <= CaracteresMax ? texte : texte[..CaracteresMax] + "\n(suite coupée : document trop long)";
        }

        /// <summary>Le nombre de « pages » annoncé à l'écran : diapositives, feuilles, ou 0 pour Word.</summary>
        public static int CompterPages(byte[] octets, string typeMime)
        {
            try
            {
                using var archive = new ZipArchive(new MemoryStream(octets, writable: false), ZipArchiveMode.Read);
                return typeMime switch
                {
                    TypePowerPoint => Diapositives(archive).Count,
                    TypeExcel => Feuilles(archive).Count,
                    _ => 0,
                };
            }
            catch (InvalidDataException)
            {
                return 0;
            }
        }

        private static string Word(ZipArchive archive)
        {
            var document = Lire(archive, "word/document.xml");
            if (document is null) return string.Empty;

            var sortie = new StringBuilder();

            foreach (var paragraphe in document.Descendants(W + "p"))
            {
                var ligne = new StringBuilder();

                foreach (var noeud in paragraphe.Descendants())
                {
                    if (noeud.Name == W + "t") ligne.Append(noeud.Value);
                    else if (noeud.Name == W + "tab") ligne.Append('\t');
                    else if (noeud.Name == W + "br" || noeud.Name == W + "cr") ligne.Append('\n');
                }

                sortie.AppendLine(ligne.ToString());
            }

            return sortie.ToString();
        }

        private static string Excel(ZipArchive archive)
        {
            var partagees = Lire(archive, "xl/sharedStrings.xml")?
                .Descendants(S + "si")
                .Select(si => string.Concat(si.Descendants(S + "t").Select(t => t.Value)))
                .ToList() ?? new List<string>();

            var sortie = new StringBuilder();

            foreach (var (nom, entree) in Feuilles(archive))
            {
                var feuille = Lire(archive, entree);
                if (feuille is null) continue;

                sortie.AppendLine($"## {nom}");

                foreach (var rangee in feuille.Descendants(S + "row"))
                {
                    var cellules = rangee.Elements(S + "c").Select(c =>
                    {
                        var type = (string?)c.Attribute("t");
                        if (type == "s" && int.TryParse(c.Element(S + "v")?.Value, out var index) && index >= 0 && index < partagees.Count)
                        {
                            return partagees[index];
                        }

                        if (type == "inlineStr") return string.Concat(c.Descendants(S + "t").Select(t => t.Value));
                        return c.Element(S + "v")?.Value ?? string.Empty;
                    }).ToList();

                    if (cellules.Any(v => v.Length > 0)) sortie.AppendLine(string.Join('\t', cellules));
                }

                sortie.AppendLine();
            }

            return sortie.ToString();
        }

        private static string PowerPoint(ZipArchive archive)
        {
            var sortie = new StringBuilder();
            var numero = 0;

            foreach (var entree in Diapositives(archive))
            {
                numero += 1;
                var diapositive = Lire(archive, entree);
                if (diapositive is null) continue;

                sortie.AppendLine($"## Diapositive {numero}");

                foreach (var paragraphe in diapositive.Descendants(A + "p"))
                {
                    var ligne = string.Concat(paragraphe.Descendants(A + "t").Select(t => t.Value));
                    if (ligne.Trim().Length > 0) sortie.AppendLine(ligne);
                }

                sortie.AppendLine();
            }

            return sortie.ToString();
        }

        /// <summary>Les diapositives dans l'ordre de leur numéro (slide1, slide2, … slide10).</summary>
        private static List<string> Diapositives(ZipArchive archive) =>
            archive.Entries
                .Select(e => e.FullName)
                .Where(n => n.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && n.EndsWith(".xml", StringComparison.Ordinal))
                .Select(n => (nom: n, numero: int.TryParse(n["ppt/slides/slide".Length..^4], out var k) ? k : int.MaxValue))
                .OrderBy(x => x.numero).ThenBy(x => x.nom, StringComparer.Ordinal)
                .Select(x => x.nom)
                .ToList();

        /// <summary>Les feuilles dans l'ordre du classeur, avec leur nom.</summary>
        private static List<(string Nom, string Entree)> Feuilles(ZipArchive archive)
        {
            var classeur = Lire(archive, "xl/workbook.xml");
            var relations = Lire(archive, "xl/_rels/workbook.xml.rels");
            if (classeur is null) return new List<(string, string)>();

            XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            XNamespace rels = "http://schemas.openxmlformats.org/package/2006/relationships";

            var cibles = relations?.Descendants(rels + "Relationship")
                .ToDictionary(x => (string?)x.Attribute("Id") ?? string.Empty, x => (string?)x.Attribute("Target") ?? string.Empty)
                ?? new Dictionary<string, string>();

            var sortie = new List<(string, string)>();

            foreach (var feuille in classeur.Descendants(S + "sheet"))
            {
                var id = (string?)feuille.Attribute(r + "id") ?? string.Empty;
                if (!cibles.TryGetValue(id, out var cible)) continue;

                var entree = cible.StartsWith('/') ? cible[1..] : "xl/" + cible;
                sortie.Add(((string?)feuille.Attribute("name") ?? "Feuille", entree));
            }

            return sortie;
        }

        private static XDocument? Lire(ZipArchive archive, string nom)
        {
            var entree = archive.GetEntry(nom);
            if (entree is null) return null;

            try
            {
                using var flux = entree.Open();
                return XDocument.Load(flux, LoadOptions.None);
            }
            catch (Exception ex) when (ex is System.Xml.XmlException or InvalidDataException)
            {
                return null;
            }
        }
    }
}
