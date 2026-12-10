using System.Text;
using Anthropic;
using Anthropic.Models.Messages;
using Microsoft.Extensions.Options;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.PiecesJointes
{
    /// <summary>
    /// LIRE UN DOCUMENT D'ÉLÈVE, EN TEXTE — une seule consigne pour tous.
    ///
    /// Sorti de <c>TranscriptionDocumentsWorker</c> le 26/09/2026, quand le
    /// cours importé avec un contrôle a eu besoin d'être lu lui aussi : deux
    /// copies de la consigne finiraient par dire deux choses différentes, et
    /// une pièce jointe et une page de cours sont le même objet — une feuille
    /// d'élève, photographiée ou scannée.
    ///
    /// SINGLETON : il ne tient aucun état, et le worker, qui en est un, s'en
    /// sert directement.
    /// </summary>
    public class TranscripteurDocuments
    {
        private readonly AnthropicClient _client;
        private readonly OptionsClaude _options;
        private readonly IJournalClaudeRepository _journal;

        /// <summary>
        /// Plafond de sortie. Une page d'énoncé transcrite tient largement
        /// dedans ; au-delà, c'est que le modèle s'est mis à commenter.
        ///
        /// RELEVÉ DE 2 000 À 4 000. Le plafond ne borne pas que le texte rendu :
        /// la réflexion du modèle le consomme d'abord. Sur un document dense —
        /// un énoncé de trois pages photographié — elle peut l'épuiser AVANT
        /// d'écrire quoi que ce soit, et la réponse revient vide sans la moindre
        /// erreur. C'est le piège qui a coûté cher sur les planches, deux fois.
        ///
        /// On ne paie que ce qui est réellement produit : relever le plafond ne
        /// coûte rien sur les documents qui tenaient déjà dessous.
        /// </summary>
        private const int MaxTokens = 4000;

        /// <summary>
        /// PLAFOND D'UN ENVOI AU MODÈLE (incident OOM du 10/12/2026) : deux PDF scannés de 153 et 164 Mo
        /// (5 pages, ~30 Mo par page) ont été recodés en base64 puis en JSON (plusieurs copies de 200 Mo et plus)
        /// à chaque essai : l'API est montée à 4,3 Go et a étouffé le serveur, en boucle à chaque redémarrage.
        /// L'API Anthropic refuse de toute façon une requête de plus de 32 Mo (413) : au-delà de 20 Mo bruts
        /// (≈ 27 Mo en base64), on ne recode RIEN et on n'appelle pas le modèle.
        /// </summary>
        public const int OctetsMaxParEnvoi = 20 * 1024 * 1024;

        public TranscripteurDocuments(
            AnthropicClient client,
            IOptions<OptionsClaude> options,
            IJournalClaudeRepository journal)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        }

        /// <summary>
        /// Le texte du document, ou une chaîne vide si le modèle n'a rien
        /// rendu. <paramref name="origine"/> nomme la dépense dans le journal
        /// des appels.
        ///
        /// UN WORD OU UN POWERPOINT (28/11/2026) : son texte, sans modèle ;
        /// s'il n'en a presque pas, ses images, lues une à une. Jamais vide :
        /// sans rien de lisible, <see cref="DocumentControle.MentionSansContenu"/>.
        ///
        /// <paramref name="imagesOffice"/> : lire les images d'un Word/PowerPoint
        /// (Skia). Absent = <see cref="ReglagesSkia.ImagesOffice"/> (éteint par
        /// défaut, 10/12/2026) ; les examens blancs passent true.
        /// </summary>
        public async Task<string?> TranscrireAsync(
            byte[] donnees, string typeMime, string nomFichier, string origine, CancellationToken ct,
            bool? imagesOffice = null)
        {
            if (ExtracteurTexteOffice.EstOffice(typeMime))
            {
                return await TranscrireOfficeAsync(donnees, typeMime, nomFichier, origine, imagesOffice, ct);
            }

            return await LireAsync(donnees, typeMime, origine, nomFichier, ct);
        }

        /// <summary>
        /// Le cours fait d'images : le peu de texte qu'il a, puis chaque image
        /// lue comme une photo, « — Image n — » en tête. Un appel par image :
        /// chacune a son plafond de sortie, et vingt pages d'un coup le
        /// crèveraient.
        /// </summary>
        private async Task<string> TranscrireOfficeAsync(
            byte[] donnees, string typeMime, string nomFichier, string origine, bool? imagesOffice, CancellationToken ct)
        {
            var texte = ExtracteurTexteOffice.Extraire(donnees, typeMime).Trim();
            if (ExtracteurTexteOffice.TexteSuffisant(texte)) return texte;

            var images = ExtracteurTexteOffice.Images(donnees, typeMime, actif: imagesOffice);
            if (images.Count == 0) return texte.Length > 0 ? texte : DocumentControle.MentionSansContenu;

            var sortie = new StringBuilder();
            if (texte.Length > 0) sortie.AppendLine(texte).AppendLine();

            for (var i = 0; i < images.Count; i++)
            {
                ct.ThrowIfCancellationRequested();

                var lu = await LireAsync(
                    images[i].Octets, images[i].TypeMime, origine, $"{nomFichier} (image {i + 1})", ct);

                if (string.IsNullOrWhiteSpace(lu)) continue;
                sortie.AppendLine($"— Image {i + 1} —").AppendLine(lu.Trim()).AppendLine();
            }

            var resultat = sortie.ToString().Trim();
            if (resultat.Length == 0) return DocumentControle.MentionSansContenu;

            return resultat.Length <= ExtracteurTexteOffice.CaracteresMax
                ? resultat
                : resultat[..ExtracteurTexteOffice.CaracteresMax] + "\n(suite coupée : document trop long)";
        }

        /// <summary>Une image ou un PDF, lu par le modèle.</summary>
        private async Task<string> LireAsync(
            byte[] donnees, string typeMime, string origine, string nomFichier, CancellationToken ct)
        {
            if (donnees.Length > OctetsMaxParEnvoi) throw new DocumentTropLourdException(nomFichier, donnees.Length);

            var base64 = Convert.ToBase64String(donnees);

            var blocs = new List<ContentBlockParam>();

            if (typeMime == ValidationPieceJointe.TypePdf)
            {
                blocs.Add(new DocumentBlockParam
                {
                    Source = new Base64PdfSource { Data = base64 },
                    Title = nomFichier,
                });
            }
            else
            {
                blocs.Add(new ImageBlockParam
                {
                    Source = new Base64ImageSource
                    {
                        Data = base64,
                        MediaType = typeMime switch
                        {
                            "image/png" => MediaType.ImagePng,
                            "image/gif" => MediaType.ImageGif,
                            "image/webp" => MediaType.ImageWebP,
                            _ => MediaType.ImageJpeg,
                        },
                    },
                });
            }

            blocs.Add(new TextBlockParam { Text = Consigne });

            var reponse = await _client.Messages.Create(
                new MessageCreateParams
                {
                    Model = _options.ModeleTranscription,
                    MaxTokens = MaxTokens,
                    Messages = new List<MessageParam>
                    {
                        new() { Role = Role.User, Content = blocs },
                    },
                },
                cancellationToken: ct);

            // Ce que cette transcription a coûté. Sans cette ligne, le poste
            // dépense en silence : seul le dialogue portait ses jetons.
            await _journal.EnregistrerAsync(
                origine, reponse.Model,
                reponse.Usage.InputTokens, reponse.Usage.OutputTokens,
                reponse.Usage.CacheReadInputTokens ?? 0,
                reponse.Usage.CacheCreationInputTokens ?? 0,
                ct: ct);

            // On concatène les blocs de texte : le modèle peut en renvoyer
            // plusieurs, et ne lire que le premier tronquerait l'énoncé.
            var morceaux = reponse.Content
                .Where(b => b.TryPickText(out _))
                .Select(b => { b.TryPickText(out var t); return t!.Text; });

            return string.Join("\n", morceaux);
        }

        private const string Consigne = """
            Transcris ce document en texte, fidèlement.

            - Restitue TOUT ce qui est écrit : énoncés, questions, numéros
              d'exercices, consignes, valeurs numériques, unités.
            - Ne résous rien, ne corrige rien, ne commente rien.
            - Ce qui est manuscrit compte autant que ce qui est imprimé. Si
              c'est le travail d'un élève, transcris-le tel quel, erreurs
              comprises.
            - Ce qui ne se transcrit pas — une figure, un graphique, un tableau,
              une photo — décris-le en une phrase entre crochets, par exemple
              [figure : triangle ABC rectangle en A, avec AB = 3 cm].
            - Si un passage est illisible, écris [illisible] plutôt que de
              deviner.
            - Aucune introduction, aucune conclusion : uniquement le contenu.
            """;
    }

    /// <summary>
    /// Le document dépasse <see cref="TranscripteurDocuments.OctetsMaxParEnvoi"/> : il n'a PAS été envoyé.
    /// Réessayer ne servirait à rien (le fichier ne maigrira pas) : l'appelant l'abandonne tout de suite.
    /// </summary>
    public sealed class DocumentTropLourdException : Exception
    {
        public DocumentTropLourdException(string nomFichier, long octets)
            : base($"Document trop lourd pour le modele ({octets} octets > {TranscripteurDocuments.OctetsMaxParEnvoi}) : {nomFichier}")
        {
            Octets = octets;
        }

        public long Octets { get; }
    }
}
