using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Builders;
using SchoolWebApp.Api.Request;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.PiecesJointes;
using SchoolWebApp.Api.ViewModels;
using Swashbuckle.AspNetCore.Annotations;

namespace SchoolWebApp.Api.Controllers
{
    [ApiController]
    [Authorize]
    [Route("conversations")]
    // Un enfant travaille ici : c'est tout l'objet de sa session.
    [SchoolWebApp.Api.Auth.AutoriseEleve]
    public class ConversationsController : Controller
    {
        private readonly IChatViewModelBuilder _chatBuilder;
        private readonly Workers.ReveilDocuments _reveilDocuments;
        private readonly Services.ScanMobile.JetonsScanMobile _jetonsScan;
        private readonly ILogger<ConversationsController> _logger;

        public ConversationsController(
            IChatViewModelBuilder chatBuilder,
            Workers.ReveilDocuments reveilDocuments,
            Services.ScanMobile.JetonsScanMobile jetonsScan,
            ILogger<ConversationsController> logger)
        {
            _chatBuilder = chatBuilder ?? throw new ArgumentNullException(nameof(chatBuilder));
            _reveilDocuments = reveilDocuments
                ?? throw new ArgumentNullException(nameof(reveilDocuments));
            _jetonsScan = jetonsScan ?? throw new ArgumentNullException(nameof(jetonsScan));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        [HttpGet]
        [SwaggerResponse(200, "Conversations de l'élève.", typeof(IEnumerable<ConversationViewModel>))]
        [SwaggerResponse(404, "Élève inexistant ou n'appartenant pas au parent authentifié.")]
        public async Task<IActionResult> GetConversations([FromQuery] int eleveId)
        {
            try
            {
                var conversations = await _chatBuilder.GetConversationsAsync(eleveId);
                return conversations is null ? NotFound() : Ok(conversations);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la recuperation des conversations.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        [HttpPost]
        [SwaggerResponse(201, "Conversation créée.", typeof(ConversationViewModel))]
        [SwaggerResponse(400, "Élève ou matière invalide.")]
        public async Task<IActionResult> CreerConversation([FromBody] CreerConversationRequest model)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            try
            {
                var conversation = await _chatBuilder.CreerConversationAsync(model);
                if (conversation is null)
                {
                    return BadRequest(new { message = "Élève ou matière invalide." });
                }

                return CreatedAtAction(nameof(GetMessages), new { id = conversation.Id }, conversation);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la creation d'une conversation.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        [HttpGet("{id:int}/messages")]
        [SwaggerResponse(200, "Historique de la conversation.", typeof(IEnumerable<MessageViewModel>))]
        [SwaggerResponse(404, "Conversation inexistante ou n'appartenant pas au parent authentifié.")]
        public async Task<IActionResult> GetMessages(int id)
        {
            try
            {
                var messages = await _chatBuilder.GetMessagesAsync(id);
                return messages is null ? NotFound() : Ok(messages);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la recuperation des messages de {ConversationId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Envoie un message et diffuse la réponse de l'agent en Server-Sent Events.
        ///
        /// Format du flux :
        ///   data: {"type":"delta","texte":"..."}
        ///   data: {"type":"fin"}
        ///   data: {"type":"erreur","message":"..."}
        ///
        /// C'est un POST : le front consomme le flux via fetch + ReadableStream,
        /// pas via EventSource (qui ne sait faire que du GET).
        /// </summary>
        [HttpPost("{id:int}/messages")]
        [SwaggerResponse(200, "Flux SSE de la réponse.")]
        [SwaggerResponse(404, "Conversation inexistante ou n'appartenant pas au parent authentifié.")]
        public async Task EnvoyerMessage(int id, [FromBody] EnvoyerMessageRequest model)
        {
            PreparerFluxSse();

            // Un tour vide reste refusé — mais un document SANS texte est un
            // tour plein : l'élève montre sa feuille, c'est un message.
            var pieces = model.Pieces();

            if (!ModelState.IsValid
                || (string.IsNullOrWhiteSpace(model.Contenu) && pieces.Count == 0))
            {
                await EcrireEvenementAsync(new { type = "erreur", message = "Message vide ou invalide." });
                return;
            }

            // Le plafond est aussi vérifié ici, et pas seulement par l'attribut :
            // l'ancien champ et le nouveau se cumulent, et l'attribut ne voit
            // que le nouveau.
            if (pieces.Count > EnvoyerMessageRequest.PiecesMax)
            {
                await EcrireEvenementAsync(new
                {
                    type = "erreur",
                    message = $"Au plus {EnvoyerMessageRequest.PiecesMax} documents par message.",
                });
                return;
            }

            // UN MESSAGE ENVOYÉ DEUX FOIS APRÈS UNE COUPURE (#128) : un nouvel essai du même envoi rejoue la réponse déjà
            // produite (ou attend la fin du premier essai s'il tourne encore) — rien d'enregistré, rien de payé deux
            // fois. Avant le quota : le rejeu ne coûte rien, et le 1er essai a pu consommer la dernière minute.
            //
            // TOUT ce que le finally doit couvrir est déclaré AVANT l'inscription (contrôle d'Ismail, #128) : entre
            // « je suis le premier » et le try, plus aucune instruction ne peut lever, donc jamais d'entrée « en_cours »
            // orpheline qui ferait attendre puis échouer tous les essais suivants.
            var termine = false;
            var texte = new StringBuilder();

            // UNE LECTURE TAPÉE EST JUGÉE AU SERVEUR (signalement #49) : son verdict part AVANT la réponse, pour que la
            // bulle de l'élève dise « Bonne lecture » ou « On réessaie » comme au micro. Seulement si la vérification
            // des syllabes est allumée, comme le jugement du micro (EcouteController). Il part même si la réponse échoue :
            // le message de l'élève est déjà enregistré avec lui.
            var verdict = new VerdictDuTour();
            var verdictEnvoye = false;

            var envoi = EnvoisIdempotents.Valide(model.EnvoiId) ? CleEnvoi(model.EnvoiId!) : null;
            if (envoi is not null)
            {
                // COURSE PERDUE (contrôle d'Ismail, #128) : si le premier essai échoue pendant que DEUX essais l'attendent,
                // un seul gagne la réinscription ; le perdant ne génère JAMAIS sans protection, il revient attendre le
                // gagnant (et rejouera sa réponse). Attente totale bornée par AttenteMaxPremierEssai.
                var limite = DateTime.UtcNow + AttenteMaxPremierEssai;
                Task<EnvoisIdempotents.Reponse?>? premier;
                while ((premier = Envois.Inscrire(id, envoi)) is not null)
                {
                    EnvoisIdempotents.Reponse? dejaProduite;
                    try
                    {
                        dejaProduite = await AttendrePremierEssaiAsync(premier, limite - DateTime.UtcNow);
                    }
                    catch (TimeoutException)
                    {
                        // Toujours en cours : ne surtout pas générer une 2e réponse en parallèle.
                        await EcrireEvenementAsync(new { type = "erreur", message = "La connexion a été interrompue, veuillez réessayer." });
                        return;
                    }
                    catch (OperationCanceledException)
                    {
                        return; // l'élève est parti pendant l'attente
                    }

                    if (dejaProduite is not null)
                    {
                        _logger.LogInformation(
                            "Envoi deja traite : reponse rejouee sans appel au modele (conversation {ConversationId}).", id);
                        await RejouerAsync(dejaProduite);
                        return;
                    }

                    // Le premier essai a échoué : on retente l'inscription (gagnée → on génère ; perdue → on attend le
                    // nouveau premier).
                }
            }

            try
            {
                if (await QuotaEpuiseAsync(id)) return;

                var reglages = HttpContext.RequestServices.GetRequiredService<SchoolWebApp.Domain.Repositories.IReglageRepository>();
                verdict = new VerdictDuTour
                {
                    Juger = model.SonJuste is null
                        && await reglages.EstActifAsync(Services.Voix.RegleVerificationSon.Reglage, Services.Voix.RegleVerificationSon.ActifParDefaut, HttpContext.RequestAborted),
                };

                await foreach (var fragment in _chatBuilder.StreamReponseAsync(
                    id, model.Contenu ?? string.Empty, pieces,
                    model.SecondesRestantes, model.VitesseEcoute, model.SonJuste,
                    HttpContext.RequestAborted, model.FigureIncomprise, verdict, model.DitAuMicro == true))
                {
                    if (verdict.Pose && !verdictEnvoye)
                    {
                        verdictEnvoye = true;
                        await EcrireEvenementAsync(new { type = "verdict", sonJuste = verdict.SonJuste, contenu = verdict.Contenu });
                    }

                    texte.Append(fragment);
                    await EcrireEvenementAsync(new { type = "delta", texte = fragment });
                }

                // La réponse est complète et enregistrée par le builder : un nouvel essai du même envoi la rejouera,
                // même si ce flux-ci ne parvient jamais au navigateur (réseau coupé pendant la génération).
                if (envoi is not null)
                {
                    Envois.Terminer(id, envoi, new EnvoisIdempotents.Reponse(
                        texte.ToString(), verdict.Pose, verdict.SonJuste, verdict.Contenu));
                    termine = true;
                }

                if (verdict.Pose && !verdictEnvoye)
                {
                    await EcrireEvenementAsync(new { type = "verdict", sonJuste = verdict.SonJuste, contenu = verdict.Contenu });
                }

                await EcrireEvenementAsync(new { type = "fin" });
            }
            catch (UnauthorizedAccessException)
            {
                await EcrireEvenementAsync(new { type = "erreur", message = "Conversation introuvable." });
            }
            catch (OperationCanceledException)
            {
                // L'élève a fermé l'onglet : rien à signaler, le message partiel
                // a déjà été persisté côté builder.
                _logger.LogInformation("Flux interrompu par le client (conversation {ConversationId}).", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur pendant le streaming de la conversation {ConversationId}.", id);
                if (verdict.Pose && !verdictEnvoye)
                {
                    await EcrireEvenementAsync(new { type = "verdict", sonJuste = verdict.SonJuste, contenu = verdict.Contenu });
                }

                await EcrireEvenementAsync(new { type = "erreur", message = "Une erreur est survenue, veuillez réessayer." });
            }
            finally
            {
                // Quota refusé, erreur, interruption : rien à rejouer, l'essai suivant générera.
                if (envoi is not null && !termine) Envois.Abandonner(id, envoi);
            }
        }

        /// <summary>
        /// Les envois récents et leur réponse (#128). Une seule instance de l'API : en mémoire, partagé par toutes les
        /// requêtes. Modifiable pour les tests.
        /// </summary>
        internal static EnvoisIdempotents Envois { get; set; } = new();

        /// <summary>
        /// Le premier essai encore en cours est attendu au plus ce temps (le battement garde la connexion vivante) ;
        /// au-delà, ce nouvel essai abandonne sans rien générer : l'écran relira l'historique.
        /// </summary>
        internal static TimeSpan AttenteMaxPremierEssai { get; set; } = TimeSpan.FromSeconds(90);

        /// <summary>L'envoi est rangé sous son auteur : un identifiant d'un autre compte ne rejoue jamais rien.</summary>
        private string? CleEnvoi(string envoiId)
        {
            var auteur = User?.FindFirst("sub")?.Value
                ?? User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? User?.Identity?.Name;
            // [Authorize] + AutoriseEleve sur le contrôleur : la session Élève porte « sub » = compte du parent
            // (AuthentificationEleve). Sans auteur (impossible en pratique), pas de rejeu : jamais de clé partagée.
            return string.IsNullOrWhiteSpace(auteur) ? null : $"{auteur}|{envoiId}";
        }

        /// <summary>Rend la réponse du premier essai, <c>null</c> s'il a échoué ; lève TimeoutException s'il tourne encore.</summary>
        private async Task<EnvoisIdempotents.Reponse?> AttendrePremierEssaiAsync(
            Task<EnvoisIdempotents.Reponse?> premier, TimeSpan reste)
        {
            if (reste <= TimeSpan.Zero) throw new TimeoutException();
            return await premier.WaitAsync(reste, HttpContext.RequestAborted);
        }

        /// <summary>Rejoue une réponse déjà produite, dans le même format qu'un flux ordinaire : verdict, texte, fin.</summary>
        private async Task RejouerAsync(EnvoisIdempotents.Reponse reponse)
        {
            if (reponse.VerdictPose)
            {
                await EcrireEvenementAsync(new { type = "verdict", sonJuste = reponse.SonJuste, contenu = reponse.VerdictContenu });
            }

            if (!string.IsNullOrEmpty(reponse.Texte))
            {
                await EcrireEvenementAsync(new { type = "delta", texte = reponse.Texte });
            }

            await EcrireEvenementAsync(new { type = "fin" });
        }

        /// <summary>
        /// LA RELECTURE AU RETOUR DU RÉSEAU (#128). L'écran demande si le serveur a fini la réponse de cet envoi :
        /// « fini » → il recharge l'historique (aucun appel au modèle) ; « en_cours » → son nouvel essai attendra et
        /// rejouera ; « inconnu » → le message n'est jamais arrivé (ou l'API a redémarré) : nouvel essai normal.
        /// Avant ce point, l'écran comptait les réponses de l'historique, or celui-ci ne renvoie que les 30 derniers
        /// messages : dans une séance longue, la réponse produite pendant la coupure n'était jamais reconnue.
        /// </summary>
        [HttpGet("{id:int}/envois/{envoiId}")]
        [SwaggerResponse(200, "État de l'envoi : fini, en_cours ou inconnu.")]
        public IActionResult EtatEnvoi(int id, string envoiId)
        {
            if (!EnvoisIdempotents.Valide(envoiId)) return BadRequest();

            var cle = CleEnvoi(envoiId);
            if (cle is null) return Ok(new { etat = "inconnu" });

            var etat = Envois.EtatDe(id, cle) switch
            {
                EnvoisIdempotents.Etat.Fini => "fini",
                EnvoisIdempotents.Etat.EnCours => "en_cours",
                _ => "inconnu",
            };
            return Ok(new { etat });
        }

        /// <summary>
        /// Fait parler l'agent en premier, à l'ouverture de la séance.
        /// Ne renvoie rien si la conversation a déjà des messages : l'élève
        /// reprend une séance, il ne débarque pas.
        /// </summary>
        [HttpPost("{id:int}/accueil")]
        [SwaggerResponse(200, "Flux SSE du message d'accueil.")]
        public async Task Accueil(int id, [FromBody] AccueilRequest? model)
        {
            PreparerFluxSse();

            if (await QuotaEpuiseAsync(id)) return;

            try
            {
                await foreach (var fragment in _chatBuilder.StreamAccueilAsync(
                    id, model?.DureeChoisieMinutes, model?.ControleId, model?.Mode, model?.EpreuveCode,
                    HttpContext.RequestAborted, nouvelleSeance: model?.NouvelleSeance == true))
                {
                    await EcrireEvenementAsync(new { type = "delta", texte = fragment });
                }

                await EcrireEvenementAsync(new { type = "fin" });
            }
            catch (UnauthorizedAccessException)
            {
                await EcrireEvenementAsync(new { type = "erreur", message = "Conversation introuvable." });
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Accueil interrompu par le client (conversation {ConversationId}).", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur pendant l'accueil de la conversation {ConversationId}.", id);
                await EcrireEvenementAsync(new { type = "erreur", message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Prise de parole commandée par l'horloge de séance.
        ///
        /// Le minuteur vit dans le navigateur — c'est lui qui sait où en est la
        /// séance. Le serveur ne fait qu'exécuter : il ne connaît ni la durée
        /// choisie ni le moment où l'élève est entré.
        /// </summary>
        /// <param name="type">
        /// `fin-proche` à cinq minutes du terme, `fin` à l'échéance,
        /// `nouvelle-seance` quand l'élève en relance une dans la foulée,
        /// `cloture-proche` et `cloture-forcee` quand un contrôle fait
        /// dépasser l'horaire.
        /// </param>
        [HttpPost("{id:int}/annonce")]
        [SwaggerResponse(200, "Flux SSE de l'annonce.")]
        public async Task Annonce(int id, [FromQuery] string type = "fin-proche")
        {
            PreparerFluxSse();

            var annonce = type switch
            {
                "fin" => TypeAccueil.FinSeance,
                // #120 : la conclusion est déjà dite — seulement les traces, aucun texte.
                "fin-silencieuse" => TypeAccueil.FinSeanceSilencieuse,
                "nouvelle-seance" => TypeAccueil.NouvelleSeance,
                "fin-imminente" => TypeAccueil.FinImminente,
                "cloture-proche" => TypeAccueil.ClotureProche,
                "cloture-forcee" => TypeAccueil.ClotureForcee,
                "copie-attendue" => TypeAccueil.CopieAttendue,
                _ => TypeAccueil.FinProche,
            };

            try
            {
                await foreach (var fragment in _chatBuilder.StreamAnnonceAsync(
                    id, annonce, HttpContext.RequestAborted))
                {
                    await EcrireEvenementAsync(new { type = "delta", texte = fragment });
                }

                await EcrireEvenementAsync(new { type = "fin" });
            }
            catch (UnauthorizedAccessException)
            {
                await EcrireEvenementAsync(new { type = "erreur", message = "Conversation introuvable." });
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Annonce interrompue (conversation {ConversationId}).", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur pendant l'annonce de la conversation {ConversationId}.", id);
                await EcrireEvenementAsync(new { type = "erreur", message = "Une erreur est survenue." });
            }
        }

        /// <summary>
        /// L'élève quitte le cours.
        ///
        /// Sans ce signal, le serveur ne peut que deviner à partir d'un délai
        /// de silence — et se trompe dans les deux sens : il salue un élève qui
        /// a juste rechargé la page, ou reste muet devant un élève qui revient
        /// après une pause de cinq minutes.
        /// </summary>
        /// <summary>
        /// La même sortie, signalée par le navigateur QUI SE FERME.
        ///
        /// POURQUOI UNE SECONDE ROUTE
        /// --------------------------
        /// Un élève ferme son onglet bien plus souvent qu'il ne clique sur
        /// « Quitter le cours ». Le navigateur annule alors toute requête en
        /// vol : `sendBeacon` est le seul envoi qui survive à la fermeture de
        /// la page. Mais il ne permet AUCUN en-tête — donc pas de jeton
        /// d'autorisation, et la route de départ, qui en exige un, ne peut pas
        /// le recevoir.
        ///
        /// POURQUOI L'OUVRIR SANS AUTHENTIFICATION EST ACCEPTABLE
        /// ------------------------------------------------------
        /// Elle ne lit rien et ne rend rien : elle pose une date de sortie sur
        /// une conversation et demande son analyse. Un tiers qui devinerait un
        /// identifiant ne gagnerait aucune donnée — au pire il ferait analyser
        /// une séance un peu plus tôt qu'elle ne l'aurait été, ce que le
        /// balayage périodique fait de toute façon.
        ///
        /// Le gain, lui, est réel : sans ce signal, les séances s'accumulent
        /// jusqu'au balayage et l'analyse arrive une demi-heure plus tard.
        /// </summary>
        [HttpPost("{id:int}/fermeture")]
        [AllowAnonymous]
        [SwaggerResponse(204, "Fermeture enregistrée.")]
        public async Task<IActionResult> Fermeture(int id)
        {
            try
            {
                await _chatBuilder.MarquerFermetureAsync(id);
            }
            catch (Exception ex)
            {
                // Rien ne doit remonter : la page est déjà en train de mourir,
                // personne ne lira cette réponse.
                _logger.LogWarning(ex, "Fermeture non enregistree pour la seance {Id}.", id);
            }

            return NoContent();
        }

        /// <summary>
        /// LE FORFAIT EST ÉPUISÉ EN PLEINE SÉANCE — Camara, le 16/10/2026 :
        /// essai ou formule, le navigateur a coupé la séance à l'échéance. Le
        /// serveur décompte ce qui restait (un rechargement ne doit pas rendre
        /// de temps) et marque la sortie, pour que le compte rendu soit écrit.
        /// </summary>
        [HttpPost("{id:int}/fin-forfait")]
        [SwaggerResponse(204, "Reste décompté, sortie enregistrée.")]
        public async Task<IActionResult> FinForfait(int id)
        {
            try
            {
                await _chatBuilder.TerminerForfaitAsync(id, HttpContext.RequestAborted);
                return NoContent();
            }
            catch (UnauthorizedAccessException)
            {
                return NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur a la fin de forfait de la conversation {ConversationId}.", id);
                return NoContent();
            }
        }

        /// <summary>
        /// LE COURS EN PAUSE — Camara, le 03/11/2026 : ce temps n'est pas décompté du
        /// forfait, et le balayage ne conclut pas la séance. Une panne ici ne gêne pas
        /// l'enfant : au pire, sa pause serait décomptée.
        /// </summary>
        [HttpPost("{id:int}/pause")]
        [SwaggerResponse(204, "Pause enregistrée.")]
        public async Task<IActionResult> Pause(int id)
        {
            try
            {
                await _chatBuilder.PoserPauseAsync(id);
                return NoContent();
            }
            catch (UnauthorizedAccessException)
            {
                return NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur a la pause de la conversation {ConversationId}.", id);
                return NoContent();
            }
        }

        [HttpPost("{id:int}/reprise")]
        [SwaggerResponse(204, "Reprise enregistrée.")]
        public async Task<IActionResult> Reprise(int id)
        {
            try
            {
                await _chatBuilder.LeverPauseAsync(id);
                return NoContent();
            }
            catch (UnauthorizedAccessException)
            {
                return NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur a la reprise de la conversation {ConversationId}.", id);
                return NoContent();
            }
        }

        [HttpPost("{id:int}/quitter")]
        [SwaggerResponse(204, "Sortie enregistrée.")]
        public async Task<IActionResult> Quitter(int id)
        {
            try
            {
                await _chatBuilder.MarquerSortieAsync(id);
                return NoContent();
            }
            catch (UnauthorizedAccessException)
            {
                return NotFound();
            }
            catch (Exception ex)
            {
                // Le départ de l'élève ne doit jamais bloquer sa navigation :
                // on journalise et on laisse partir.
                _logger.LogError(ex, "Erreur a la sortie de la conversation {ConversationId}.", id);
                return NoContent();
            }
        }

        /// <summary>
        /// Dépose un document que l'élève veut montrer au professeur.
        ///
        /// Il n'est envoyé à personne à ce stade : il attend qu'un message
        /// l'emporte. C'est ce qui permet à l'élève d'écrire sa phrase avant
        /// d'envoyer — un document seul ne dit pas ce qui le bloque.
        /// </summary>
        [HttpPost("{id:int}/pieces-jointes")]
        [RequestSizeLimit(ValidationPieceJointe.TailleMax + 4096)]
        [SwaggerResponse(200, "Document accepté.", typeof(PieceJointeViewModel))]
        [SwaggerResponse(400, "Document refusé — le motif est destiné à l'élève.")]
        [SwaggerResponse(404, "Conversation inexistante ou n'appartenant pas au compte authentifié.")]
        public async Task<IActionResult> DeposerPieceJointe(int id, IFormFile fichier)
        {
            if (fichier is null || fichier.Length == 0)
            {
                return BadRequest(new { message = "Aucun fichier reçu." });
            }

            if (fichier.Length > ValidationPieceJointe.TailleMax)
            {
                return BadRequest(new
                {
                    message = "Ce fichier est trop lourd. Essaie une photo un peu moins grande.",
                });
            }

            try
            {
                // En mémoire, et c'est assumé : le plafond est à cinq
                // mégaoctets, et les octets vont de toute façon en base d'un
                // seul tenant. Un fichier temporaire n'ajouterait qu'un chemin
                // à nettoyer.
                using var flux = new MemoryStream();
                await fichier.CopyToAsync(flux, HttpContext.RequestAborted);

                var resultat = await _chatBuilder.AjouterPieceJointeAsync(
                    id, fichier.FileName, fichier.ContentType,
                    flux.ToArray(), HttpContext.RequestAborted);

                if (!resultat.Autorise) return NotFound();

                if (resultat.Piece is null) return BadRequest(new { message = resultat.Motif });

                // ON SONNE APRÈS AVOIR RÉPONDU DE L'ACCEPTATION, PAS AVANT.
                //
                // L'élève n'attend rien de la transcription : c'est le document
                // lui-même qui part au professeur. Sonner ne fait donc que
                // réveiller un worker — quelques microsecondes — et surtout
                // n'ajoute aucune façon d'échouer sur le chemin de l'envoi.
                _reveilDocuments.Sonner();

                return Ok(resultat.Piece);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec du depot d'une piece jointe sur {ConversationId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// LA RÉPONSE À « L'ÉNONCÉ ET TA COPIE SONT-ILS SÉPARÉS ? », HORS DE LA
        /// CONVERSATION.
        ///
        /// Relevé par Camara le 13/09/2026 : le clic partait comme un message,
        /// le professeur y répondait — et répondait « J'ai bien reçu, envoie-moi
        /// le second » alors que rien n'avait été envoyé. Son marqueur de choix
        /// ressemblait presque mot pour mot à celui d'une copie envoyée.
        ///
        /// Un clic sur un bouton n'est pas une phrase : il ne demande aucune
        /// réponse. Enregistré ici, le choix ne déclenche AUCUN tour — la
        /// phrase ne peut donc plus exister. Le professeur l'apprend avec la
        /// première pièce envoyée, par le rappel de chaque tour.
        /// </summary>
        [HttpPost("{id:int}/copie-controle/choix")]
        [SwaggerResponse(204, "Choix enregistré.")]
        [SwaggerResponse(404, "Conversation ou contrôle inexistant, ou n'appartenant pas au compte authentifié.")]
        public async Task<IActionResult> PoserChoixCopie(int id, [FromBody] ChoixCopieRequest model)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            try
            {
                return await _chatBuilder.PoserChoixCopieAsync(
                    id, model.ControleId, model.Separee, HttpContext.RequestAborted)
                    ? NoContent()
                    : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de l'enregistrement du choix de copie sur {ConversationId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        [HttpGet("{id:int}/copie-controle/{controleId:int}")]
        [SwaggerResponse(200, "Le choix déjà enregistré, ou null.")]
        [SwaggerResponse(404, "Conversation ou contrôle inexistant, ou n'appartenant pas au compte authentifié.")]
        public async Task<IActionResult> GetChoixCopie(int id, int controleId)
        {
            try
            {
                var (trouve, separee) = await _chatBuilder.GetChoixCopieAsync(
                    id, controleId, HttpContext.RequestAborted);

                return trouve ? Ok(new { separee }) : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la lecture du choix de copie sur {ConversationId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Un QR code pour envoyer une photo depuis le téléphone — le bouton
        /// scanner de la séance. Voir `JetonsScanMobile` pour ce que le jeton
        /// permet, et surtout ce qu'il ne permet pas.
        /// </summary>
        [HttpPost("{id:int}/scan-mobile")]
        [SwaggerResponse(200, "Le jeton du QR code et son expiration.")]
        [SwaggerResponse(404, "Conversation inexistante ou n'appartenant pas au compte authentifié.")]
        public async Task<IActionResult> CreerScanMobile(int id)
        {
            try
            {
                var entete = await _chatBuilder.ResoudreEnTeteScanAsync(id);
                if (entete is null) return NotFound();

                var (jeton, expireLe) = _jetonsScan.Creer(id, entete.ProfPrenom, entete.Matiere, DateTime.UtcNow);

                return Ok(new { jeton, expireLe });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la creation d'un QR code de scan sur {ConversationId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// L'ordinateur demande si la photo est arrivée. Interrogé toutes les
        /// deux secondes pendant que le QR code est affiché — une lecture en
        /// mémoire, rien en base tant que rien n'est arrivé.
        /// </summary>
        [HttpGet("{id:int}/scan-mobile/{jeton}")]
        [SwaggerResponse(200, "attente, recu (avec la pièce) ou expire.")]
        [SwaggerResponse(404, "Conversation inexistante ou n'appartenant pas au compte authentifié.")]
        public async Task<IActionResult> EtatScanMobile(int id, string jeton)
        {
            try
            {
                if (await _chatBuilder.ResoudreEnTeteScanAsync(id) is null) return NotFound();

                var (etat, pieceIds, termine) = _jetonsScan.Etat(jeton, id, DateTime.UtcNow);

                // TOUTES les photos reçues jusqu'ici, dans l'ordre. L'ordinateur
                // les montre au fur et à mesure ; `termine` dit que le téléphone
                // a appuyé sur Envoyer, et c'est ce signal-là qui déclenche
                // l'envoi au professeur — pas la première photo.
                var pieces = new List<PieceJointeViewModel>();

                foreach (var idPiece in pieceIds)
                {
                    var p = await _chatBuilder.GetApercuPieceAsync(id, idPiece, HttpContext.RequestAborted);
                    if (p is not null) pieces.Add(p);
                }

                return Ok(new
                {
                    etat = etat switch
                    {
                        Services.ScanMobile.EtatJetonScan.Recu when pieces.Count > 0 => "recu",
                        Services.ScanMobile.EtatJetonScan.Attente => "attente",
                        _ => "expire",
                    },
                    // L'ancien champ : la première, pour un navigateur resté sur
                    // la version précédente.
                    piece = pieces.FirstOrDefault(),
                    pieces,
                    termine,
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la lecture d'un QR code de scan sur {ConversationId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Rend le document, pour l'afficher dans la conversation.
        ///
        /// Passe par l'API et non par un fichier statique : ce sont des
        /// documents personnels, souvent la copie d'un enfant avec son nom
        /// dessus. Ils ne doivent être lisibles que par le compte qui les a
        /// déposés, et une URL publique le rendrait impossible.
        /// </summary>
        [HttpGet("{id:int}/pieces-jointes/{pieceId:int}")]
        [SwaggerResponse(200, "Le document.")]
        [SwaggerResponse(404, "Document inexistant ou n'appartenant pas au compte authentifié.")]
        public async Task<IActionResult> GetPieceJointe(int id, int pieceId)
        {
            try
            {
                var contenu = await _chatBuilder.GetPieceJointeAsync(
                    pieceId, HttpContext.RequestAborted);

                if (contenu is null) return NotFound();

                // Privé : un cache partagé ne doit jamais garder la copie d'un
                // élève. Un an côté navigateur en revanche — le contenu ne
                // change jamais, il est identifié par sa clé primaire.
                Response.Headers.CacheControl = "private, max-age=31536000, immutable";

                return File(contenu.Donnees, contenu.TypeMime);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de lecture de la piece jointe {PieceId}.", pieceId);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Vérifie le quota et, s'il est épuisé, écrit l'événement qui va bien.
        /// Retourne vrai si l'appelant doit s'arrêter là.
        ///
        /// Un événement dédié plutôt qu'une erreur : le front doit distinguer
        /// « c'est cassé » de « il n'y a plus d'heures », qui n'appellent ni le
        /// même message ni la même action. Le motif dit lequel des quatre cas.
        ///
        /// L'annonce de fin de séance n'est PAS soumise à cette vérification :
        /// le professeur doit toujours pouvoir conclure et rendre une note, même
        /// si le quota vient de tomber à zéro pendant la séance.
        /// </summary>
        private async Task<bool> QuotaEpuiseAsync(int conversationId)
        {
            var verdict = await _chatBuilder.VerifierQuotaAsync(
                conversationId, HttpContext.RequestAborted);

            if (verdict.Autorise)
            {
                // L'ÉCHÉANCE DU FORFAIT, À CHAQUE TOUR (16/10/2026) : essai ou
                // formule payante, le navigateur coupe la séance net quand elle
                // tombe — ni avant, ni après, même au milieu d'une phrase. Rien
                // n'est envoyé au compte sans limite.
                var echeance = await _chatBuilder.EcheanceAsync(conversationId, HttpContext.RequestAborted);
                if (echeance is not null)
                {
                    await EcrireEvenementAsync(new
                    {
                        type = "echeance",
                        secondesRestantes = echeance.Secondes,
                        motif = echeance.Motif.ToString(),
                    });
                }
                return false;
            }

            _logger.LogInformation(
                "Quota refuse ({Motif}) pour la conversation {ConversationId}.",
                verdict.Motif, conversationId);

            await EcrireEvenementAsync(new
            {
                type = "quota",
                motif = verdict.Motif.ToString(),
            });

            return true;
        }

        private void PreparerFluxSse()
        {
            Response.Headers.ContentType = "text/event-stream";
            Response.Headers.CacheControl = "no-cache";
            Response.Headers.Connection = "keep-alive";

            // Sans ça, ASP.NET accumule la réponse et le client reçoit tout d'un
            // bloc à la fin — ce qui annule l'intérêt du streaming.
            HttpContext.Features
                .Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()
                ?.DisableBuffering();

            DemarrerBattement();
        }

        /// <summary>
        /// LE PROFESSEUR QUI SE FIGE (retour d'une maman, 04/12/2026). Pendant que le modèle réfléchit, le flux peut
        /// rester des dizaines de secondes sans un octet : le navigateur ne peut alors pas distinguer « il réfléchit »
        /// de « la connexion est morte », et une connexion morte sans fermeture figeait la séance pour toujours.
        /// Un commentaire SSE (« : ping », ignoré par le lecteur du front, qui ne lit que les lignes « data: ») part
        /// toutes les <see cref="BattementSecondes"/> secondes : le front affiche « &lt;Prof&gt; revient… » après 5 s de
        /// silence complet et juge la connexion morte après 10 s (chatApi.js, FLUX_LENT_MS / FLUX_MUET_MS).
        /// DÉLAIS COURTS (Min's, 04/12/2026 : « 40 secondes c'est beaucoup trop, les gens vont quitter ») : un
        /// battement toutes les 2 s, pour que 5 s sans un octet veuillent vraiment dire « réseau en panne ».
        /// Aucun jeton du modèle, 8 octets par battement.
        /// </summary>
        internal static TimeSpan BattementPeriode { get; set; } = TimeSpan.FromSeconds(BattementSecondes);

        internal const int BattementSecondes = 2;

        private static readonly byte[] Battement = Encoding.UTF8.GetBytes(": ping\n\n");

        // Le battement et les événements écrivent dans le même corps de réponse : jamais en même temps.
        private readonly SemaphoreSlim _ecriture = new(1, 1);

        private CancellationTokenSource? _finBattement;
        private bool _fluxTermine;

        private void DemarrerBattement()
        {
            _finBattement = CancellationTokenSource.CreateLinkedTokenSource(HttpContext.RequestAborted);
            _ = BattreAsync(_finBattement.Token);
        }

        /// <summary>
        /// Arrête le battement QUAND L'ACTION RENVOIE, avant que le framework ne referme la réponse : sous le verrou
        /// d'écriture, pour qu'aucun « : ping » ne parte pendant la fermeture du corps.
        /// </summary>
        public override async Task OnActionExecutionAsync(
            Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context,
            Microsoft.AspNetCore.Mvc.Filters.ActionExecutionDelegate next)
        {
            try
            {
                await base.OnActionExecutionAsync(context, next);
            }
            finally
            {
                if (_finBattement is not null)
                {
                    await _ecriture.WaitAsync();
                    _fluxTermine = true;
                    _ecriture.Release();
                    _finBattement.Cancel();
                    _finBattement.Dispose();
                    _finBattement = null;
                }
            }
        }

        private async Task BattreAsync(CancellationToken ct)
        {
            try
            {
                using var minuterie = new PeriodicTimer(BattementPeriode);
                while (await minuterie.WaitForNextTickAsync(ct))
                {
                    await _ecriture.WaitAsync(ct);
                    try
                    {
                        if (_fluxTermine) return;
                        await Response.Body.WriteAsync(Battement, ct);
                        await Response.Body.FlushAsync(ct);
                    }
                    finally
                    {
                        _ecriture.Release();
                    }
                }
            }
            catch (Exception)
            {
                // Fin de la requête, client parti ou corps déjà fermé : le battement s'arrête, rien d'autre à faire.
            }
        }

        private async Task EcrireEvenementAsync(object charge)
        {
            var json = JsonSerializer.Serialize(charge);
            var octets = Encoding.UTF8.GetBytes($"data: {json}\n\n");

            await _ecriture.WaitAsync(HttpContext.RequestAborted);
            try
            {
                await Response.Body.WriteAsync(octets, HttpContext.RequestAborted);
                await Response.Body.FlushAsync(HttpContext.RequestAborted);
            }
            finally
            {
                _ecriture.Release();
            }
        }
    }
}
