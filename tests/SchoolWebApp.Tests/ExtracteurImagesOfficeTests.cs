using System.IO.Compression;
using System.Text;
using SchoolWebApp.Api.Services.PiecesJointes;
using SkiaSharp;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LES COURS FAITS D'IMAGES (28/11/2026) : « CH1 - L'homme dans l'univers.docx », un seul paragraphe, aucun
    /// caractère de texte, cinq photos du cahier collées dans Word. L'extraction rendait un texte vide et le professeur
    /// n'avait rien. Ici : les images sortent dans l'ordre du document, sans doublon ni icône, réduites si besoin.
    /// </summary>
    public class ExtracteurImagesOfficeTests
    {
        private const string Ns =
            "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" "
            + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
            + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
            + "xmlns:v=\"urn:schemas-microsoft-com:vml\" "
            + "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";

        private const string RelsNs = "http://schemas.openxmlformats.org/package/2006/relationships";

        /// <summary>Une image PNG unie de cette taille.</summary>
        private static byte[] Png(int largeur, int hauteur, SKColor couleur)
        {
            using var bitmap = new SKBitmap(largeur, hauteur);
            bitmap.Erase(couleur);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        private static string Relations(params (string Id, string Cible, bool Externe)[] liens)
        {
            var sortie = new StringBuilder($"<Relationships xmlns=\"{RelsNs}\">");
            foreach (var (id, cible, externe) in liens)
            {
                sortie.Append($"<Relationship Id=\"{id}\" Type=\"image\" Target=\"{cible}\"{(externe ? " TargetMode=\"External\"" : string.Empty)}/>");
            }

            return sortie.Append("</Relationships>").ToString();
        }

        private static byte[] Archive(Dictionary<string, byte[]> entrees)
        {
            using var memoire = new MemoryStream();
            using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (nom, octets) in entrees)
                {
                    using var flux = zip.CreateEntry(nom).Open();
                    flux.Write(octets);
                }
            }

            return memoire.ToArray();
        }

        private static byte[] Texte(string s) => Encoding.UTF8.GetBytes(s);

        private static string Blip(string id) => $"<w:p><w:r><w:drawing><a:blip r:embed=\"{id}\"/></w:drawing></w:r></w:p>";

        /// <summary>
        /// Un Word comme celui de la maman : une grande photo (à réduire), une petite icône (à écarter), la même photo
        /// en version de secours VML (doublon), un lien externe (ignoré), une seconde photo, du texte en option.
        /// </summary>
        internal static byte[] Word(string texte = "")
        {
            var corps = Blip("rId1")
                + "<w:p><w:r><w:pict><v:shape><v:imagedata r:id=\"rId1\"/></v:shape></w:pict></w:r></w:p>"
                + Blip("rId2") + Blip("rId9") + Blip("rId3")
                + (texte.Length > 0 ? $"<w:p><w:r><w:t>{texte}</w:t></w:r></w:p>" : string.Empty);

            return Archive(new()
            {
                ["word/document.xml"] = Texte($"<w:document {Ns}><w:body>{corps}</w:body></w:document>"),
                ["word/_rels/document.xml.rels"] = Texte(Relations(
                    ("rId1", "media/image1.png", false),
                    ("rId2", "media/icone.png", false),
                    ("rId9", "https://exemple.fr/x.png", true),
                    ("rId3", "/word/media/image2.png", false))),
                ["word/media/image1.png"] = Png(2000, 1000, SKColors.Red),
                ["word/media/icone.png"] = Png(32, 32, SKColors.Blue),
                ["word/media/image2.png"] = Png(400, 300, SKColors.Green),
            });
        }

        [Fact]
        public void Un_word_fait_d_images_rend_ses_images_dans_l_ordre_sans_icone_ni_doublon()
        {
            var images = ExtracteurTexteOffice.Images(Word(), ExtracteurTexteOffice.TypeWord, actif: true);

            Assert.Equal(2, images.Count);

            // La grande photo : réduite à 1568 px au plus long, en JPEG.
            Assert.Equal("image/jpeg", images[0].TypeMime);
            using (var premiere = SKBitmap.Decode(images[0].Octets))
            {
                Assert.Equal(1568, premiere.Width);
                Assert.Equal(784, premiere.Height);
            }

            // La petite, déjà lisible par le modèle : telle quelle.
            Assert.Equal("image/png", images[1].TypeMime);
            using var seconde = SKBitmap.Decode(images[1].Octets);
            Assert.Equal(400, seconde.Width);
        }

        [Fact]
        public void Le_plafond_d_images_est_tenu()
        {
            var images = ExtracteurTexteOffice.Images(Word(), ExtracteurTexteOffice.TypeWord, max: 1, actif: true);
            Assert.Single(images);
        }

        [Fact]
        public void Un_cours_sans_texte_mais_avec_images_est_a_lire_en_images()
        {
            var docx = Word();
            var texte = ExtracteurTexteOffice.Extraire(docx, ExtracteurTexteOffice.TypeWord);

            Assert.Equal(string.Empty, texte);
            Assert.True(ExtracteurTexteOffice.ALireEnImages(docx, ExtracteurTexteOffice.TypeWord, texte));
        }

        [Fact]
        public void Un_cours_qui_a_son_texte_reste_lu_sans_modele()
        {
            var long_ = string.Concat(Enumerable.Repeat("La Terre tourne autour du Soleil. ", 12));
            var docx = Word(long_);
            var texte = ExtracteurTexteOffice.Extraire(docx, ExtracteurTexteOffice.TypeWord);

            Assert.True(ExtracteurTexteOffice.TexteSuffisant(texte));
            Assert.False(ExtracteurTexteOffice.ALireEnImages(docx, ExtracteurTexteOffice.TypeWord, texte));
        }

        [Fact]
        public void Un_word_sans_texte_ni_image_n_est_pas_a_lire_en_images()
        {
            var docx = Archive(new()
            {
                ["word/document.xml"] = Texte($"<w:document {Ns}><w:body><w:p/></w:body></w:document>"),
            });

            Assert.False(ExtracteurTexteOffice.ALireEnImages(docx, ExtracteurTexteOffice.TypeWord, string.Empty));
            Assert.Empty(ExtracteurTexteOffice.Images(docx, ExtracteurTexteOffice.TypeWord, actif: true));
        }

        [Fact]
        public void Un_powerpoint_rend_ses_images_dans_l_ordre_des_diapositives()
        {
            static string Diapo(string id) => $"<p:sld {Ns}><p:cSld><p:spTree><p:pic><p:blipFill><a:blip r:embed=\"{id}\"/></p:blipFill></p:pic></p:spTree></p:cSld></p:sld>";

            // slide10 après slide2 : l'ordre est celui des numéros, pas de l'alphabet.
            var pptx = Archive(new()
            {
                ["ppt/presentation.xml"] = Texte($"<p:presentation {Ns}/>"),
                ["ppt/slides/slide10.xml"] = Texte(Diapo("rId1")),
                ["ppt/slides/slide2.xml"] = Texte(Diapo("rId1")),
                ["ppt/slides/_rels/slide10.xml.rels"] = Texte(Relations(("rId1", "../media/dix.png", false))),
                ["ppt/slides/_rels/slide2.xml.rels"] = Texte(Relations(("rId1", "../media/deux.png", false))),
                ["ppt/media/dix.png"] = Png(300, 100, SKColors.Black),
                ["ppt/media/deux.png"] = Png(200, 100, SKColors.Black),
            });

            var images = ExtracteurTexteOffice.Images(pptx, ExtracteurTexteOffice.TypePowerPoint, actif: true);

            Assert.Equal(2, images.Count);
            using var premiere = SKBitmap.Decode(images[0].Octets);
            Assert.Equal(200, premiere.Width);
        }

        [Fact]
        public void Une_image_transparente_reduite_garde_un_fond_blanc()
        {
            var docx = Archive(new()
            {
                ["word/document.xml"] = Texte($"<w:document {Ns}><w:body>{Blip("rId1")}</w:body></w:document>"),
                ["word/_rels/document.xml.rels"] = Texte(Relations(("rId1", "media/x.png", false))),
                ["word/media/x.png"] = Png(3000, 200, SKColors.Transparent),
            });

            var image = Assert.Single(ExtracteurTexteOffice.Images(docx, ExtracteurTexteOffice.TypeWord, actif: true));
            using var bitmap = SKBitmap.Decode(image.Octets);
            var pixel = bitmap.GetPixel(10, 10);
            Assert.True(pixel.Red > 240 && pixel.Green > 240 && pixel.Blue > 240, $"pixel {pixel}");
        }

        [Theory]
        [InlineData("ppt/slides/", "../media/a.png", "ppt/media/a.png")]
        [InlineData("word/", "media/a.jpeg", "word/media/a.jpeg")]
        [InlineData("word/", "/word/media/a.jpeg", "word/media/a.jpeg")]
        [InlineData("word/", "./media/../media/a.gif", "word/media/a.gif")]
        public void Les_chemins_relatifs_sont_resolus(string dossier, string cible, string attendu)
        {
            Assert.Equal(attendu, ExtracteurTexteOffice.Resoudre(dossier, cible));
        }
    }
}
