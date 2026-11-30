using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Builders;
using SchoolWebApp.Api.Services.Voix;
using SchoolWebApp.Api.Utils;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// L'écoute de l'élève, en flux.
    ///
    /// Le navigateur ouvre une connexion WebSocket, y déverse son micro en PCM
    /// 16 bits, et reçoit les transcriptions au fil de l'eau. Le serveur fait le
    /// relais vers le fournisseur : la clé ne descend jamais dans le navigateur,
    /// et les minutes d'audio se comptent au passage.
    ///
    /// Pourquoi pas le Web Speech du navigateur, qui est gratuit : il n'existe
    /// pas sur Firefox, et sa détection de fin de tour attend un silence long
    /// et non réglable — c'est lui qui donnait l'impression de parler à une
    /// machine qui attend son tour.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("api/ecoute")]
    public class EcouteController : ControllerBase
    {
        /// <summary>
        /// Taille du tampon de réception. Le navigateur envoie des blocs de
        /// quelques kilo-octets ; au-delà, on lit en plusieurs fois.
        /// </summary>
        private const int TailleTampon = 16 * 1024;

        /// <summary>
        /// Profondeur de la file entre la réception et l'émission vers le
        /// fournisseur. Bornée, pour que la mémoire du serveur ne gonfle pas.
        ///
        /// ELLE NE JETTE PLUS RIEN — relevé par Camara le 13/09/2026 : cinquante
        /// secondes de parole dites pendant une coupure, gardées par la mémoire
        /// tampon du navigateur, puis perdues à l'arrivée. La file valait 64
        /// blocs — un tiers de seconde — et jetait le son le plus ANCIEN quand
        /// elle débordait. Or elle ne commence à se vider qu'une fois la
        /// session du fournisseur ouverte : le navigateur, qui renvoyait d'un
        /// coup tout ce qu'il avait gardé, la remplissait en quelques
        /// millisecondes, et tout sauf la dernière syllabe partait à la
        /// poubelle. Sans un mot.
        ///
        /// Pleine, elle fait désormais ATTENDRE la réception : le son en trop
        /// reste dans le navigateur, qui le garde de toute façon, et part dès
        /// qu'il y a de la place. La mémoire du serveur reste bornée — c'était
        /// la raison du plafond — et plus une syllabe ne se perd pour la tenir.
        /// </summary>
        private const int ProfondeurFile = 1024;

        private readonly ITranscriptionTempsReelService _transcription;
        private readonly IChatViewModelBuilder _chatBuilder;
        private readonly ILogger<EcouteController> _logger;

        public EcouteController(
            ITranscriptionTempsReelService transcription,
            IChatViewModelBuilder chatBuilder,
            ILogger<EcouteController> logger)
        {
            _transcription = transcription ?? throw new ArgumentNullException(nameof(transcription));
            _chatBuilder = chatBuilder ?? throw new ArgumentNullException(nameof(chatBuilder));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Ouvre l'écoute d'une séance. WebSocket uniquement.
        ///
        /// OUVERTE AUX ENFANTS, ET C'EST UNE CORRECTION DU 17/09/2026. Elle ne
        /// l'était pas, et le filtre des sessions enfant ferme tout ce qui ne porte
        /// pas cet attribut : un enfant entré par son code recevait 403 à chaque
        /// tentative d'ouverture, en boucle. Le cours se déroulait normalement — le
        /// professeur parlait, le texte passait — mais AUCUNE parole ne pouvait
        /// partir du micro, et rien ne le disait à l'écran.
        ///
        /// C'est le défaut que trois familles ont remonté sous le nom « le micro ne
        /// marche pas ». Il ne se reproduisait pas chez Camara, qui teste depuis le
        /// compte parent : le parent porte « Bearer », il passe ; seul le code
        /// enfant portait « Eleve », et lui seul se faisait fermer la porte.
        ///
        /// LA DICTÉE, ELLE, L'AVAIT DEPUIS LE 15/09 — d'où un micro qui marchait
        /// dans le formulaire de contrôle et pas en cours, sur la même machine.
        ///
        /// OUVRIR NE RELÂCHE RIEN : l'appartenance se vérifie juste en dessous,
        /// dans `VerifierQuotaAsync`, qui remonte de la conversation à son élève ;
        /// et `ChatContexteResolver.ResoudreEleveAsync` refuse à une session enfant
        /// tout élève qui ne serait pas elle-même. Un enfant ne peut donc pas
        /// écouter la séance de son frère en changeant le chiffre.
        /// </summary>
        [HttpGet("{conversationId:int}")]
        [SchoolWebApp.Api.Auth.AutoriseEleve]
        public async Task Ecouter(int conversationId)
        {
            if (!HttpContext.WebSockets.IsWebSocketRequest)
            {
                HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            // La conversation appartient-elle bien au compte du jeton ? Sans ce
            // contrôle, n'importe quel parent authentifié écouterait la séance
            // d'un autre enfant en changeant un chiffre dans l'URL.
            var verdict = await _chatBuilder.VerifierQuotaAsync(conversationId, HttpContext.RequestAborted);
            if (!verdict.Autorise)
            {
                // ON ACCEPTE LA LIAISON POUR DIRE NON — Camara, le 28/09/2026. Un
                // 403 avant la poignée de main ne dit rien au navigateur : il voit
                // une liaison qui tombe (code 1006), exactement comme un réseau qui
                // coupe, et rappelle le serveur vingt fois de suite pendant que
                // l'enfant parle dans le vide. Ici on ouvre, on explique, et on
                // ferme avec le code 1008 : le navigateur sait que c'est
                // DÉFINITIF, cesse de rappeler, et le dit à l'élève.
                _logger.LogWarning(
                    "Ecoute REFUSEE (conversation {ConversationId}) : {Motif}.",
                    conversationId, verdict.Motif);

                await RefuserAsync(MessageDeRefus(verdict.Motif));
                return;
            }

            // LA MATIÈRE ORIENTE LE VOCABULAIRE DU TRANSCRIPTEUR.
            //
            // Lue APRÈS le contrôle d'appartenance : la question ne se pose
            // que si la séance est bien celle de cet élève.
            //
            // Un échec ne ferme pas l'écoute — on transcrit alors avec le seul
            // socle commun. Une pondération faible vaut mieux qu'un cours muet.
            var matiereCode = await _chatBuilder.GetMatiereCodeAsync(conversationId);

            // LES SYLLABES DU CP (04/11/2026) : le son du tour est gardé en mémoire, jamais
            // ailleurs, et seulement pour ces séances-là. Une panne ici ne ferme pas le micro.
            SonDuTour? sonDuTour = null;
            try
            {
                if (await _chatBuilder.LangueDuSonAsync(conversationId) is { } langueDuSon) sonDuTour = new SonDuTour(langueDuSon);

                // LA PRONONCIATION EN LANGUE ÉTRANGÈRE (30/11/2026) : le même son gardé, jugé par PrononciationEnLangue.
                else if (await _chatBuilder.LangueDePrononciationAsync(conversationId) is { } langueEtrangere) sonDuTour = new SonDuTour(langueEtrangere, enLangueEtrangere: true);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Verification de son indisponible (conversation {ConversationId}).", conversationId);
            }

            await RelayerAsync(matiereCode, $"conversation {conversationId}", conversationId, sonDuTour);
        }

        /// <summary>
        /// La dictée d'un contrôle, depuis le formulaire « Ajouter un contrôle ».
        /// WebSocket uniquement.
        ///
        /// LE MÊME MICRO QU'EN COURS — voulu par Camara le 15/09/2026 : « le micro
        /// marche déjà bien en cours, mets le même système ». Le formulaire
        /// passait par la reconnaissance du navigateur, refusée à Chrome sur
        /// iPhone ; ici c'est exactement le relais des séances, sans séance.
        ///
        /// OUVERTE AUX ENFANTS (`AutoriseEleve`) : c'est l'enfant qui dicte son
        /// contrôle. Le filtre des sessions enfants vérifie qu'il ne dicte que
        /// pour LUI (paramètre `eleveId`) ; pour un parent, le résolveur vérifie
        /// que l'élève est bien le sien.
        /// </summary>
        [HttpGet("dictee/{eleveId:int}")]
        [SchoolWebApp.Api.Auth.AutoriseEleve]
        public async Task Dicter(int eleveId, [FromServices] IChatContexteResolver resolveur)
        {
            if (!HttpContext.WebSockets.IsWebSocketRequest)
            {
                HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            if (await resolveur.ResoudreEleveAsync(eleveId) is null)
            {
                HttpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            // Pas de matière : la phrase en contient justement une à reconnaître
            // (« en maths »), le socle commun du vocabulaire suffit.
            await RelayerAsync(null, $"dictée de contrôle, élève {eleveId}");
        }

        /// <summary>
        /// Le relais entre le micro du navigateur et le fournisseur — commun aux
        /// séances et à la dictée d'un contrôle. Appelé une fois l'accès vérifié.
        /// </summary>
        /// <summary>
        /// Le mot pour l'élève, selon le motif. Jamais le motif brut : « TropDEnfants »
        /// ne veut rien dire pour un enfant de huit ans, et ce n'est pas à lui de
        /// régler l'abonnement.
        /// </summary>
        private static string MessageDeRefus(SchoolWebApp.Domain.Models.MotifRefus motif) => motif switch
        {
            SchoolWebApp.Domain.Models.MotifRefus.EssaiEpuise =>
                "Ton essai gratuit est terminé : le micro est fermé. "
                + "Pour continuer, demande à tes parents de choisir un forfait.",
            SchoolWebApp.Domain.Models.MotifRefus.PotEpuise
                or SchoolWebApp.Domain.Models.MotifRefus.PlafondEnfant =>
                "Il n'y a plus d'heures de cours pour aujourd'hui : le micro est fermé. "
                + "Tu peux encore écrire ton message.",
            SchoolWebApp.Domain.Models.MotifRefus.ConseillereNonIncluse =>
                SchoolWebApp.Domain.Models.ConseillereOrientation.MessageNonIncluseEnfant,
            _ =>
                "Le micro n'est pas disponible pour cette séance. Tu peux écrire ton message.",
        };

        /// <summary>
        /// Ouvre la liaison, envoie un refus DÉFINITIF, et la referme avec le
        /// code 1008 (« policy violation », le seul code réservé à « ce que tu
        /// demandes n'est pas permis »). Voir `Ecouter`.
        /// </summary>
        private async Task RefuserAsync(string message)
        {
            using var navigateur = await HttpContext.WebSockets.AcceptWebSocketAsync();
            var emetteur = new EmetteurNavigateur(navigateur);

            await emetteur.EnvoyerAsync(
                new { type = "erreur", message, definitif = true, cause = "refus" },
                HttpContext.RequestAborted);

            try
            {
                await navigateur.CloseAsync(
                    WebSocketCloseStatus.PolicyViolation, "refus", CancellationToken.None);
            }
            catch (WebSocketException) { }
            catch (OperationCanceledException) { }
        }

        /// <summary>
        /// Avant de rendre son texte au navigateur : si ce tour est un son demandé par le
        /// professeur, c'est la VOIX qui est jugée, et ce qu'elle a dit remplace ce que le
        /// micro a écrit. Dans tous les autres cas, et à la moindre panne, le fragment passe
        /// tel quel. Voir <see cref="RegleVerificationSon"/>.
        /// </summary>
        private async Task<FragmentTranscription?> AvecLaVoixAsync(
            int conversationId, SonDuTour sonDuTour, FragmentTranscription fragment, CancellationToken ct)
        {
            if (fragment.Erreur is not null || fragment.Attente) return fragment;
            if (sonDuTour.EnLangueEtrangere) return await AvecLaPrononciationAsync(conversationId, sonDuTour, fragment, ct);

            // RIEN NE S'ÉCRIT PENDANT QU'IL DIT UN SON — Camara, le 04/11/2026 : « pendant
            // un exercice de syllabes, rien n'est écrit quand l'enfant parle ». Le provisoire
            // est retenu ici, et l'écran n'affiche que le verdict. Décidé une fois par tour,
            // sur les mots du professeur ; à la moindre panne, le provisoire passe comme avant.
            if (!fragment.Final)
            {
                try
                {
                    var retenu = await sonDuTour.EstUnTourDeSonAsync(() => DemandeDeSonAsync(conversationId, sonDuTour.Langue, ct));
                    return retenu ? null : fragment;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Lecture de la demande de son impossible (conversation {ConversationId}).", conversationId);
                    return fragment;
                }
            }

            var pcm = sonDuTour.Prendre();

            // « UN AUTRE EXERCICE » N'EST PAS UNE SYLLABE RATÉE — Camara, le 14/11/2026, signalement d'une famille : voir
            // ChangementDExercice. Dit en deux mots pendant la lecture en images, sa demande était comptée comme une
            // tentative (« J'ai lu la syllabe exercice », « On réessaie ») et n'arrivait jamais au professeur. Elle
            // passe telle quelle, sans verdict.
            if (Services.ChangementDExercice.Demande(fragment.Texte)) return fragment;

            // L'ÉCOUTE DES MOTS — Camara, le 05/11/2026 : « le même système que les syllabes, sauf que ce sera Bonne
            // écoute et Mauvaise écoute ». Ici, on compare ce qu'il dit avoir entendu : la voix n'a rien à juger.
            try
            {
                var parole = await _chatBuilder.DerniereParoleDuProfesseurAsync(conversationId);

                // LA LECTURE EN IMAGES — Camara, le 07/11/2026 : « l'inverse de l'exercice des syllabes et des mots ». Ce qu'il
                // a lu se compare à ce que montre l'image, comme l'écoute : le micro écrit, le code compare, aucun modèle audio.
                if (LectureDImage.Affiche(parole) is { } aLire)
                {
                    var reglagesLecture = HttpContext.RequestServices.GetRequiredService<SchoolWebApp.Domain.Repositories.IReglageRepository>();
                    if (!await reglagesLecture.EstActifAsync(RegleVerificationSon.Reglage, RegleVerificationSon.ActifParDefaut, ct)) return fragment;

                    var lecture = await HttpContext.RequestServices.GetRequiredService<IVerificationSonService>()
                        .VerifierLectureAsync(conversationId, aLire, fragment.Texte, ct, sonDuTour.Langue);

                    return lecture is null
                        ? fragment
                        : fragment with
                        {
                            Texte = LectureDImage.TexteDeLEleve(aLire, lecture),
                            Son = true,
                            Juste = lecture.SansJugement ? null : lecture.Juste,
                        };
                }

                if (RegleVerificationSon.EstEcouteDeMot(parole, await _chatBuilder.EnEcouteDeMotsAsync(conversationId)))
                {
                    var reglagesEcoute = HttpContext.RequestServices.GetRequiredService<SchoolWebApp.Domain.Repositories.IReglageRepository>();
                    if (!await reglagesEcoute.EstActifAsync(RegleVerificationSon.Reglage, RegleVerificationSon.ActifParDefaut, ct)) return fragment;
                    if (!await _chatBuilder.EnExerciceDeSonsAsync(conversationId)) return fragment;

                    var typeDEcoute = await _chatBuilder.TypeDEcouteAsync(conversationId);
                    var ecoute = await HttpContext.RequestServices.GetRequiredService<IVerificationSonService>()
                        .VerifierEcouteAsync(conversationId, parole!, fragment.Texte, ct, sonDuTour.Langue, typeDEcoute);

                    return ecoute is null
                        ? fragment
                        : fragment with
                        {
                            Texte = RegleVerificationSon.TexteDEcoute(ecoute, typeDEcoute, parole, fragment.Texte),
                            Son = true,
                            Juste = ecoute.Juste,
                        };
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Comparaison d'une ecoute impossible (conversation {ConversationId}).", conversationId);
                return fragment;
            }

            if (pcm is null || !RegleVerificationSon.TourCourt(pcm.Length, fragment.Texte)) return fragment;

            try
            {
                var reglages = HttpContext.RequestServices.GetRequiredService<SchoolWebApp.Domain.Repositories.IReglageRepository>();

                if (!await reglages.EstActifAsync(RegleVerificationSon.Reglage, RegleVerificationSon.ActifParDefaut, ct)) return fragment;

                var parole = await _chatBuilder.DerniereParoleDuProfesseurAsync(conversationId);
                if (!RegleVerificationSon.ProfesseurDemandeUnSon(parole, sonDuTour.Langue)) return fragment;

                var verification = HttpContext.RequestServices.GetRequiredService<IVerificationSonService>();
                var enExercice = await _chatBuilder.EnExerciceDeSonsAsync(conversationId);
                var verdict = await verification.VerifierAsync(conversationId, parole!, pcm, ct, sonDuTour.Langue, enExercice);
                if (verdict is null) return fragment;

                var texte = RegleVerificationSon.TexteDeLEleve(verdict);
                return string.IsNullOrEmpty(texte) ? fragment : fragment with { Texte = texte, Son = true, Juste = verdict.SansJugement ? null : verdict.Juste };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Verification de son impossible (conversation {ConversationId}).", conversationId);
                return fragment;
            }
        }

        /// <summary>
        /// LA PRONONCIATION EN LANGUE ÉTRANGÈRE, JUGÉE AU SON — Min's, le 30/11/2026 : « ne pas le retranscrire à l'écrit, mais
        /// afficher Bonne prononciation ou Mauvaise prononciation avec le bruit du jeu ». Quand le professeur vient de demander
        /// de DIRE un mot ou une courte phrase (<see cref="PrononciationEnLangue.CibleADire"/>, sans aucun appel), rien ne
        /// s'écrit pendant que l'élève parle, et le texte final devient « J'ai prononcé « … ». » ou « J'ai essayé de prononcer
        /// « … ». » avec le verdict : la transcription brute n'est ni montrée ni jugée. Hors de ces moments, ou à la moindre
        /// panne, le fragment passe tel quel (micro habituel, jugé par le professeur : tâche 0310b).
        /// </summary>
        private async Task<FragmentTranscription?> AvecLaPrononciationAsync(
            int conversationId, SonDuTour sonDuTour, FragmentTranscription fragment, CancellationToken ct)
        {
            if (!fragment.Final)
            {
                try
                {
                    var retenu = await sonDuTour.EstUnTourDeSonAsync(async () => await CibleAPrononcerAsync(conversationId, sonDuTour.Langue, ct) is not null);
                    return retenu ? null : fragment;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Lecture de la demande de prononciation impossible (conversation {ConversationId}).", conversationId);
                    return fragment;
                }
            }

            var pcm = sonDuTour.Prendre();

            // « Un autre exercice » n'est pas une prononciation ratée (14/11/2026, voir ChangementDExercice).
            if (Services.ChangementDExercice.Demande(fragment.Texte)) return fragment;
            if (pcm is null || !PrononciationEnLangue.TourCourt(pcm.Length, fragment.Texte)) return fragment;

            try
            {
                var cible = await CibleAPrononcerAsync(conversationId, sonDuTour.Langue, ct);
                if (cible is null) return fragment;

                var verdict = await HttpContext.RequestServices.GetRequiredService<IVerificationSonService>()
                    .VerifierPrononciationAsync(conversationId, cible, sonDuTour.Langue, pcm, ct);
                if (verdict is null) return fragment;

                return fragment with { Texte = PrononciationEnLangue.TexteDeLEleve(verdict), Son = true, Juste = verdict.Juste };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Prononciation en langue non jugee (conversation {ConversationId}).", conversationId);
                return fragment;
            }
        }

        /// <summary>La phrase à dire, si le réglage est allumé et que le professeur vient de la demander ; null sinon.</summary>
        private async Task<string?> CibleAPrononcerAsync(int conversationId, string langue, CancellationToken ct)
        {
            var reglages = HttpContext.RequestServices.GetRequiredService<SchoolWebApp.Domain.Repositories.IReglageRepository>();
            if (!await reglages.EstActifAsync(PrononciationEnLangue.Reglage, PrononciationEnLangue.ActifParDefaut, ct)) return null;

            // #114 v2 (Omar) : les DEUX derniers messages du professeur (mêmes règles que DerniereParoleDuProfesseurAsync :
            // 8 derniers messages, clôtures retirées) ; celui d'avant sert à juger un « réessaie » seul.
            var conversations = HttpContext.RequestServices.GetRequiredService<SchoolWebApp.Domain.Services.IConversationService>();
            var paroles = (await conversations.GetMessagesAsync(conversationId, 8))
                .Where(m => m.Role == "assistant" && !RegleVerificationSon.EstUneCloture(m.Contenu))
                .Select(m => (string?)m.Contenu).ToList();
            return PrononciationEnLangue.CibleDuFil(paroles, langue);
        }

        /// <summary>
        /// LA LECTURE DES NOMBRES, JUGÉE COMME UNE SYLLABE — Camara, le 12/11/2026 : « il n'y a pas écrit Bonne lecture
        /// ou mauvaise lecture comme les exercices sur les syllabes et les mots, et il n'y a pas le son qui va avec ; je
        /// veux exactement la même mécanique ». Le verdict part avec le texte final, AVANT l'envoi : l'écran affiche la
        /// bulle et joue le son comme pour une syllabe, et le message devient « J'ai lu le nombre … ». Seul le texte est
        /// comparé (LectureDesNombres.Canonique) : ni son gardé, ni modèle audio, et aucun changement à l'écoute elle-même.
        /// Hors de l'exercice, ou à la moindre panne, le fragment passe tel quel.
        /// </summary>
        private async Task<FragmentTranscription?> AvecLaLectureDeNombreAsync(
            int conversationId, FragmentTranscription fragment, TourDeNombre tour)
        {
            if (fragment.Erreur is not null || fragment.Attente) return fragment;

            try
            {
                // Le nombre affiché, lu une fois par tour : au premier provisoire, ou au final s'il arrive seul.
                if (!tour.Lu)
                {
                    tour.ALire = LectureDesNombres.Affiche(await _chatBuilder.DerniereParoleDuProfesseurAsync(conversationId));
                    tour.Lu = true;
                }

                // RIEN NE S'ÉCRIT PENDANT QU'IL LIT LE NOMBRE, comme pour une syllabe : l'écran n'affichera que le verdict.
                if (!fragment.Final) return tour.ALire is null ? fragment : null;

                var aLire = tour.ALire;
                tour.Lu = false; // le tour est clos : le suivant relira le tableau
                if (aLire is null || string.IsNullOrWhiteSpace(fragment.Texte)) return fragment;

                // « Un autre exercice » n'est pas une lecture du nombre « un » (14/11/2026, voir ChangementDExercice).
                if (Services.ChangementDExercice.Demande(fragment.Texte)) return fragment;

                // LE MÊME JUGE QU'AU CLAVIER (contrôle d'Omar, #50/#51) — LectureDesNombres.JugerContre :
                // - « Écris le nombre vingt-trois », « pourquoi pas le vingt-trois » : une demande d'afficher ce nombre (#50),
                //   que le message gère (LectureDesNombres.NombreDemande) ;
                // - « c'est toi qui choisis le nombre, pourquoi pas… » : une question, pas une lecture fausse ;
                // - « vingt-huit maintenant on fait une addition » : seule sa lecture (28) est jugée, sa demande reste dans le
                //   texte (« J'ai lu le nombre vingt-huit. Maintenant on fait une addition ») et le message change d'exercice.
                // « Je sais pas » : pas de nombre, pas de verdict.
                var verdict = LectureDesNombres.JugerContre(aLire, fragment.Texte);
                if (verdict is null) return fragment;

                return fragment with
                {
                    Texte = LectureDesNombres.TexteAvecLaSuite(verdict, fragment.Texte),
                    Son = true,
                    Juste = verdict.Juste,
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Lecture d'un nombre non jugee (conversation {ConversationId}).", conversationId);
                tour.Lu = false;
                return fragment;
            }
        }

        /// <summary>Le nombre au tableau pendant ce tour de parole, lu une seule fois (voir AvecLaLectureDeNombreAsync).</summary>
        private sealed class TourDeNombre
        {
            public bool Lu { get; set; }

            public LectureDesNombres.Element? ALire { get; set; }
        }

        /// <summary>
        /// Le professeur vient-il de demander un son vérifiable, la vérification étant
        /// allumée ? La même lecture que <see cref="AvecLaVoixAsync"/> fera du tour clos.
        /// </summary>
        private async Task<bool> DemandeDeSonAsync(int conversationId, string langue, CancellationToken ct)
        {
            var reglages = HttpContext.RequestServices.GetRequiredService<SchoolWebApp.Domain.Repositories.IReglageRepository>();
            if (!await reglages.EstActifAsync(RegleVerificationSon.Reglage, RegleVerificationSon.ActifParDefaut, ct)) return false;

            var parole = await _chatBuilder.DerniereParoleDuProfesseurAsync(conversationId);
            var enExercice = await _chatBuilder.EnExerciceDeSonsAsync(conversationId);

            // NI PENDANT QU'IL LIT L'IMAGE DU TABLEAU (07/11/2026) : l'écran n'affichera que le verdict.
            if (LectureDImage.Affiche(parole) is not null) return true;

            // RIEN NE S'ÉCRIT NON PLUS PENDANT QU'IL DIT CE QU'IL A ENTENDU : l'écran n'affichera que le verdict.
            if (RegleVerificationSon.EstEcouteDeMot(parole, await _chatBuilder.EnEcouteDeMotsAsync(conversationId))) return enExercice;

            var verification = HttpContext.RequestServices.GetRequiredService<IVerificationSonService>();
            return await verification.DemandeDeSonAsync(parole, ct, langue, enExercice);
        }

        private async Task RelayerAsync(
            string? matiereCode, string origine, int? conversationId = null, SonDuTour? sonDuTour = null)
        {
            using var navigateur = await HttpContext.WebSockets.AcceptWebSocketAsync();
            var ct = HttpContext.RequestAborted;

            // Le son transite par une file : la lecture du navigateur et
            // l'émission vers le fournisseur avancent chacune à son rythme.
            var file = Channel.CreateBounded<BlocAudio>(
                new BoundedChannelOptions(ProfondeurFile)
                {
                    // ATTENDRE, JAMAIS JETER : voir ProfondeurFile.
                    FullMode = BoundedChannelFullMode.Wait,
                    SingleReader = true,
                    SingleWriter = true,
                });

            // LA LECTURE DU NAVIGATEUR DOIT POUVOIR ÊTRE COUPÉE D'ICI.
            //
            // Elle est parquée dans un ReceiveAsync qui n'attend que l'élève.
            // Quand c'est le RELAIS qui s'arrête, personne ne la réveille :
            // elle tient la liaison ouverte, le navigateur croit son micro
            // vivant, et le cours se termine en silence. D'où ce jeton, qu'on
            // déclenche nous-mêmes à la fin.
            using var fermeture = CancellationTokenSource.CreateLinkedTokenSource(ct);

            // UN SEUL ENVOI À LA FOIS SUR LA LIAISON : les transcriptions partent
            // du relais, les « pong » de la réception. Deux tâches qui écrivent
            // sans se concerter sur un WebSocket, c'est une exception.
            var emetteur = new EmetteurNavigateur(navigateur);
            var reception = RecevoirAsync(navigateur, file.Writer, emetteur, fermeture.Token);

            try
            {
                // Les secondes d'audio sont JOURNALISÉES, pas facturées au
                // parent. Le quota qu'il achète est en minutes de COURS, et
                // l'audio est un sous-ensemble de ce temps : le décompter à
                // part reviendrait à lui faire payer deux fois la même minute.
                // Ce chiffre sert à comparer le coût réel au modèle — et c'est
                // `MinutesAudioMax` qui borne les dérives, pas le quota.
                // La lecture des nombres de ce tour : lue une fois par tour, pas à chaque provisoire.
                var tourDeNombre = new TourDeNombre();

                await _transcription.RelayerAsync(
                    sonDuTour is null ? file.Reader.ReadAllAsync(ct) : sonDuTour.Garder(file.Reader.ReadAllAsync(ct)),
                    async fragment =>
                    {
                        // Null : un provisoire retenu pendant un son (voir AvecLaVoixAsync).
                        // Hors français et anglais du primaire, seule la lecture des nombres est jugée (12/11/2026).
                        var aEmettre = conversationId is null
                            ? fragment
                            : sonDuTour is null
                                ? await AvecLaLectureDeNombreAsync(conversationId.Value, fragment, tourDeNombre)
                                : await AvecLaVoixAsync(conversationId.Value, sonDuTour, fragment, ct);

                        if (aEmettre is not null) await emetteur.EmettreAsync(aEmettre, ct);
                    },
                    secondes =>
                    {
                        _logger.LogInformation(
                            "Audio transcrit : {Secondes:0} s ({Origine}).",
                            secondes, origine);
                        return Task.CompletedTask;
                    },
                    matiereCode,
                    ct);
            }
            catch (OperationCanceledException)
            {
                // L'élève a fermé l'onglet : rien à signaler.
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Echec de la transcription ({Origine}).", origine);

                // LA CAUSE VOYAGE AVEC L'ERREUR — le type de l'exception, rien de
                // plus. Le navigateur la remonte dans son relevé de coupure
                // (mesures/ecoute) : c'est ce qui permettra de lire, dans les
                // logs, si c'est le fournisseur qui refuse ou le réseau qui lâche.
                await emetteur.EnvoyerAsync(
                    new
                    {
                        type = "erreur",
                        message = "La transcription est indisponible.",
                        cause = ex.GetType().Name,
                    },
                    CancellationToken.None);
            }

            file.Writer.TryComplete();

            // ON ANNONCE LA FERMETURE AVANT D'ATTENDRE, PAS APRÈS.
            //
            // C'est cette trame qui apprend au navigateur que son oreille est
            // morte — sans elle il continuerait d'y déverser du son, l'onde
            // allumée, jusqu'à la fin du cours. Et c'est aussi elle qui
            // débloque la réception : le client répond par sa propre trame de
            // fermeture, que le ReceiveAsync en attente reçoit enfin.
            //
            // CloseOutputAsync et non CloseAsync : le second attend la réponse
            // du client, et attendre une réponse pendant qu'une réception est
            // déjà en cours sur la même socket bloque les deux.
            if (navigateur.State == WebSocketState.Open)
            {
                await navigateur.CloseOutputAsync(
                    WebSocketCloseStatus.NormalClosure, "fin d'écoute", CancellationToken.None);
            }

            // Un client qui ne répond pas ne doit pas retenir la requête pour
            // autant. Passé ce délai, on coupe la réception par le jeton.
            fermeture.CancelAfter(TimeSpan.FromSeconds(5));

            try { await reception; }
            catch (OperationCanceledException) { }
        }

        /// <summary>Lit l'audio du navigateur et le pousse dans la file.</summary>
        private static async Task RecevoirAsync(
            WebSocket navigateur, ChannelWriter<BlocAudio> file, EmetteurNavigateur emetteur,
            CancellationToken ct)
        {
            var tampon = new byte[TailleTampon];

            try
            {
                while (navigateur.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    var recu = await navigateur.ReceiveAsync(new ArraySegment<byte>(tampon), ct);

                    if (recu.MessageType == WebSocketMessageType.Close) break;

                    // Une trame TEXTE n'est pas du son : c'est le navigateur qui
                    // annonce que l'élève s'est tu. Lui seul le sait — il mesure
                    // le niveau sonore, le fournisseur ne fait que le supposer.
                    if (recu.MessageType == WebSocketMessageType.Text)
                    {
                        switch (LireOrdre(tampon.AsSpan(0, recu.Count)))
                        {
                            case "fin_tour":
                                await file.WriteAsync(BlocAudio.Fin(), ct);
                                break;

                            // LE BATTEMENT DU NAVIGATEUR — Camara, le 28/09/2026.
                            // Pendant un long silence, il demande toutes les vingt
                            // secondes si la liaison vit encore ; deux battements
                            // sans réponse, et il rappelle AVANT que l'enfant
                            // reparle, au lieu de perdre son premier tour.
                            case "ping":
                                await emetteur.EnvoyerAsync(new { type = "pong" }, ct);
                                break;
                        }

                        continue;
                    }

                    if (recu.MessageType != WebSocketMessageType.Binary || recu.Count == 0) continue;

                    // Copie obligatoire : le tampon est réutilisé au tour
                    // suivant, et la file garde une référence.
                    await file.WriteAsync(BlocAudio.Son(tampon[..recu.Count].ToArray()), ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }

            // Le relais s'est arrêté et la file a été close pendant qu'on
            // lisait : l'audio suivant n'a plus où aller. C'est un dénouement
            // normal, pas une panne — sans ce filet il remontait en exception
            // et faisait tomber la requête au lieu de la clore.
            catch (ChannelClosedException) { }
            finally
            {
                file.TryComplete();
            }
        }

        /// <summary>
        /// L'ordre porté par une trame texte : « fin_tour », « ping », ou null.
        ///
        /// Lecture volontairement stricte : ce sont les deux seuls ordres qu'un
        /// client puisse donner sur cette liaison, et il n'y a aucune raison d'y
        /// ouvrir un dialecte. Tout le reste est ignoré en silence.
        /// </summary>
        private static string? LireOrdre(ReadOnlySpan<byte> trame)
        {
            try
            {
                using var document = JsonDocument.Parse(Encoding.UTF8.GetString(trame));

                return document.RootElement.TryGetProperty("type", out var type)
                    ? type.GetString()
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// Le son du tour en cours, en mémoire seulement et jamais plus de huit secondes :
        /// au-delà, le tour n'est pas une syllabe, et son son est oublié. La lecture et
        /// la réponse du fournisseur vivent sur deux fils, d'où le verrou.
        /// </summary>
        private sealed class SonDuTour(string langue, bool enLangueEtrangere = false)
        {
            public string Langue { get; } = langue;

            /// <summary>Un cours de langue étrangère : le son se juge par <see cref="PrononciationEnLangue"/> (30/11/2026).</summary>
            public bool EnLangueEtrangere { get; } = enLangueEtrangere;

            private readonly object _verrou = new();
            private MemoryStream _son = new();
            private bool _tropLong;
            private bool? _tourDeSon;

            /// <summary>
            /// Ce tour est-il un son demandé ? Décidé au premier provisoire, gardé jusqu'à la
            /// clôture du tour (<see cref="Prendre"/>) : les provisoires suivants n'interrogent
            /// plus rien.
            /// </summary>
            public async Task<bool> EstUnTourDeSonAsync(Func<Task<bool>> decider)
            {
                lock (_verrou)
                {
                    if (_tourDeSon is bool connu) return connu;
                }

                var verdict = await decider();

                lock (_verrou)
                {
                    _tourDeSon ??= verdict;
                    return _tourDeSon.Value;
                }
            }

            public async IAsyncEnumerable<BlocAudio> Garder(IAsyncEnumerable<BlocAudio> audio)
            {
                await foreach (var bloc in audio)
                {
                    if (!bloc.FinDeTour) Ajouter(bloc.Donnees.Span);
                    yield return bloc;
                }
            }

            /// <summary>Rend le son du tour qui vient de se clore et repart de zéro ; null s'il était trop long.</summary>
            public byte[]? Prendre()
            {
                lock (_verrou)
                {
                    var pcm = _tropLong ? null : _son.ToArray();
                    _son = new MemoryStream();
                    _tropLong = false;
                    _tourDeSon = null;
                    return pcm;
                }
            }

            private void Ajouter(ReadOnlySpan<byte> donnees)
            {
                lock (_verrou)
                {
                    if (_tropLong) return;

                    if (_son.Length + donnees.Length > RegleVerificationSon.OctetsMax)
                    {
                        _tropLong = true;
                        _son = new MemoryStream();
                        return;
                    }

                    _son.Write(donnees);
                }
            }
        }

        /// <summary>
        /// Tout ce qui part vers le navigateur passe par ici, un envoi à la
        /// fois. Une liaison fermée avale l'envoi sans bruit : c'est la
        /// fermeture qui compte, pas la trame qui l'a ratée.
        /// </summary>
        private sealed class EmetteurNavigateur
        {
            private readonly WebSocket _navigateur;
            private readonly SemaphoreSlim _verrou = new(1, 1);

            public EmetteurNavigateur(WebSocket navigateur) => _navigateur = navigateur;

            public Task EmettreAsync(FragmentTranscription fragment, CancellationToken ct)
            {
                object charge = fragment.Erreur is not null
                    ? new { type = "erreur", message = fragment.Erreur }
                    : fragment.Attente
                        ? new { type = "attente" }
                        : fragment.Son
                            ? new { type = "final", texte = fragment.Texte, son = true, juste = fragment.Juste }
                            : new { type = fragment.Final ? "final" : "partiel", texte = fragment.Texte };

                return EnvoyerAsync(charge, ct);
            }

            public async Task EnvoyerAsync(object charge, CancellationToken ct)
            {
                if (_navigateur.State != WebSocketState.Open) return;

                var octets = JsonSerializer.SerializeToUtf8Bytes(charge);

                try
                {
                    await _verrou.WaitAsync(ct);
                    try
                    {
                        if (_navigateur.State != WebSocketState.Open) return;
                        await _navigateur.SendAsync(octets, WebSocketMessageType.Text, true, ct);
                    }
                    finally
                    {
                        _verrou.Release();
                    }
                }
                catch (WebSocketException) { }
                catch (OperationCanceledException) { }
            }
        }
    }
}
