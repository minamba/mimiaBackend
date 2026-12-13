using System.Globalization;
using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Swashbuckle.AspNetCore.Annotations;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// Les templates de courriel de l'administration.
    ///
    /// UN TEMPLATE CHOISI S'ENREGISTRE À CHAQUE MODIFICATION — Camara, le
    /// 15/09/2026. D'où la forme des routes : le texte part en JSON à chaque
    /// pause de frappe (`PUT`), les pièces une à une au moment où on les
    /// ajoute ou les retire. Renvoyer tout le formulaire, images comprises,
    /// toutes les huit cents millisecondes ferait remonter des mégaoctets pour
    /// une virgule.
    ///
    /// L'ENVOI RELIT LES PIÈCES EN BASE. Un template choisi n'a pas à renvoyer
    /// ses images depuis le navigateur : le serveur les a, et ce qu'il envoie
    /// est exactement ce qu'il a enregistré.
    ///
    /// DEUX NATURES. Une diffusion s'envoie d'ici, à la main. Un courriel
    /// automatique se programme (`planification`) et part tout seul, par
    /// `EnvoisAutomatiquesWorker` — s'il est relié à une règle d'envoi. Ceux
    /// qu'on crée depuis l'écran n'en ont pas encore.
    ///
    /// Les anciennes routes multipart de `AdminController` (`diffusion`,
    /// `diffusion/apercu`, `mails/parent`) restent : elles servent l'aperçu
    /// d'un message qui n'est pas encore un template.
    /// </summary>
    [ApiController]
    [Route("admin/modeles-mail")]
    [Authorize(Policy = "EstAdmin")]
    public class ModelesMailController : ControllerBase
    {
        /// <summary>
        /// Cinq mégaoctets pour TOUT le courriel, la même borne que la
        /// diffusion : au-delà, beaucoup de messageries le refusent.
        /// </summary>
        private const int PoidsMax = 5 * 1024 * 1024;

        /// <summary>Ce que pèsent les champs texte autour des fichiers.</summary>
        private const int MargeFormulaire = 256 * 1024;

        private const int LongueurTexteMax = 20_000;

        /// <summary>
        /// Un HTML complet (mode « HTML complet », 24/11/2026) : une maquette de 600 px en CSS en ligne pèse vite
        /// 15 000 caractères ; 100 000 laissent de la marge sans laisser entrer n'importe quoi.
        /// </summary>
        private const int LongueurHtmlMax = 100_000;

        private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

        private static readonly string[] ImagesAcceptees =
            ["image/jpeg", "image/png", "image/webp", "image/gif"];

        /// <summary>
        /// Les documents qu'on refuse de joindre. UNE LISTE NOIRE, et c'est un
        /// choix : la diffusion acceptait tout jusqu'ici — PDF, tableurs,
        /// formats de traitement de texte variés — et une liste blanche
        /// refuserait demain un format légitime oublié. Ce qu'on écarte, ce
        /// sont les fichiers qui s'exécutent ou s'ouvrent comme une page : les
        /// messageries les bloquent, et le parent recevrait un courriel amputé.
        /// </summary>
        private static readonly string[] ExtensionsRefusees =
            [".exe", ".bat", ".cmd", ".com", ".msi", ".scr", ".ps1", ".vbs", ".js", ".jar", ".html", ".htm", ".svg"];

        private readonly IModeleMailRepository _modeles;
        private readonly IComposeurModeleMail _composeur;
        private readonly IDiffusionService _diffusion;
        private readonly OptionsEmail _options;
        private readonly ILogger<ModelesMailController> _logger;

        public ModelesMailController(
            IModeleMailRepository modeles,
            IComposeurModeleMail composeur,
            IDiffusionService diffusion,
            IOptions<OptionsEmail> options,
            ILogger<ModelesMailController> logger)
        {
            _modeles = modeles ?? throw new ArgumentNullException(nameof(modeles));
            _composeur = composeur ?? throw new ArgumentNullException(nameof(composeur));
            _diffusion = diffusion ?? throw new ArgumentNullException(nameof(diffusion));
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        // ------------------------------------------------------------ lecture

        /// <summary>Les templates d'une nature, sans texte ni octets.</summary>
        [HttpGet]
        [SwaggerResponse(200, "La liste des templates.")]
        public async Task<IActionResult> Lister([FromQuery] string? nature, CancellationToken ct)
        {
            var choisie = NatureModeleMail.EstConnue(nature) ? nature! : NatureModeleMail.Diffusion;
            var resumes = await _modeles.GetResumesAsync(choisie, ct);

            return Ok(resumes.Select(DecrireResume));
        }

        [HttpGet("{id:int}")]
        [SwaggerResponse(200, "Le template, texte et pièces (sans octets) compris.")]
        [SwaggerResponse(404, "Template introuvable.")]
        public async Task<IActionResult> Lire(int id, CancellationToken ct)
        {
            var detail = await _modeles.GetDetailAsync(id, ct);
            return detail is null ? NotFound() : Ok(DecrireDetail(detail));
        }

        /// <summary>Les octets d'une pièce, pour la télécharger depuis l'écran.</summary>
        [HttpGet("{id:int}/pieces/{pieceId:int}")]
        [SwaggerResponse(200, "Le fichier.")]
        [SwaggerResponse(404, "Pièce introuvable.")]
        public async Task<IActionResult> LirePiece(int id, int pieceId, CancellationToken ct)
        {
            var piece = await _modeles.GetPieceAsync(id, pieceId, ct);

            return piece is null
                ? NotFound()
                : File(piece.Donnees, string.IsNullOrWhiteSpace(piece.TypeMime)
                    ? "application/octet-stream"
                    : piece.TypeMime, piece.NomFichier);
        }

        // ----------------------------------------------------------- écriture

        /// <summary>
        /// Crée un template, pièces comprises : une diffusion (aussi appelée par
        /// « Envoyer à tous les parents » quand le message n'avait pas été
        /// enregistré), ou un courriel automatique — Camara, le 15/09/2026 —,
        /// qui naît sans règle d'envoi.
        /// </summary>
        [HttpPost]
        [RequestSizeLimit(PoidsMax + MargeFormulaire)]
        [SwaggerResponse(201, "Le template créé.")]
        [SwaggerResponse(400, "Nom ou objet manquant, texte trop long ou fichier refusé.")]
        [SwaggerResponse(413, "Pièces trop lourdes.")]
        public async Task<IActionResult> Creer(
            [FromForm] string? nature,
            [FromForm] string? nom,
            [FromForm] string? description,
            [FromForm] string? sujet,
            [FromForm] string? titre,
            [FromForm] string? texte,
            [FromForm] List<IFormFile>? images,
            [FromForm] List<IFormFile>? documents,
            CancellationToken ct,
            [FromForm] string? codePromo = null,
            [FromForm] string? theme = null)
        {
            var automatique = nature == NatureModeleMail.Automatique;

            // UN COURRIEL AUTOMATIQUE SE RECONNAÎT À SON NOM dans le menu ; une
            // diffusion, à son objet, qui lui sert de nom.
            if (automatique && string.IsNullOrWhiteSpace(nom))
            {
                return BadRequest(new { message = "Donnez un nom au courriel automatique." });
            }

            if (!automatique && string.IsNullOrWhiteSpace(sujet))
            {
                return BadRequest(new { message = "L'objet est obligatoire pour enregistrer un template." });
            }

            var faute = VerifierContenu(sujet, titre, texte, nom, description) ?? VerifierTheme(theme);
            if (faute is not null) return BadRequest(new { message = faute });

            var lesImages = new List<NouvellePieceMail>();
            var lesDocuments = new List<NouvellePieceMail>();

            foreach (var fichier in images ?? new List<IFormFile>())
            {
                var (piece, erreur) = await LireAsync(fichier, GenrePieceMail.Image, ct);
                if (erreur is not null) return BadRequest(new { message = erreur });
                if (piece is not null) lesImages.Add(piece);
            }

            foreach (var fichier in documents ?? new List<IFormFile>())
            {
                var (piece, erreur) = await LireAsync(fichier, GenrePieceMail.Document, ct);
                if (erreur is not null) return BadRequest(new { message = erreur });
                if (piece is not null) lesDocuments.Add(piece);
            }

            if (lesImages.Concat(lesDocuments).Sum(p => p.Donnees.Length) > PoidsMax)
            {
                return StatusCode(413, new { message = "Les pièces dépassent 5 Mo au total." });
            }

            var nomFinal = Tronquer(string.IsNullOrWhiteSpace(nom) ? sujet! : nom, 120);

            var detail = await _modeles.CreerAsync(
                automatique ? NatureModeleMail.Automatique : NatureModeleMail.Diffusion,
                nomFinal,
                string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                sujet?.Trim() ?? string.Empty,
                titre?.Trim() ?? string.Empty,
                texte ?? string.Empty,
                lesImages,
                lesDocuments,
                ct,
                CodePromoValide(codePromo),
                theme);

            _logger.LogInformation(
                "Template de courriel {Id} ({Nature}) cree : « {Nom} », {Images} image(s), {Docs} document(s).",
                detail.Id, detail.Nature, detail.Nom, lesImages.Count, lesDocuments.Count);

            return StatusCode(201, DecrireDetail(detail));
        }

        /// <summary>
        /// La sauvegarde automatique : nom, description, objet, titre, message.
        /// Les champs vides sont acceptés : on enregistre aussi un brouillon
        /// qu'on est en train d'effacer. Un nom vide, lui, ne remplace rien —
        /// un template sans nom ne se retrouverait plus dans la liste.
        /// </summary>
        [HttpPut("{id:int}")]
        [SwaggerResponse(200, "Enregistré.")]
        [SwaggerResponse(400, "Un champ dépasse sa longueur maximale.")]
        [SwaggerResponse(404, "Template introuvable.")]
        public async Task<IActionResult> Modifier(int id, [FromBody] ContenuRequest requete, CancellationToken ct)
        {
            if (requete is null) return BadRequest(new { message = "Contenu manquant." });

            var faute = VerifierContenu(
                requete.Sujet, requete.Titre, requete.Texte, requete.Nom, requete.Description)
                ?? VerifierTheme(requete.Theme);

            if (faute is not null) return BadRequest(new { message = faute });

            var date = await _modeles.ModifierContenuAsync(
                id,
                string.IsNullOrWhiteSpace(requete.Nom) ? null : requete.Nom.Trim(),
                requete.Description?.Trim(),
                // Absent = inchangé (appel API partiel, 12/12/2026) ; l'écran envoie toujours les 3 champs.
                requete.Sujet,
                requete.Titre,
                requete.Texte,
                ct,
                requete.CodePromo is null ? null : CodePromoValide(requete.CodePromo) ?? string.Empty,
                requete.Theme);

            return date is null ? NotFound() : Ok(new { dateModification = Utc(date) });
        }

        /// <summary>
        /// Programme un courriel automatique — ou le déprogramme.
        ///
        /// JAMAIS RÉTROACTIF : l'occurrence déjà échue au moment du réglage est
        /// marquée comme prise. Programmer « tous les jours à 10 h » à 14 h
        /// n'envoie rien avant demain 10 h.
        /// </summary>
        [HttpPut("{id:int}/planification")]
        [SwaggerResponse(200, "Le template, planification à jour.")]
        [SwaggerResponse(400, "Règle incomplète, ou courriel qui ne se programme pas.")]
        [SwaggerResponse(404, "Template introuvable.")]
        public async Task<IActionResult> Planifier(
            int id, [FromBody] PlanificationRequest requete, CancellationToken ct)
        {
            if (requete is null) return BadRequest(new { message = "Planification manquante." });

            var detail = await _modeles.GetDetailAsync(id, ct);
            if (detail is null) return NotFound();

            if (detail.Nature != NatureModeleMail.Automatique)
            {
                return BadRequest(new { message = "Seul un courriel automatique se programme." });
            }

            // UN COURRIEL SUR ÉVÉNEMENT (« Paiement refusé », 04/12/2026) : ni fréquence ni heure, l'interrupteur seul.
            if (CodeModeleMail.SurEvenement(detail.Code))
            {
                await _modeles.DefinirPlanificationAsync(
                    id, FrequenceEnvoi.Aucune, null, null, null, requete.Actif, null, null, false, ct);

                _logger.LogWarning("Courriel automatique {Code} {Etat} (part sur evenement).",
                    detail.Code, requete.Actif ? "ALLUME" : "ETEINT");

                var relu = await _modeles.GetDetailAsync(id, ct);
                return relu is null ? NotFound() : Ok(DecrireDetail(relu));
            }

            // À QUI IL PART (17/10/2026) : Relance, Rappels et les courriels créés
            // depuis l'écran se programment en choisissant leur cible.
            string? cible = null;
            if (CodeModeleMail.EnvoiParCible(detail.Code))
            {
                if (!CibleEnvoi.EstConnue(requete.Cible))
                {
                    return BadRequest(new { message = "Choisissez à qui ce courriel part." });
                }

                cible = requete.Cible;
            }
            else if (CodeModeleMail.SeRestreintParGroupes(detail.Code))
            {
                // RESTREINDRE UNE RÈGLE À DES GROUPES (Camara, 04/12/2026) : « a,b,formule:SOLO », rangés dans `Cible`.
                // Rien de coché : toute la règle, comme avant.
                var faute = VerifierSegments(requete.Cible, out var groupes);
                if (faute is not null) return BadRequest(new { message = faute });

                cible = groupes.Count == 0 ? null : string.Join(',', groupes);
            }

            // LA CASE « PROMOTION » (20/11/2026) : seulement pour un courriel créé depuis l'écran. Décochée, il part à
            // toute sa cible ; cochée, aux seuls parents de la cible qui ont accepté les offres, avec le lien pour se
            // désinscrire. Un texte qui porte `{{lien_desinscription}}` ne se programme pas sans elle.
            var promotion = CodeModeleMail.PorteCasePromotion(detail.Code) && requete.Promotion;
            // SÉCURITÉ RETIRÉE (Camara, 06/12/2026, averti du risque juridique : une offre peut partir à des parents qui ont refusé les offres) : un texte qui porte `{{lien_desinscription}}` se programme aussi sans la case ; le lien y reste
            // un vrai lien de désinscription, propre à chaque parent.

            if (!FrequenceEnvoi.EstConnue(requete.Frequence) || requete.Frequence == FrequenceEnvoi.Aucune)
            {
                return BadRequest(new { message = "Choisissez une fréquence : chaque jour, chaque semaine ou chaque mois." });
            }

            if (detail.Code == CodeModeleMail.Bilans && requete.Frequence != FrequenceEnvoi.Semaine)
            {
                return BadRequest(new
                {
                    message = "Les bilans sont écrits pour une semaine : ils ne se programment que chaque semaine.",
                });
            }

            if (!TimeOnly.TryParseExact(
                    requete.Heure, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var heure))
            {
                return BadRequest(new { message = "L’heure doit s’écrire HH:mm." });
            }

            var regle = new RegleEnvoi(
                requete.Frequence!,
                heure,
                requete.Frequence == FrequenceEnvoi.Semaine ? requete.JourSemaine : null,
                requete.Frequence == FrequenceEnvoi.Mois ? requete.JourMois : null);

            if (!Planification.EstComplete(regle))
            {
                return BadRequest(new { message = "Choisissez le jour de l’envoi." });
            }

            await _modeles.DefinirPlanificationAsync(
                id,
                regle.Frequence,
                heure,
                regle.JourSemaine,
                regle.JourMois,
                requete.Actif,
                Planification.OccurrencePrecedente(DateTime.UtcNow, regle),
                cible,
                promotion,
                ct);

            _logger.LogWarning(
                "Courriel automatique {Code} {Etat} : {Frequence} a {Heure} (jour {JourSemaine}/{JourMois}), cible {Cible}{Promotion}.",
                CodeModeleMail.CodeJournal(detail.Code, detail.Id), requete.Actif ? "PROGRAMME" : "deprogramme",
                regle.Frequence, requete.Heure, regle.JourSemaine, regle.JourMois, cible ?? "-",
                promotion ? " (PROMOTION : parents consentants)" : "");

            var aJour = await _modeles.GetDetailAsync(id, ct);
            return Ok(DecrireDetail(aJour!));
        }

        /// <summary>Ajoute une image ou un document, au rang suivant de son genre.</summary>
        [HttpPost("{id:int}/pieces")]
        [RequestSizeLimit(PoidsMax + MargeFormulaire)]
        [SwaggerResponse(201, "La pièce ajoutée.")]
        [SwaggerResponse(400, "Genre inconnu ou fichier refusé.")]
        [SwaggerResponse(404, "Template introuvable.")]
        [SwaggerResponse(413, "Le template dépasserait 5 Mo.")]
        public async Task<IActionResult> AjouterPiece(
            int id, [FromForm] string? genre, IFormFile? fichier, CancellationToken ct)
        {
            if (!GenrePieceMail.EstConnu(genre))
            {
                return BadRequest(new { message = "Le genre doit être « Image » ou « Document »." });
            }

            if (fichier is null || fichier.Length == 0)
            {
                return BadRequest(new { message = "Aucun fichier reçu." });
            }

            var modele = await _modeles.GetDetailAsync(id, ct);
            if (modele is null) return NotFound();

            // Deux cents bilans par semaine avec une image chacun, ce seraient
            // des centaines de mégaoctets sortants pour un ornement.
            if (modele.Code == CodeModeleMail.Bilans)
            {
                return BadRequest(new { message = "Les bilans ne portent ni image ni document." });
            }

            var (piece, erreur) = await LireAsync(fichier, genre!, ct);
            if (erreur is not null || piece is null) return BadRequest(new { message = erreur });

            var resultat = await _modeles.AjouterPieceAsync(id, genre!, piece, PoidsMax, ct);

            if (resultat.Introuvable) return NotFound();

            if (resultat.TropLourd)
            {
                return StatusCode(413, new
                {
                    message = $"« {piece.NomFichier} » ferait dépasser 5 Mo au total : au-delà, "
                              + "beaucoup de messageries refusent le courriel.",
                });
            }

            return StatusCode(201, DecrirePiece(resultat.Piece!));
        }

        /// <summary>
        /// Retire une pièce. Rend le template à jour : pour une image, le texte
        /// revient avec ses marqueurs renumérotés.
        /// </summary>
        [HttpDelete("{id:int}/pieces/{pieceId:int}")]
        [SwaggerResponse(200, "Le template après retrait.")]
        [SwaggerResponse(404, "Template introuvable.")]
        public async Task<IActionResult> RetirerPiece(int id, int pieceId, CancellationToken ct)
        {
            var detail = await _modeles.RetirerPieceAsync(id, pieceId, ct);
            return detail is null ? NotFound() : Ok(DecrireDetail(detail));
        }

        /// <summary>
        /// Supprime un template — diffusion ou courriel automatique. Les quatre
        /// courriels reliés à un envoi (bilans, fin d'essai, demandes d'avis)
        /// ne se suppriment pas : le code d'envoi n'aurait plus de texte.
        /// </summary>
        [HttpDelete("{id:int}")]
        [SwaggerResponse(204, "Supprimé.")]
        [SwaggerResponse(400, "Courriel relié à un envoi : il ne se supprime pas.")]
        [SwaggerResponse(404, "Introuvable.")]
        public async Task<IActionResult> Supprimer(int id, CancellationToken ct)
        {
            var detail = await _modeles.GetDetailAsync(id, ct);
            if (detail is null) return NotFound();

            if (CodeModeleMail.EstRelieAUnEnvoi(detail.Code))
            {
                return BadRequest(new
                {
                    message = "Ce courriel est relié à un envoi automatique : il se modifie ou se déprogramme, "
                              + "mais ne se supprime pas.",
                });
            }

            if (!await _modeles.SupprimerAsync(id, ct)) return NotFound();

            _logger.LogInformation("Template de courriel {Id} supprime : « {Nom} ».", id, detail.Nom);
            return NoContent();
        }

        // --------------------------------------------------- aperçu et envoi

        /// <summary>
        /// Le template rendu en HTML, par le même code que l'envoi, avec des
        /// valeurs d'exemple à la place des variables.
        /// </summary>
        [HttpPost("{id:int}/apercu")]
        [SwaggerResponse(200, "Le courriel rendu en HTML.")]
        [SwaggerResponse(404, "Template introuvable.")]
        public async Task<IActionResult> Apercu(
            int id,
            [FromServices] IServiceEmail email,
            [FromServices] IEnvoiBilansService bilans,
            [FromServices] IBoitesAdminService boites,
            [FromServices] IParentRepository parents,
            [FromServices] SchoolWebApp.Api.Services.Paiement.IMailPaiementRefuseService refus,
            CancellationToken ct,
            [FromQuery] bool signature = false,
            [FromQuery(Name = "boite")] string? depuis = null,
            [FromQuery] string? mode = null,
            [FromQuery] bool promotion = false,
            [FromQuery] string? destinataire = null,
            [FromQuery] string? codePromo = null,
            [FromServices] SchoolWebApp.Api.Services.Paiement.ICodePromoMail? codesPromo = null,
            [FromServices] SchoolWebApp.Api.Services.Paiement.ICodesPromoService? parrainage = null)
        {
            var detail = await _modeles.GetDetailAsync(id, ct);
            if (detail is null) return NotFound();

            // LES BILANS SE COMPOSENT PAR ENFANT : l'aperçu montre un bilan
            // fictif, dans son vrai gabarit, avec l'objet et le mot
            // d'introduction du template — sans appel au modèle de rédaction.
            if (detail.Code == CodeModeleMail.Bilans)
            {
                return Content(await bilans.ApercuExempleAsync(ct), "text/html");
            }

            // Le lien de désabonnement apparaît dans l'aperçu là où il
            // apparaîtra chez le parent — il ne mène nulle part d'ici.
            //
            // UN TEMPLATE N'A PAS DE CATÉGORIE À LUI (20/11/2026) : c'est la case « Promotion » qui décide. Cochée
            // (`mode=offres` pour une diffusion, `promotion=true` envoyé à un parent), il porte le lien de désinscription
            // et le pied commercial ; décochée, ni l'un ni l'autre (`{{lien_desinscription}}` y disparaît). Un courriel
            // automatique garde la catégorie de son code (avis, relances, rappels) ; créé depuis l'écran, celle de sa
            // case « Promotion » enregistrée.
            var categorie = detail.Nature == NatureModeleMail.Diffusion
                ? (signature ? CategorieEnvoiIndividuel(promotion) : CategorieDiffusion(ModeDiffusion.Lire(mode)))
                : CodeModeleMail.Categorie(detail.Code, detail.Promotion);

            var exemples = new Dictionary<string, ValeurVariable>(Exemples());
            if (categorie is null) DiffusionService.RetirerLienDesinscription(exemples);
            else DiffusionService.AjouterLienDesinscription(exemples, "#");

            // « PAIEMENT REFUSÉ » ENVOYÉ À UN PARENT CHOISI (04/12/2026) : l'aperçu montre SES vraies valeurs (montant,
            // facture Stripe…), et un bandeau dit ce qui manque. Sans parent choisi : les valeurs d'exemple, comme avant.
            string? bandeau = null;
            if (signature && !promotion && !string.IsNullOrWhiteSpace(destinataire))
            {
                var (lues, refusAdresse) = await VariablesRefusAsync(detail, destinataire, parents, refus, ct);
                if (lues is not null)
                {
                    foreach (var (cle, valeur) in lues.Variables) exemples[cle] = valeur;
                    bandeau = lues.Avertissement;
                }
                else bandeau = refusAdresse;
            }

            // « BONJOUR + PRÉNOM » À L'ENVOI MANUEL (Min's, 04/12/2026) : une adresse saisie, l'aperçu montre le prénom du
            // parent de cette adresse, comme l'envoi ; adresse hors parents ou prénom absent : « Bonjour, ».
            if (signature && !string.IsNullOrWhiteSpace(destinataire))
            {
                exemples["prenom"] = new(await PrenomDuParentAsync(parents, destinataire));
            }

            // LE CODE PROMO (Min's, 05/12/2026) : code saisi = SES vraies valeurs lues dans la table CodePromo ; code absent
            // ou refusé = les valeurs d'exemple, et un bandeau dit pourquoi (l'envoi, lui, serait refusé).
            // LE BLOC MIS EN VALEUR (Min's 4605) : un code choisi l'ajoute même si le texte n'emploie aucune variable.
            var typeBloc = SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Type(detail, signature);
            var avecBloc = SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Actif(codePromo, typeBloc, detail.Sujet, detail.Titre, detail.Texte);
            Dictionary<string, ValeurVariable>? valeursBloc = null;
            if (avecBloc || SchoolWebApp.Api.Services.Paiement.CodePromoMail.Emploie(detail.Sujet, detail.Titre, detail.Texte))
            {
                var (promo, refusPromo, _) = await VariablesCodePromoAsync(codesPromo, codePromo, ct);
                valeursBloc = promo ?? SchoolWebApp.Api.Services.Paiement.CodePromoMail.Exemples();
                foreach (var (cle, valeur) in valeursBloc) exemples[cle] = valeur;
                if (refusPromo is not null)
                {
                    var avis = "Code promo : valeurs d’exemple affichées. " + refusPromo;
                    bandeau = bandeau is null ? avis : bandeau + " — " + avis;
                }
            }

            // LE PARRAINAGE (Min's, 05/12/2026) : les vrais pourcentages du moment ; le code est un EXEMPLE (l'aperçu ne crée
            // jamais de code). Parrainage éteint : des pourcentages d'exemple, et le bandeau dit que l'envoi serait refusé.
            if (SchoolWebApp.Api.Services.Paiement.ParrainageMail.Emploie(detail.Sujet, detail.Titre, detail.Texte))
            {
                var (reductions, refusParrainage) = await VariablesParrainageAsync(parrainage, ct);
                exemples[SchoolWebApp.Api.Services.Paiement.ParrainageMail.CleCode] = new(SchoolWebApp.Api.Services.Paiement.ParrainageMail.CodeExemple);
                foreach (var (cle, valeur) in reductions ?? new Dictionary<string, ValeurVariable>
                         {
                             [SchoolWebApp.Api.Services.Paiement.ParrainageMail.CleReductionParrain] = new(SchoolWebApp.Api.Services.Paiement.ParrainageMail.Pourcentage(15)),
                             [SchoolWebApp.Api.Services.Paiement.ParrainageMail.CleReductionFilleul] = new(SchoolWebApp.Api.Services.Paiement.ParrainageMail.Pourcentage(10)),
                         })
                {
                    exemples[cle] = valeur;
                }

                if (refusParrainage is not null)
                {
                    var avis = "Parrainage : valeurs d’exemple affichées, l’envoi serait refusé. " + refusParrainage;
                    bandeau = bandeau is null ? avis : bandeau + " — " + avis;
                }
            }

            var courriel = _composeur.Composer(
                detail,
                await _modeles.GetPiecesAsync(id, ct),
                exemples,
                categorie is null ? null : _diffusion.ComposerMentionPied("#", categorie));

            // LA SIGNATURE DANS L'APERÇU (17/10/2026) : envoyé à un parent, le
            // template part signé de son nom — l'aperçu le montre aussi.
            var valeurs = new Dictionary<string, string>(courriel.Valeurs);
            var support = string.Equals(depuis, "support", StringComparison.OrdinalIgnoreCase);
            if (signature && (await boites.ExpediteurAsync(support, ct)).Expediteur is { } signataire)
            {
                valeurs["signature"] = signataire.Signature;
            }

            if (avecBloc) SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Inserer(
                valeurs, SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Composer(typeBloc, valeursBloc!, Site()));

            var html = await email.RendreAsync(courriel.Sujet, "diffusion", valeurs);

            // Les images en base64 pour le navigateur, qui ne résout pas `cid:`.
            // GUILLEMET COMPRIS dans le motif, et rangs décroissants : sans
            // cela `cid:diffusion1` remplacerait aussi le début de
            // `cid:diffusion10`.
            foreach (var image in courriel.Images.Reverse())
            {
                html = html.Replace(
                    $"cid:{image.Reference}\"",
                    $"data:{image.TypeMime};base64,{Convert.ToBase64String(image.Donnees)}\"");
            }

            if (bandeau is not null) html = AvecBandeau(html, bandeau);

            return Content(html, "text/html");
        }

        /// <summary>
        /// Lance la diffusion du template à TOUS les parents, en arrière-plan —
        /// le même service et le même verrou que la diffusion d'un message non
        /// enregistré.
        /// </summary>
        [HttpPost("{id:int}/diffusion")]
        [SwaggerResponse(202, "Diffusion lancée.")]
        [SwaggerResponse(400, "Objet ou message vide, ou courriel automatique.")]
        [SwaggerResponse(404, "Template introuvable.")]
        [SwaggerResponse(409, "Une diffusion est déjà en cours.")]
        public async Task<IActionResult> Diffuser(
            int id,
            CancellationToken ct,
            [FromQuery] string? mode = null,
            [FromQuery] string? segments = null,
            [FromQuery] string? codePromo = null,
            [FromServices] SchoolWebApp.Api.Services.Paiement.ICodePromoMail? codesPromo = null,
            [FromServices] SchoolWebApp.Api.Services.Paiement.ICodesPromoService? parrainage = null,
            [FromQuery] string? exclus = null)
        {
            // LES PARENTS EXCLUS EN UN CLIC (13/12/2026, oui 7231 point 6) : « déjà reçu ce modèle » ou « déjà un mail
            // aujourd'hui », écartés par l'admin depuis l'avertissement de l'écran. Des identifiants de parents, séparés par
            // des virgules.
            var parentsExclus = new HashSet<int>();
            foreach (var morceau in (exclus ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(morceau, out var exclu) || exclu <= 0)
                    return BadRequest(new { message = "Liste de parents exclus illisible." });
                parentsExclus.Add(exclu);
            }

            // LA CASE « PROMOTION » (décision finale de Min's, 20/11/2026) : décochée (par défaut, `mode` absent ou
            // « information »), une information à TOUS les parents ; cochée (`mode=offres`), une offre aux seuls parents
            // qui ont accepté les offres, avec le lien pour se désinscrire.
            var faute = VerifierModeDiffusion(mode, out var modeLu);
            if (faute is not null) return BadRequest(new { message = faute });

            faute = VerifierSegments(segments, out var groupes);
            if (faute is not null) return BadRequest(new { message = faute });

            var detail = await _modeles.GetDetailAsync(id, ct);
            if (detail is null) return NotFound();

            faute = VerifierEnvoi(detail);
            if (faute is not null) return BadRequest(new { message = faute });

            // UN MESSAGE DE DIFFUSION QUI CONTIENT `{{lien_desinscription}}` SANS LA CASE « PROMOTION » (20/11/2026, revue
            // d'Omar) : c'est un modèle d'offre (Black Friday…). Il ne part pas à tous les parents.
            // SÉCURITÉ RETIRÉE (Camara, 06/12/2026, averti du risque juridique : une offre peut partir à des parents qui ont refusé les offres) : un message de diffusion qui contient `{{lien_desinscription}}` part aussi à tous ; le lien y
            // reste un vrai lien de désinscription, propre à chaque parent.

            // LE CODE PROMO (Min's, 05/12/2026) : lu dans la table CodePromo AVANT le départ ; le même pour tous les parents.
            // Réservé à un parent précis : jamais en diffusion. Les parents qui l'ont déjà utilisé ou hors de sa portée
            // (formule) sont ÉCARTÉS pendant la diffusion (comptés à part, ils ne reçoivent rien).
            Dictionary<string, ValeurVariable>? promo = null;
            SchoolWebApp.Domain.Models.CodePromoInfo? codeLu = null;
            // LE BLOC MIS EN VALEUR (Min's 4605) : un code choisi passe par le même chemin (refus, parents écartés).
            var typeBloc = SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Type(detail, false);
            var avecBloc = SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Actif(codePromo, typeBloc, detail.Sujet, detail.Titre, detail.Texte);
            if (avecBloc || SchoolWebApp.Api.Services.Paiement.CodePromoMail.Emploie(detail.Sujet, detail.Titre, detail.Texte))
            {
                string? refusPromo;
                (promo, refusPromo, codeLu) = await VariablesCodePromoAsync(codesPromo, codePromo, ct);
                if (refusPromo is not null) return BadRequest(new { code = "code_promo_refuse", message = refusPromo });
                if (codeLu!.Portee == SchoolWebApp.Domain.Models.PorteeCodePromo.Parent)
                    return BadRequest(new { code = "code_promo_refuse", message = SchoolWebApp.Api.Services.Paiement.CodePromoMail.RefusDiffusionReserve(codeLu) });
            }

            // LE PARRAINAGE (Min's, 05/12/2026) : les pourcentages lus maintenant, les mêmes pour tous ; le code, lui, est
            // celui de CHAQUE parent (rempli par la diffusion). Parrainage éteint : refusé, rien ne part.
            var communes = promo is null ? null : new Dictionary<string, ValeurVariable>(promo);
            var codeParrain = false;
            if (SchoolWebApp.Api.Services.Paiement.ParrainageMail.Emploie(detail.Sujet, detail.Titre, detail.Texte))
            {
                var (reductions, refusParrainage) = await VariablesParrainageAsync(parrainage, ct);
                if (refusParrainage is not null)
                    return BadRequest(new { code = SchoolWebApp.Api.Services.Paiement.ParrainageMail.CodeRefus, message = refusParrainage });

                communes ??= [];
                foreach (var (cle, valeur) in reductions!) communes[cle] = valeur;
                codeParrain = SchoolWebApp.Api.Services.Paiement.ParrainageMail.EmploieLeCode(detail.Sujet, detail.Titre, detail.Texte);
            }

            var courriel = _composeur.Composer(detail, await _modeles.GetPiecesAsync(id, ct));

            // Le sujet et le titre partent BRUTS : la diffusion remplace
            // `{{prenom}}` pour chaque parent.
            var titre = string.IsNullOrWhiteSpace(detail.Titre) ? detail.Sujet : detail.Titre;

            // LES GROUPES DE PARENTS (Camara, 04/12/2026) : aucun coché = tous les parents, comme avant.
            var bloc = avecBloc ? SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Composer(typeBloc, promo!, Site()) : null;
            if (!_diffusion.Lancer(detail.Sujet, titre, detail.Texte, courriel.Images, courriel.Documents, modeLu, groupes, communes, codeParrain, codeLu, bloc, parentsExclus))
            {
                return Conflict(new { message = "Une diffusion est déjà en cours. Attendez qu'elle se termine." });
            }

            var offres = modeLu == ModeDiffusion.Offres;
            await _modeles.NoterEnvoiAsync(
                id, DateTime.UtcNow,
                (offres ? "Promotion aux parents qui acceptent les offres" : "Diffusion à tous les parents")
                    + (groupes.Count > 0 ? $" — groupes : {string.Join(", ", groupes)}" : string.Empty)
                    + (promo is not null ? $" — code promo {promo["code_promo"].Texte}" : string.Empty)
                    + (parentsExclus.Count > 0 ? $" — {parentsExclus.Count} parent(s) exclu(s) à la main" : string.Empty),
                ct);

            _logger.LogWarning(
                "{Quoi} LANCEE depuis le template {Id} : « {Sujet} », {Images} image(s), {Docs} document(s), groupes [{Groupes}].",
                offres ? "PROMOTION (parents consentants)" : "DIFFUSION (information a tous)",
                id, detail.Sujet, courriel.Images.Count, courriel.Documents.Count,
                groupes.Count > 0 ? string.Join(", ", groupes) : "tous");

            return Accepted(new { message = "Diffusion lancée." });
        }

        /// <summary>Envoie le template à UN parent, dans le temps de la requête.</summary>
        [HttpPost("{id:int}/envoi-parent")]
        [SwaggerResponse(200, "Message envoyé.")]
        [SwaggerResponse(400, "Adresse invalide ou bannie, objet ou message vide.")]
        [SwaggerResponse(404, "Template introuvable.")]
        [SwaggerResponse(502, "L'envoi a échoué.")]
        public async Task<IActionResult> EnvoyerAUnParent(
            int id,
            [FromBody] EnvoiParentRequest requete,
            [FromServices] IServiceEmail email,
            [FromServices] IBannissementRepository bannis,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] IEnvoiAutomatiqueRepository envois,
            [FromServices] IJetonDesabonnement jetons,
            [FromServices] IParentRepository parents,
            [FromServices] SchoolWebApp.Api.Services.Paiement.IMailPaiementRefuseService mailRefus,
            CancellationToken ct,
            [FromQuery(Name = "boite")] string? depuis = null,
            [FromServices] SchoolWebApp.Api.Services.Paiement.ICodePromoMail? codesPromo = null,
            [FromServices] SchoolWebApp.Api.Services.Paiement.ICodesPromoService? parrainage = null,
            [FromServices] ICodesPromoRepository? codesParrainage = null)
        {
            // DEPUIS SA BOÎTE, AVEC SA SIGNATURE (17/10/2026) — comme « Écrire à
            // un parent » sans template : le parent répond à qui lui a écrit.
            // Depuis la boîte Support : support@mimia.fr, « L'équipe Mimia ».
            var support = string.Equals(depuis, "support", StringComparison.OrdinalIgnoreCase);
            var (boite, nonPrete) = await boites.ExpediteurAsync(support, ct);
            if (boite is null)
            {
                return support
                    ? StatusCode(503, new { message = "La boîte du support n'est pas configurée sur le serveur." })
                    : StatusCode(409, new
                    {
                        code = nonPrete?.Raison ?? "a_configurer",
                        message = "Connectez d'abord votre boîte mail (Mails › Messagerie) pour envoyer ce message.",
                    });
            }

            var adresse = requete?.Destinataire?.Trim() ?? string.Empty;

            try
            {
                _ = new MailAddress(adresse);
            }
            catch (FormatException)
            {
                return BadRequest(new { message = "L'adresse du parent n'est pas valide." });
            }

            // Le service d'envoi l'écarterait sans bruit ; ici on le DIT, plutôt
            // qu'un « l'envoi a échoué » qui ferait chercher une panne.
            if (await bannis.EstBanniAsync(adresse, ct))
            {
                return BadRequest(new { message = "Cette adresse est bannie : elle ne reçoit plus aucun courriel." });
            }

            // LES COPIES ET COPIES CACHÉES (19/10/2026).
            var (copies, fauteCopies) = ListeAdresses.Lire(requete?.Cc, [adresse]);
            var (cachees, fauteCachees) = ListeAdresses.Lire(requete?.Cci, copies.Append(adresse));
            if ((fauteCopies ?? fauteCachees) is string fauteAdresse) return BadRequest(new { message = fauteAdresse });
            foreach (var autre in copies.Concat(cachees))
            {
                if (await bannis.EstBanniAsync(autre, ct))
                {
                    return BadRequest(new { message = $"L'adresse {autre} est bannie : elle ne reçoit plus aucun courriel." });
                }
            }

            var detail = await _modeles.GetDetailAsync(id, ct);
            if (detail is null) return NotFound();

            var faute = VerifierEnvoi(detail);
            if (faute is not null) return BadRequest(new { message = faute });

            // LA CASE « PROMOTION » (décision finale de Min's, 20/11/2026). Décochée (par défaut) : une correspondance, au
            // parent choisi, sans contrôle de consentement ni lien de désinscription. Cochée : UNE OFFRE ENVOYÉE À UN SEUL
            // PARENT OBÉIT À LA MÊME RÈGLE QU'UNE OFFRE ENVOYÉE À TOUS (19/11/2026, retour d'Omar) — elle ne part qu'à un
            // parent inscrit qui a CONSENTI aux offres par email, jamais à une adresse libre ni en copie, et toujours avec
            // son lien de désinscription signé, le pied commercial et les en-têtes `List-Unsubscribe`.
            var promotion = requete?.Promotion == true;

            // « PAIEMENT REFUSÉ » + « PROMOTION » (contrôle d'Ismail, 04/12/2026) : un courriel de service (montant, facture)
            // n'est jamais une offre. Refusé avant tout envoi : décocher « Promotion ».
            if (promotion && SchoolWebApp.Api.Services.Paiement.MailPaiementRefuseService.Emploie(detail.Sujet, detail.Titre, detail.Texte))
            {
                return BadRequest(new
                {
                    code = "refus_avec_promotion",
                    message = "Ce template est un courriel de service (montant, facture à régler) : décochez « Promotion » pour l’envoyer.",
                });
            }

            // `{{lien_desinscription}}` SANS LA CASE : un modèle d'offre envoyé comme une correspondance. Refusé, comme pour
            // la diffusion à tous : cocher « Promotion » ou retirer la variable.
            // SÉCURITÉ RETIRÉE (Camara, 06/12/2026, averti du risque juridique : une offre peut partir à des parents qui ont refusé les offres) : sans la case, `{{lien_desinscription}}` n'est plus refusé (voir le lien posé plus bas).

            // LE CODE PROMO (Min's, 05/12/2026) : lu dans la table CodePromo avant tout envoi. Ce parent l'a déjà utilisé,
            // il est réservé à un autre parent ou ce parent est abonné à une formule hors du code : refusé, rien ne part.
            Dictionary<string, ValeurVariable>? promo = null;
            // LE BLOC MIS EN VALEUR (Min's 4605) : un code choisi passe par le même chemin (refus, exclusion du parent).
            var typeBloc = SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Type(detail, true);
            var avecBloc = SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Actif(requete?.CodePromo, typeBloc, detail.Sujet, detail.Titre, detail.Texte);
            if (avecBloc || SchoolWebApp.Api.Services.Paiement.CodePromoMail.Emploie(detail.Sujet, detail.Titre, detail.Texte))
            {
                string? refusPromo;
                SchoolWebApp.Domain.Models.CodePromoInfo? codeLu;
                (promo, refusPromo, codeLu) = await VariablesCodePromoAsync(codesPromo, requete?.CodePromo, ct);
                if (refusPromo is not null) return BadRequest(new { code = "code_promo_refuse", message = refusPromo });

                var destinatairePromo = await parents.GetParentByMailAsync(adresse);
                if (destinatairePromo is null)
                {
                    if (codeLu!.Portee == SchoolWebApp.Domain.Models.PorteeCodePromo.Parent)
                        return BadRequest(new { code = "code_promo_refuse", message = $"Le code promo « {codeLu.Code} » est réservé à un parent précis : choisissez l’adresse de ce parent dans la liste." });
                }
                else if (await codesPromo!.ExclusionAsync(codeLu!, destinatairePromo.Id, ct) is { } exclusion)
                {
                    return BadRequest(new { code = "code_promo_refuse", message = $"Ce parent ne peut pas recevoir le code promo « {codeLu.Code} » : {exclusion}." });
                }
            }

            // LE PARRAINAGE (Min's, 05/12/2026) : réglages lus maintenant (éteint = refusé) ; `{{code_parrain}}` = le code du
            // parent de cette adresse, créé s'il n'en a pas — juste avant l'envoi, une fois tous les refus passés.
            Dictionary<string, ValeurVariable>? reductionsParrainage = null;
            Parent? parrain = null;
            if (SchoolWebApp.Api.Services.Paiement.ParrainageMail.Emploie(detail.Sujet, detail.Titre, detail.Texte))
            {
                string? refusParrainage;
                (reductionsParrainage, refusParrainage) = await VariablesParrainageAsync(parrainage, ct);
                if (refusParrainage is not null)
                    return BadRequest(new { code = SchoolWebApp.Api.Services.Paiement.ParrainageMail.CodeRefus, message = refusParrainage });

                if (SchoolWebApp.Api.Services.Paiement.ParrainageMail.EmploieLeCode(detail.Sujet, detail.Titre, detail.Texte))
                {
                    if (codesParrainage is null)
                        return BadRequest(new { code = SchoolWebApp.Api.Services.Paiement.ParrainageMail.CodeRefus, message = "Les codes de parrainage ne sont pas disponibles sur ce serveur." });

                    parrain = await parents.GetParentByMailAsync(adresse);
                    if (parrain is null)
                        return BadRequest(new { code = SchoolWebApp.Api.Services.Paiement.ParrainageMail.CodeRefus, message = SchoolWebApp.Api.Services.Paiement.ParrainageMail.RefusParentInconnu });
                }
            }

            var categorie = CategorieEnvoiIndividuel(promotion);
            var commerciale = CategorieDesabonnement.EstCommerciale(categorie);
            var variables = new Dictionary<string, ValeurVariable> { ["prenom"] = new(string.Empty) };
            string? mentionPied = null;
            IReadOnlyDictionary<string, string>? enTetes = null;

            if (commerciale)
            {
                var (consentant, refus) = await ControlerEnvoiCommercialAsync(adresse, copies, cachees, categorie!, envois, jetons, ct);
                if (consentant is null)
                {
                    _logger.LogWarning("Template {Id} (offre) : envoi individuel refuse ({Raison}).", id, refus);
                    return BadRequest(new { code = "offre_sans_consentement", message = refus });
                }

                var lien = jetons.Lien(consentant.ParentId, categorie!);
                variables["prenom"] = new(DiffusionService.PrenomAffiche(consentant.Prenom));
                DiffusionService.AjouterLienDesinscription(variables, lien);
                mentionPied = _diffusion.ComposerMentionPied(lien, categorie);
                enTetes = jetons.EnTetes(consentant.ParentId, categorie!);
            }
            else
            {
                // « BONJOUR + PRÉNOM » (Min's, 04/12/2026) : l'adresse d'un parent inscrit (bouton « Mail » ou saisie) donne
                // SON prénom ; une adresse hors parents ou un prénom absent : la variable disparaît proprement (« Bonjour, »).
                variables["prenom"] = new(await PrenomDuParentAsync(parents, adresse));

                // `{{lien_desinscription}}` hors offre : un vrai lien de désinscription pour un parent inscrit qui en a un
                // dans le texte (Camara, 06/12/2026) ; sinon la variable disparaît (mieux vaut un blanc que le marqueur brut).
                foreach (var cle in DiffusionService.ClesLienDesinscription) variables[cle] = new(string.Empty);
                if (jetons.Disponible && DiffusionService.ContientLienDesinscription(detail.Sujet, detail.Titre, detail.Texte)
                    && await parents.GetParentByMailAsync(adresse) is { } parentDuLien)
                {
                    DiffusionService.AjouterLienDesinscription(
                        variables, jetons.Lien(parentDuLien.Id, CategorieDesabonnement.Diffusion));
                }
            }

            // « PAIEMENT REFUSÉ » À LA MAIN (Min's, 04/12/2026) : les 8 variables du courriel automatique, pour CE parent.
            string? avertissement = null;
            int? parentRefus = null;
            if (!commerciale)
            {
                var (lues, refusAdresse) = await VariablesRefusAsync(detail, adresse, parents, mailRefus, ct);
                if (refusAdresse is not null) return BadRequest(new { code = "parent_inconnu", message = refusAdresse });
                if (lues is not null)
                {
                    var prenom = variables["prenom"];
                    foreach (var (cle, valeur) in lues.Variables) variables[cle] = valeur;
                    variables["prenom"] = prenom;
                    avertissement = lues.Avertissement;
                    parentRefus = lues.ParentId;
                }
            }

            if (promo is not null) foreach (var (cle, valeur) in promo) variables[cle] = valeur;
            if (reductionsParrainage is not null) foreach (var (cle, valeur) in reductionsParrainage) variables[cle] = valeur;
            if (parrain is not null)
            {
                variables[SchoolWebApp.Api.Services.Paiement.ParrainageMail.CleCode] =
                    new(await codesParrainage!.CodeDeParrainageAsync(parrain.Id, parrain.Prenom ?? string.Empty, ct));
            }

            var courriel = _composeur.Composer(
                detail,
                await _modeles.GetPiecesAsync(id, ct),
                variables,
                mentionPied);

            var valeurs = new Dictionary<string, string>(courriel.Valeurs)
            {
                ["signature"] = boite.Signature,
            };
            if (avecBloc) SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Inserer(
                valeurs, SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Composer(typeBloc, promo!, Site()));

            var resultat = await email.DiffuserAsync(
                new[] { adresse }, courriel.Sujet, "diffusion", valeurs,
                courriel.Images, courriel.Documents, ct: ct, expediteur: boite.Expediteur,
                copies: copies, copiesCachees: cachees, enTetes: enTetes);

            if (resultat.Envoyes == 0)
            {
                return StatusCode(502, new { message = "Le message n'a pas pu être envoyé." });
            }

            // L'adresse n'est pas recopiée dans le résultat affiché : la liste
            // des templates n'a pas à devenir un carnet d'adresses.
            await _modeles.NoterEnvoiAsync(id, DateTime.UtcNow, promotion ? "Promotion envoyée à un parent" : "Envoyé à un parent", ct);

            // LE BADGE « MAIL ENVOYÉ » (Camara, 04/12/2026) : un template « Paiement refusé » envoyé à la main compte comme
            // le courriel automatique — noté au même journal, la ligne du parent passe à « Mail envoyé ».
            if (parentRefus is { } parentNote)
            {
                var reservation = await envois.ReserverAsync(
                    CodeModeleMail.PrelevementRefuse, parentNote, $"manuel:{DateTime.UtcNow:yyyyMMddHHmmssfff}", DateTime.UtcNow, ct);
                if (reservation is { } ligneJournal) await envois.MarquerAsync(ligneJournal, StatutEnvoiAutomatique.Envoye, ct);
            }

            // Une copie dans « Messages envoyés » de sa boîte (17/10/2026).
            var copieDeposee = await boite.Boite.DeposerCopieAsync(
                adresse, courriel.Sujet, await email.ComposerAsync(courriel.Sujet, "diffusion", valeurs),
                courriel.Images, courriel.Documents, ct, copies, cachees);

            _logger.LogInformation(
                "Template {Id} envoye a un parent : « {Sujet} ».", id, courriel.Sujet);

            // EN DÉVELOPPEMENT, LE DÉTOUR SE DIT : le message est parti vers
            // l'adresse de redirection, pas vers ce parent.
            return Ok(new { message = "Message envoyé.", redirection = _options.RedirectionDev, copieDeposee, avertissement });
        }

        // ------------------------------------------------------------ outils

        /// <summary>
        /// LE TEMPLATE « PAIEMENT REFUSÉ » ENVOYÉ À LA MAIN (Min's, 04/12/2026) : s'il emploie les variables du courriel
        /// automatique, elles se remplissent pour le parent de cette adresse — par le MÊME code que l'automatique
        /// (`MailPaiementRefuseService`), avec sa dernière facture Stripe ouverte. Null : le template ne les emploie pas.
        /// `Refus` : l'adresse n'est pas celle d'un parent inscrit (rien à remplir, on n'envoie pas de boutons vides).
        /// </summary>
        private static async Task<(VariablesRefusParent? Resultat, string? Refus)> VariablesRefusAsync(
            ModeleMailDetail detail, string? adresse,
            IParentRepository parents, SchoolWebApp.Api.Services.Paiement.IMailPaiementRefuseService refus,
            CancellationToken ct)
        {
            if (!SchoolWebApp.Api.Services.Paiement.MailPaiementRefuseService.Emploie(detail.Sujet, detail.Titre, detail.Texte))
            {
                return (null, null);
            }

            var parent = string.IsNullOrWhiteSpace(adresse) ? null : await parents.GetParentByMailAsync(adresse.Trim());
            if (parent is null)
            {
                return (null, "Ce template remplit le montant et le lien de paiement d’un parent inscrit : "
                              + "choisissez l’adresse d’un parent de la liste.");
            }

            var lues = await refus.VariablesPourParentAsync(parent, ct);
            return (new VariablesRefusParent(lues.Variables, lues.Avertissement, parent.Id), null);
        }

        /// <summary>Les variables du code promo, ou le refus (service absent = refus, jamais un envoi aux variables brutes).</summary>
        private static async Task<(Dictionary<string, ValeurVariable>? Variables, string? Refus, SchoolWebApp.Domain.Models.CodePromoInfo? Code)> VariablesCodePromoAsync(
            SchoolWebApp.Api.Services.Paiement.ICodePromoMail? codesPromo, string? code, CancellationToken ct) =>
            codesPromo is null
                ? (null, "La vérification des codes promo n’est pas disponible sur ce serveur.", null)
                : await codesPromo.VariablesAsync(code, ct);

        /// <summary>Les deux pourcentages du parrainage, ou le refus (service absent ou parrainage éteint).</summary>
        private static async Task<(Dictionary<string, ValeurVariable>? Variables, string? Refus)> VariablesParrainageAsync(
            SchoolWebApp.Api.Services.Paiement.ICodesPromoService? parrainage, CancellationToken ct) =>
            parrainage is null
                ? (null, "La lecture des réglages du parrainage n’est pas disponible sur ce serveur.")
                : SchoolWebApp.Api.Services.Paiement.ParrainageMail.Reductions(await parrainage.ReglagesAsync(ct));

        /// <summary>Le prénom (nettoyé) du parent inscrit à cette adresse ; vide s'il n'y en a pas.</summary>
        private static async Task<string> PrenomDuParentAsync(IParentRepository parents, string? adresse)
        {
            if (string.IsNullOrWhiteSpace(adresse)) return string.Empty;
            var parent = await parents.GetParentByMailAsync(adresse.Trim());
            return DiffusionService.PrenomAffiche(parent?.Prenom);
        }

        private sealed record VariablesRefusParent(Dictionary<string, ValeurVariable> Variables, string? Avertissement, int ParentId);

        /// <summary>Un bandeau en tête de l'APERÇU seulement (jamais dans le courriel envoyé).</summary>
        private static string AvecBandeau(string html, string message)
        {
            var bandeau = "<div style=\"background:#fff4e5;border:2px solid #f0a020;color:#5a3a00;padding:12px 16px;"
                          + "font:600 14px/1.4 Arial,sans-serif;margin:0 0 12px\">⚠ Aperçu admin : "
                          + System.Net.WebUtility.HtmlEncode(message) + "</div>";
            var corps = System.Text.RegularExpressions.Regex.Match(html, "<body[^>]*>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return corps.Success ? html.Insert(corps.Index + corps.Length, bandeau) : bandeau + html;
        }

        private string Site() => (_options.UrlSite ?? "https://mimia.fr").TrimEnd('/');

        /// <summary>Des valeurs vraisemblables pour l'aperçu : « Bonjour Camille, ».</summary>
        private IReadOnlyDictionary<string, ValeurVariable> Exemples()
        {
            var site = Site();
            var maintenant = HeureFrance.Locale(DateTime.UtcNow);

            return new Dictionary<string, ValeurVariable>
            {
                ["prenom"] = new("Camille"),
                ["prenomEnfant"] = new("Léo"),
                ["dateDebut"] = new(maintenant.AddDays(-7).ToString("d MMMM", Francais)),
                ["dateFinEssai"] = new(maintenant.AddDays(1).ToString("dddd d MMMM", Francais)),
                ["lienTarifs"] = new("voir les formules", $"{site}/tarifs"),
                ["lienAvis"] = new("donner mon avis", $"{site}{EnvoisAutomatiquesService.CheminAvis}"),
                ["lienSupport"] = SchoolWebApp.Api.Services.Paiement.MailEssaiTempsEpuiseService.LienSupport,

                // Le courriel « Paiement refusé » (04/12/2026).
                ["formule"] = new("Solo"),
                ["montant"] = new("29,90 €"),
                ["dateRefus"] = new(maintenant.ToString("dd/MM/yyyy", Francais)),
                ["situation"] = new("Les séances de vos enfants sont suspendues jusqu’au règlement. Dès que le paiement "
                                    + "passe, elles reprennent aussitôt, avec les heures du nouveau mois."),
                ["prochaineTentative"] = new($"Une nouvelle tentative de prélèvement aura lieu automatiquement le "
                                             + $"{maintenant.AddDays(3):dd/MM/yyyy} ; si elle passe, tout reprend de soi-même."),
                ["lienReglement"] = new("régler maintenant", $"{site}/profil?onglet=forfait"),
                ["lienForfait"] = new("Mon compte › Forfait", SchoolWebApp.Api.Services.Paiement.MailPaiementRefuseService.LienForfait(site)),

                // Le courriel « 1 h cadeau » (07/12/2026).
                ["finPeriode"] = new(maintenant.AddDays(20).ToString("dd/MM", Francais)),
                ["lienCours"] = new("Lancer un cours", SchoolWebApp.Api.Services.CadeauAvisService.LienCours),

                // Le courriel « Parrainage récompensé » (05/12/2026).
                ["reduction"] = new("10 %"),
                ["reductionTotale"] = new("20 %"),
                ["quandReduction"] = new("sur votre prochaine facture"),
                ["filleuls"] = new("2"),
                ["codeParrainage"] = new("CAMILLE-7K2M"),
                ["lienParrainage"] = new("Mon compte › Parrainage", SchoolWebApp.Api.Services.Paiement.CodesPromoService.LienParrainage(site)),
            };
        }

        /// <summary>Les variables qu'un template peut employer, pour la légende de l'écran.</summary>
        private static IReadOnlyList<object> Variables(string nature, string? code)
        {
            static object V(string cle, string description) => new { cle, description };

            // `{{lien_desinscription}}` (19/11/2026) : le lien signé propre au parent, pour un courriel qui a une
            // catégorie de désabonnement. Le pied le porte déjà ; la variable le place aussi dans le texte.
            var desinscription = V("lien_desinscription", "Le lien pour se désinscrire (déjà présent en pied du courriel)");
            var promotionSeulement = V("lien_desinscription", "Le lien pour se désinscrire — seulement si « Promotion » est cochée");

            if (nature == NatureModeleMail.Diffusion)
            {
                // Pour un template, le lien n'existe que dans une promotion (case « Promotion » cochée, 20/11/2026).
                return
                [
                    V("prenom", "Le prénom du parent"), promotionSeulement,

                    // LE CODE PROMO (05/12/2026) : lu dans la table CodePromo (Admin › Codes promo) à partir du champ « Code promo ».
                    V("code_promo", "Le code promo choisi à l'envoi (Admin › Codes promo)"),
                    V("remise", "La réduction du code : « 20 % »"),
                    V("duree_remise", "« sur le premier mois », « pendant 3 mois » ou « tant que l’abonnement dure »"),
                    V("validite_code", "« , valable jusqu’au 31 décembre 2026 inclus » (virgule en tête, collée au mot d'avant), ou rien si le code n'expire pas"),

                    // LE PARRAINAGE (05/12/2026) : le code du destinataire (créé s'il n'en a pas) et les réglages du moment.
                    V("code_parrain", "Le code de parrainage du parent (créé à l'envoi s'il n'en a pas)"),
                    V("reduction_parrain", "La réduction du parrain, réglée dans Codes promo › Parrainage : « 15 % »"),
                    V("reduction_filleul", "La réduction du filleul, réglée dans Codes promo › Parrainage : « 10 % »"),
                ];
            }

            return code switch
            {
                CodeModeleMail.Bilans =>
                    [V("prenomEnfant", "Le prénom de l’enfant"), V("dateDebut", "Le premier jour de la semaine du bilan")],
                CodeModeleMail.FinEssai =>
                    [V("prenom", "Le prénom du parent"), V("dateFinEssai", "Le jour où l’essai se termine"),
                     V("lienTarifs", "Le lien vers les formules")],
                CodeModeleMail.EssaiTempsEpuise =>
                    [V("prenom", "Le prénom du parent"),
                     V("lienTarifs", "Le lien vers les formules — en bouton : [[Voir les formules]]({{lienTarifs}})"),
                     V("lienSupport", "support@mimia.fr, cliquable")],
                CodeModeleMail.AvisEssai or CodeModeleMail.AvisGeneral =>
                    [V("prenom", "Le prénom du parent"), V("lienAvis", "Le lien pour donner son avis"), desinscription],
                CodeModeleMail.PrelevementRefuse =>
                    [V("prenom", "Le prénom du parent"), V("formule", "Sa formule (Solo, Duo…)"),
                     V("montant", "Le montant refusé (« 29,90 € »)"), V("dateRefus", "Le jour du refus"),
                     V("situation", "Ce qui se passe pour les séances : suspendues, ou ouvertes jusqu’à une date"),
                     V("prochaineTentative", "Quand Stripe réessaiera le prélèvement"),
                     V("lienReglement", "Le lien pour régler la facture — en bouton : [[Régler maintenant]]({{lienReglement}})"),
                     V("lienForfait", "Le lien vers l’onglet Forfait du parent (connexion d’abord s’il le faut), où l’on change de carte — en bouton : [[Mettre ma carte à jour]]({{lienForfait}})")],
                CodeModeleMail.AvisCadeau =>
                    [V("prenom", "Le prénom du parent"),
                     V("finPeriode", "Le dernier jour (JJ/MM) de sa période en cours, jusqu’auquel l’heure offerte est utilisable"),
                     V("lienCours", "Le lien de connexion vers ses enfants — en bouton : [[Lancer un cours]]({{lienCours}})")],
                CodeModeleMail.ParrainageRecompense =>
                    [V("prenom", "Le prénom du parrain"),
                     V("reduction", "La réduction gagnée avec ce filleul (« 10 % »)"),
                     V("reductionTotale", "Toutes ses réductions en attente, cumulées (« 20 % » ; au-delà de 100 %, le reste passe sur la facture suivante)"),
                     V("quandReduction", "« sur votre prochaine facture », ou « dès que vous reprendrez un abonnement » s’il n’en a plus"),
                     V("filleuls", "Le nombre de parents qu’il a parrainés"),
                     V("codeParrainage", "Son code de parrainage, à partager encore"),
                     V("lienParrainage", "Le lien vers son onglet Parrainage (connexion d’abord s’il le faut) — en bouton : [[Voir mes parrainages]]({{lienParrainage}})"),
                     V("lienForfait", "Le lien vers son onglet Forfait — en bouton : [[Voir mon forfait]]({{lienForfait}})")],

                // Un courriel créé depuis l'écran (sans code) : le lien seulement avec sa case « Promotion » (20/11/2026).
                null => [V("prenom", "Le prénom du parent"), promotionSeulement],
                _ => [V("prenom", "Le prénom du parent"), desinscription],
            };
        }

        /// <summary>
        /// La catégorie d'une diffusion à tous selon son mode (20/11/2026) : case « Promotion » cochée (`offres`), c'est
        /// commercial ; décochée, une information, sans catégorie (à tous, sans lien).
        /// </summary>
        private static string? CategorieDiffusion(string? mode) =>
            mode == ModeDiffusion.Offres ? CategorieDesabonnement.Diffusion : null;

        /// <summary>
        /// La catégorie d'un template envoyé à UN parent (20/11/2026) : case « Promotion » cochée, il suit la règle des
        /// offres ; décochée, c'est une correspondance, sans catégorie.
        /// </summary>
        public static string? CategorieEnvoiIndividuel(bool promotion) =>
            promotion ? CategorieDesabonnement.Diffusion : null;

        /// <summary>
        /// L'ENVOI INDIVIDUEL D'UNE OFFRE (19/11/2026, retour d'Omar) : le parent consentant à qui elle peut partir, ou la
        /// raison du refus. Refusé sans clé de désinscription (pas de lien, pas d'offre — comme la diffusion), avec des
        /// copies (elles iraient à des adresses dont personne n'a vérifié le consentement), et pour toute adresse qui
        /// n'est pas celle d'un parent ayant consenti (adresse libre, parent non consentant, adresse bannie).
        /// </summary>
        public static async Task<(DestinataireAutomatique? Parent, string? Refus)> ControlerEnvoiCommercialAsync(
            string adresse,
            IReadOnlyCollection<string> copies,
            IReadOnlyCollection<string> cachees,
            string categorie,
            IEnvoiAutomatiqueRepository envois,
            IJetonDesabonnement jetons,
            CancellationToken ct)
        {
            if (!jetons.Disponible)
            {
                return (null, "Clé de désabonnement absente (Courrier:CleDesabonnement) : une offre ne part pas sans lien de désinscription.");
            }

            if (copies.Count + cachees.Count > 0)
            {
                return (null, "Une promotion part au seul parent destinataire, sans copie ni copie cachée.");
            }

            var parent = await envois.GetDestinataireParMailAsync(adresse, categorie, ct);
            return parent is null
                ? (null, "Une promotion ne part qu’à un parent inscrit qui a accepté les offres et nouveautés par e-mail, et "
                         + "cette adresse ne correspond à aucun parent consentant. Pour une réponse personnelle, décochez "
                         + "« Promotion ».")
                : (parent, null);
        }

        /// <summary>
        /// Le mode d'une diffusion à tous (`ModeDiffusion`) : absent → le « Message de diffusion » (information, à tous) ;
        /// inconnu → refus. Aucune case à cocher (décision de Min's, 20/11/2026).
        /// </summary>
        public static string? VerifierModeDiffusion(string? mode, out string modeLu)
        {
            modeLu = ModeDiffusion.Lire(mode) ?? string.Empty;
            return modeLu.Length == 0 ? "Mode d'envoi inconnu." : null;
        }

        /// <summary>
        /// Les groupes de parents demandés (« a,b,formule:SOLO »), normalisés. Un groupe fixe inconnu est refusé : une
        /// faute de frappe ne doit pas élargir ni vider un envoi en silence. Une formule inconnue, elle, ne compte
        /// simplement personne.
        /// </summary>
        public static string? VerifierSegments(string? segments, out IReadOnlyList<string> groupes)
        {
            groupes = SegmentDiffusion.Lire(segments);
            var inconnu = groupes.FirstOrDefault(g =>
                SegmentDiffusion.CodeFormule(g) is null && !SegmentDiffusion.Fixes.Any(f => f.Code == g));
            return inconnu is null ? null : $"Groupe de parents inconnu : {inconnu}.";
        }

        private static string? VerifierEnvoi(ModeleMailDetail detail)
        {
            if (detail.Nature != NatureModeleMail.Diffusion)
            {
                return "Un courriel automatique part tout seul, à l'heure programmée.";
            }

            return string.IsNullOrWhiteSpace(detail.Sujet) || string.IsNullOrWhiteSpace(detail.Texte)
                ? "L'objet et le message sont obligatoires."
                : null;
        }

        private static string? VerifierContenu(
            string? sujet, string? titre, string? texte, string? nom, string? description)
        {
            if ((sujet?.Length ?? 0) > 150) return "L'objet dépasse 150 caractères.";
            if ((titre?.Length ?? 0) > 150) return "Le titre dépasse 150 caractères.";
            if (HtmlComplet.Est(texte))
            {
                if (texte!.Length > LongueurHtmlMax) return "Le HTML dépasse 100 000 caractères.";
            }
            else if ((texte?.Length ?? 0) > LongueurTexteMax) return "Le message dépasse 20 000 caractères.";
            if ((nom?.Trim().Length ?? 0) > 120) return "Le nom du template dépasse 120 caractères.";
            if ((description?.Trim().Length ?? 0) > 500) return "La description dépasse 500 caractères.";

            return null;
        }

        /// <summary>Le thème (12/12/2026) : 60 caractères au plus (colonne nvarchar(60)).</summary>
        private static string? VerifierTheme(string? theme) =>
            (theme?.Trim().Length ?? 0) > 60 ? "Le thème dépasse 60 caractères." : null;

        /// <summary>
        /// Lit un fichier reçu et vérifie qu'on peut le mettre dans un courriel.
        ///
        /// UNE IMAGE EST VÉRIFIÉE PAR SES PREMIERS OCTETS, pas seulement par le
        /// type annoncé : ce type vient du navigateur, qui le déduit de
        /// l'extension. Un fichier renommé en `.png` passerait sinon, et la
        /// messagerie du parent afficherait un cadre cassé.
        /// </summary>
        private static async Task<(NouvellePieceMail? Piece, string? Erreur)> LireAsync(
            IFormFile fichier, string genre, CancellationToken ct)
        {
            if (fichier.Length == 0) return (null, null);

            var nom = Path.GetFileName(fichier.FileName);

            if (fichier.Length > PoidsMax)
            {
                return (null, $"« {nom} » dépasse 5 Mo.");
            }

            if (genre == GenrePieceMail.Document
                && ExtensionsRefusees.Contains(Path.GetExtension(nom), StringComparer.OrdinalIgnoreCase))
            {
                return (null, $"« {nom} » ne peut pas être joint : ce type de fichier est bloqué par les messageries.");
            }

            using var flux = new MemoryStream();
            await fichier.CopyToAsync(flux, ct);
            var octets = flux.ToArray();

            var typeMime = string.IsNullOrWhiteSpace(fichier.ContentType)
                ? "application/octet-stream"
                : fichier.ContentType;

            if (genre == GenrePieceMail.Image
                && (!ImagesAcceptees.Contains(typeMime, StringComparer.OrdinalIgnoreCase) || !EstUneImage(octets)))
            {
                return (null, $"« {nom} » n'est pas une image JPEG, PNG, WebP ou GIF.");
            }

            return (new NouvellePieceMail(nom, typeMime, octets), null);
        }

        private static bool EstUneImage(byte[] o) =>
            (o.Length > 3 && o[0] == 0xFF && o[1] == 0xD8 && o[2] == 0xFF)
            || (o.Length > 8 && o[0] == 0x89 && o[1] == 0x50 && o[2] == 0x4E && o[3] == 0x47)
            || (o.Length > 6 && o[0] == 0x47 && o[1] == 0x49 && o[2] == 0x46 && o[3] == 0x38)
            || (o.Length > 12 && o[0] == 0x52 && o[1] == 0x49 && o[2] == 0x46 && o[3] == 0x46
                && o[8] == 0x57 && o[9] == 0x45 && o[10] == 0x42 && o[11] == 0x50);

        private static string Tronquer(string texte, int longueur)
        {
            var propre = texte.Trim();
            return propre.Length <= longueur ? propre : propre[..longueur];
        }

        /// <summary>
        /// Les dates partent marquées UTC. Lues sans fuseau par EF, elles
        /// seraient prises pour des heures locales par le navigateur, et
        /// « Enregistré à 14:32 » s'afficherait décalé de deux heures.
        /// </summary>
        private static DateTime? Utc(DateTime? date) =>
            date is null ? null : DateTime.SpecifyKind(date.Value, DateTimeKind.Utc);

        /// <summary>
        /// Un courriel automatique sans règle d'envoi : programmable par cible,
        /// mais dont la cible n'est pas encore choisie (17/10/2026).
        /// </summary>
        private static bool SansRegle(ModeleMailResume m) =>
            m.Nature == NatureModeleMail.Automatique && CodeModeleMail.EnvoiParCible(m.Code)
            && !CibleEnvoi.EstConnue(m.Cible);

        /// <summary>Un courriel automatique dont on choisit à qui il part.</summary>
        private static bool ParCible(ModeleMailResume m) =>
            m.Nature == NatureModeleMail.Automatique && CodeModeleMail.EnvoiParCible(m.Code);

        /// <summary>Les cibles de la liste déroulante, pour un courriel par cible.</summary>
        private static object? Cibles(ModeleMailResume m) =>
            ParCible(m) ? CibleEnvoi.Options.Select(o => new { code = o.Code, libelle = o.Libelle }) : null;

        /// <summary>Programmé et doté d'une règle d'envoi : il a une prochaine date.</summary>
        private static DateTime? Prochaine(ModeleMailResume m) =>
            m.Nature == NatureModeleMail.Automatique && !SansRegle(m) && !CodeModeleMail.SurEvenement(m.Code)
                ? Utc(Planification.ProchaineExecution(
                    RegleEnvoi.De(m), m.Actif, m.DerniereOccurrence, DateTime.UtcNow))
                : null;

        private static object DecrireResume(ModeleMailResume m) => new
        {
            m.Id,
            m.Nature,
            m.Code,
            m.Nom,
            m.Description,
            m.Theme,
            m.Sujet,
            m.Frequence,
            heure = m.HeureEnvoi?.ToString("HH:mm"),
            m.JourSemaine,
            m.JourMois,
            m.Cible,
            m.Promotion,
            m.Actif,
            reglesADefinir = SansRegle(m),
            parCible = ParCible(m),
            surEvenement = CodeModeleMail.SurEvenement(m.Code),
            supprimable = !CodeModeleMail.EstRelieAUnEnvoi(m.Code),
            prochaineExecution = Prochaine(m),
            dernierEnvoiLe = Utc(m.DernierEnvoiLe),
            m.DernierResultat,
            dateCreation = Utc(m.DateCreation),
            dateModification = Utc(m.DateModification),
            m.NombreImages,
            m.NombreDocuments,
            m.PoidsTotal,
        };

        private static object DecrireDetail(ModeleMailDetail d) => new
        {
            d.Id,
            d.Nature,
            d.Code,
            d.Nom,
            d.Description,
            d.Theme,
            d.CodePromo,
            d.Sujet,
            d.Titre,
            d.Texte,
            d.Frequence,
            heure = d.HeureEnvoi?.ToString("HH:mm"),
            d.JourSemaine,
            d.JourMois,
            d.Cible,
            d.Promotion,
            d.Actif,
            reglesADefinir = SansRegle(d),
            parCible = ParCible(d),
            cibles = Cibles(d),
            destinatairesFixes = CodeModeleMail.DestinatairesFixes(d.Code),
            surEvenement = CodeModeleMail.SurEvenement(d.Code),
            restrictionParGroupes = CodeModeleMail.SeRestreintParGroupes(d.Code),
            groupesRestriction = CodeModeleMail.SeRestreintParGroupes(d.Code) ? SegmentDiffusion.Lire(d.Cible) : null,
            supprimable = !CodeModeleMail.EstRelieAUnEnvoi(d.Code),
            prochaineExecution = Prochaine(d),
            dernierEnvoiLe = Utc(d.DernierEnvoiLe),
            d.DernierResultat,
            dateCreation = Utc(d.DateCreation),
            dateModification = Utc(d.DateModification),
            d.NombreImages,
            d.NombreDocuments,
            d.PoidsTotal,
            images = d.Images.Select(DecrirePiece),
            documents = d.Documents.Select(DecrirePiece),
            variables = Variables(d.Nature, d.Code),
        };

        private static object DecrirePiece(PieceModeleMailInfo p) => new
        {
            p.Id,
            p.Genre,
            p.Rang,
            p.NomFichier,
            p.TypeMime,
            p.Taille,
        };

        public class ContenuRequest
        {
            public string? Nom { get; set; }

            public string? Description { get; set; }

            public string? Sujet { get; set; }

            public string? Titre { get; set; }

            public string? Texte { get; set; }

            /// <summary>Le code promo choisi (05/12/2026) ; vide = aucun ; absent = inchangé.</summary>
            public string? CodePromo { get; set; }

            /// <summary>Le thème (12/12/2026) ; vide = « Autres » ; absent = inchangé.</summary>
            public string? Theme { get; set; }
        }

        /// <summary>Un code promo à ranger : lettres, chiffres, tiret, 40 au plus ; sinon rien (il est revérifié à l'envoi).</summary>
        public static string? CodePromoValide(string? code)
        {
            var texte = (code ?? string.Empty).Trim();
            return texte.Length is > 0 and <= 40 && System.Text.RegularExpressions.Regex.IsMatch(texte, "^[A-Za-z0-9_-]+$")
                ? texte.ToUpperInvariant()
                : null;
        }

        public class EnvoiParentRequest
        {
            public string? Destinataire { get; set; }

            /// <summary>Les copies et copies cachées (19/10/2026).</summary>
            public List<string>? Cc { get; set; }

            public List<string>? Cci { get; set; }

            /// <summary>La case « Promotion » (20/11/2026) : une offre, au seul parent qui a accepté les offres.</summary>
            public bool Promotion { get; set; }

            /// <summary>Le code promo de l'appli (Admin › Codes promo, 05/12/2026), pour un template qui emploie {{code_promo}}, {{remise}}…</summary>
            public string? CodePromo { get; set; }
        }

        public class PlanificationRequest
        {
            public bool Actif { get; set; }

            public string? Frequence { get; set; }

            /// <summary>« HH:mm », à l'horloge de Paris.</summary>
            public string? Heure { get; set; }

            public int? JourSemaine { get; set; }

            /// <summary>À qui il part, pour un courriel par cible — voir `CibleEnvoi`.</summary>
            public string? Cible { get; set; }

            /// <summary>
            /// La case « Promotion » d'un courriel créé depuis l'écran (20/11/2026) : une offre, aux seuls parents de la
            /// cible qui ont accepté les offres. Ignorée pour un courriel relié à un code.
            /// </summary>
            public bool Promotion { get; set; }

            public int? JourMois { get; set; }
        }
    }
}
