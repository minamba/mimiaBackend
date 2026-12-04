using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Dal.Repositories
{
    public partial class DicteeRepository : IDicteeRepository
    {
        private readonly SchoolWebAppDatabaseContext _context;

        public DicteeRepository(SchoolWebAppDatabaseContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<DicteeEleve?> AjouterAsync(
            int eleveId,
            int conversationId,
            string? titre,
            string? etat,
            string texteDicte,
            string copie,
            string? remarque,
            CancellationToken ct = default)
        {
            // La matière vient de la conversation, jamais du texte du modèle —
            // même garde que pour les fiches et les évaluations.
            var conversation = await _context.Conversations
                .AsNoTracking()
                .Where(c => c.Id == conversationId && c.EleveId == eleveId)
                .Select(c => new { c.Id, c.MatiereId })
                .FirstOrDefaultAsync(ct);

            if (conversation is null) return null;

            var nouvelEtat = EtatDictee.Normaliser(etat);

            // RATTACHER À LA DICTÉE EN ATTENTE, PAS EN OUVRIR UNE SECONDE.
            //
            // Le modèle ne connaît pas l'identifiant de la ligne qu'il a
            // archivée la fois précédente — il ne connaît que le texte qu'il
            // a dicté, redonné à l'identique. On rapproche donc sur CE texte,
            // normalisé, et seulement parmi les dictées encore en attente de
            // cet élève et cette matière : une dictée déjà corrigée ne doit
            // plus jamais être réécrite par une nouvelle, même si le texte se
            // ressemble — deux dictées distinctes peuvent porter les mêmes
            // mots.
            var candidates = await _context.Dictees
                .Where(d =>
                    d.EleveId == eleveId
                    && d.MatiereId == conversation.MatiereId
                    && d.Etat == EtatDictee.EnAttente)
                .Select(d => new { d.Id, d.TexteDicte, d.ConversationId, d.DateCreation })
                .ToListAsync(ct);

            // LA CONVERSATION A-T-ELLE SA PROPRE DICTÉE, COPIE REÇUE ? (v3, voir `DicteeARattacher`) — et depuis quand (#105).
            var (dicteeIci, _, copieIci) = await LireDerniereDicteeAsync(conversationId, eleveId, ct);
            var dicteeIciLe = dicteeIci && copieIci ? await DateDerniereDicteeAsync(conversationId, eleveId, ct) : null;

            // LE TEXTE DOIT CORRESPONDRE — MÊME QUAND IL N'Y EN A QU'UNE.
            //
            // Le modèle ne redonne pas le texte dicté À L'IDENTIQUE : il le
            // régénère de mémoire. Un seul mot qui change — « planté » pour
            // « plantés » — et la clé exacte ne matchait plus rien : une
            // SECONDE ligne s'ouvrait, et la dictée restait « en attente »
            // pour toujours. D'où, jusqu'au 22/11/2026, la règle « une seule
            // dictée en attente : c'est forcément elle ».
            //
            // CETTE RÈGLE A RÉÉCRIT UNE AUTRE DICTÉE — Adam, le 22/11/2026
            // (#58, commentaire 34) : la dictée « chat. » du 21/11, seule en
            // attente, a reçu la copie et l'état de la correction d'une
            // dictée TOUT AUTRE, faite le lendemain. Une dictée en attente qui
            // dort depuis la veille n'est pas « forcément » celle qu'on
            // corrige aujourd'hui.
            //
            // On rapproche donc toujours sur le texte, mais avec tolérance :
            // la clé exacte d'abord, sinon la dictée dont les mots
            // correspondent (à une marque de pluriel ou de féminin près, voir
            // `Correspondance`). Aucune ne correspond : c'est une autre
            // dictée, on en ouvre une nouvelle — on n'écrase rien.
            var idExistante = DicteeARattacher(
                candidates.Select(c => (c.Id, (string?)c.TexteDicte, c.ConversationId, (DateTime?)c.DateCreation)).ToList(),
                texteDicte, conversation.Id, dicteeIci && copieIci, dicteeIciLe);

            var dictee = idExistante is null
                ? null
                : await _context.Dictees.FirstOrDefaultAsync(d => d.Id == idExistante, ct);

            var maintenant = DateTime.UtcNow;

            if (dictee is null)
            {
                // La classe est lue MAINTENANT, pas à la relecture — même
                // raison que sur Evaluation.NiveauScolaireId : le changement
                // de classe ne laisse aucune trace datée, ce qui n'est pas
                // capturé ici est perdu.
                var niveauId = await _context.Eleves
                    .AsNoTracking()
                    .Where(e => e.Id == eleveId)
                    .Select(e => e.NiveauScolaireId)
                    .FirstOrDefaultAsync(ct);

                dictee = new Dictee
                {
                    EleveId = eleveId,
                    MatiereId = conversation.MatiereId,
                    ConversationId = conversation.Id,
                    TexteDicte = texteDicte.Trim(),
                    DateCreation = maintenant,
                    NiveauScolaireId = niveauId == 0 ? null : niveauId,
                };

                _context.Dictees.Add(dictee);
            }

            dictee.Titre = Tronquer(titre, 300) ?? dictee.Titre ?? TitreParDefaut(texteDicte);
            dictee.Copie = copie.Trim();
            dictee.Remarque = Tronquer(remarque, 2000);
            dictee.Etat = nouvelEtat;
            dictee.DateMiseAJour = maintenant;

            await _context.SaveChangesAsync(ct);

            return await _context.Dictees
                .AsNoTracking()
                .Where(d => d.Id == dictee.Id)
                .Select(Projection)
                .FirstAsync(ct);
        }

        /// <summary>
        /// L'élève est parti avant que la dictée en cours n'ait pu être
        /// archivée par le professeur lui-même — « Quitter le cours » ne
        /// produit aucun nouveau message, donc aucune occasion d'écrire
        /// [DICTEE_CORRIGEE]. On reconstitue alors ce qu'on peut, en
        /// `en_attente` : le texte dicté (le vrai, tel qu'il a été prononcé —
        /// pas reformulé par personne), et sa copie si elle est arrivée.
        ///
        /// SANS COPIE, ON N'ARCHIVE RIEN — même règle qu'ailleurs : rien à
        /// comparer, rien à montrer.
        ///
        /// SI CETTE DICTÉE EST DÉJÀ ARCHIVÉE (en attente ou corrigée), ON NE
        /// TOUCHE À RIEN — la correction, plus tard, la retrouvera par son
        /// texte, comme n'importe quelle autre dictée en attente. Ce chemin
        /// ne sert qu'à combler l'ABSENCE de ligne, jamais à en modifier une.
        /// </summary>
        public async Task<DicteeEleve?> ArchiverAbandonneeAsync(
            int conversationId, int eleveId, CancellationToken ct = default)
        {
            var conversation = await _context.Conversations
                .AsNoTracking()
                .Where(c => c.Id == conversationId && c.EleveId == eleveId)
                .Select(c => new { c.Id, c.MatiereId })
                .FirstOrDefaultAsync(ct);

            if (conversation is null) return null;

            // Une quarantaine de messages suffit largement à couvrir une
            // dictée et la tentative de correction qui l'a suivie — pas besoin
            // de remonter plus loin dans une conversation qui vit des mois.
            var messages = await _context.Messages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId)
                .OrderByDescending(m => m.Id)
                .Take(40)
                .Select(m => new { m.Id, m.Role, m.Contenu })
                .ToListAsync(ct);

            messages.Reverse();

            string? texteDicte = null;
            var indexDictee = -1;

            for (var i = messages.Count - 1; i >= 0; i--)
            {
                if (!string.Equals(messages[i].Role, "assistant", StringComparison.OrdinalIgnoreCase))
                    continue;

                var texte = TexteDicteOral(messages[i].Contenu);
                if (texte is null) continue;

                texteDicte = texte;
                indexDictee = i;
                break;
            }

            if (texteDicte is null) return null;

            // L'élève n'en voulait plus : on ne la recrée surtout pas à son
            // départ — c'est exactement la trace qu'il a demandé d'effacer.
            if (messages.Skip(indexDictee + 1)
                .Any(m => EstDuProfesseur(m.Role) && SupprimeLaDerniere(m.Contenu)))
                return null;

            var cle = CleDictee(texteDicte);

            var textesExistants = await _context.Dictees
                .AsNoTracking()
                .Where(d => d.EleveId == eleveId && d.MatiereId == conversation.MatiereId)
                .Select(d => d.TexteDicte)
                .ToListAsync(ct);

            // Déjà archivée — en attente ou corrigée, peu importe : ce chemin
            // ne comble qu'une ligne ABSENTE, jamais n'en modifie une.
            if (textesExistants.Any(t => CleDictee(t) == cle)) return null;

            // Sa copie, arrivée après la dictée — tapée, ou en photo.
            var messagesApres = messages.Skip(indexDictee + 1)
                .Where(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (messagesApres.Count == 0) return null;

            var idsApres = messagesApres.Select(m => m.Id).ToList();
            var idsAvecPiece = (await _context.PiecesJointes
                .AsNoTracking()
                .Where(p => p.MessageId != null && idsApres.Contains(p.MessageId.Value))
                .Select(p => p.MessageId!.Value)
                .ToListAsync(ct))
                .ToHashSet();

            // LA PHOTO PASSE AVANT TOUT AUTRE MESSAGE, MÊME PLUS LOIN.
            //
            // Sans cette priorité, un premier message de correction un peu
            // long — une réponse de l'élève à la question du professeur,
            // « il est placé avant » — passait pour la copie, et la vraie
            // photo envoyée juste après n'était jamais regardée. Relevé en
            // séance : la dictée archivée portait comme « copie » la réponse
            // d'un élève à une question, jamais son texte manuscrit.
            var messagePhoto = messagesApres.FirstOrDefault(m => idsAvecPiece.Contains(m.Id));

            string? copie = messagePhoto is not null
                ? "(La copie est arrivée en photo, mais n'a pas encore été relue par le professeur.)"
                : null;

            // SANS PHOTO, SEULE UNE COPIE RENDUE AU CLAVIER COMPTE — celle que
            // l'écran a marquée comme telle au moment du rendu.
            //
            // On retombait auparavant sur le premier message « juste assez
            // long » : une dictée interrompue pendant la lecture s'archivait
            // alors avec « tu peux répéter la dernière phrase ? » en guise de
            // copie. Depuis le 11/09/2026, une dictée sans copie est annulée,
            // pas archivée.
            copie ??= messagesApres
                .Where(m => EstCopieClavier(m.Contenu))
                .Select(m => TexteUtile(m.Contenu))
                .LastOrDefault(t => t is not null);

            // Rien n'est jamais arrivé : rien à archiver, comme si la dictée
            // n'avait pas eu lieu.
            if (copie is null) return null;

            var niveauId = await _context.Eleves
                .AsNoTracking()
                .Where(e => e.Id == eleveId)
                .Select(e => e.NiveauScolaireId)
                .FirstOrDefaultAsync(ct);

            var maintenant = DateTime.UtcNow;

            var dictee = new Dictee
            {
                EleveId = eleveId,
                MatiereId = conversation.MatiereId,
                ConversationId = conversation.Id,
                TexteDicte = texteDicte.Trim(),
                Titre = TitreParDefaut(texteDicte),
                Copie = copie,
                Remarque = "La séance s'est terminée avant la correction — elle reprendra au "
                    + "prochain cours.",
                Etat = EtatDictee.EnAttente,
                DateCreation = maintenant,
                DateMiseAJour = maintenant,
                NiveauScolaireId = niveauId == 0 ? null : niveauId,
            };

            _context.Dictees.Add(dictee);
            await _context.SaveChangesAsync(ct);

            return await _context.Dictees
                .AsNoTracking()
                .Where(d => d.Id == dictee.Id)
                .Select(Projection)
                .FirstAsync(ct);
        }

        /// <summary>
        /// Combien de messages on relit pour retrouver la dernière dictée.
        /// Une dictée, sa relecture et sa correction tiennent dans bien moins ;
        /// la marge couvre une correction qui s'étire sur toute une séance.
        /// </summary>
        private const int FenetreDerniereDictee = 200;

        /// <summary>
        /// Au-delà de ce nombre de messages du professeur sans copie, la
        /// dictée n'a pas été interrompue : elle a été laissée de côté — l'élève
        /// a préféré autre chose, et le professeur a suivi.
        /// </summary>
        private const int MessagesProfesseurMaxSansCopie = 3;

        private sealed record MessageLu(int Id, string? Role, string? Contenu);

        private static bool EstDuProfesseur(string? role) =>
            string.Equals(role, "assistant", StringComparison.OrdinalIgnoreCase);

        private static bool Contient(string? contenu, string marqueur) =>
            contenu?.Contains(marqueur, StringComparison.OrdinalIgnoreCase) == true;

        [GeneratedRegex(@"\[DICTEE_SUPPRIMEE\](?<corps>.*?)\[/DICTEE_SUPPRIMEE\]",
            RegexOptions.Singleline | RegexOptions.IgnoreCase)]
        private static partial Regex Suppression();

        /// <summary>
        /// Le professeur a déclaré que l'élève ne veut plus de la DERNIÈRE
        /// dictée — le bloc sans numéro. Un bloc numéroté vise une dictée
        /// archivée précise, pas celle en cours.
        /// </summary>
        private static bool SupprimeLaDerniere(string? contenu) =>
            !string.IsNullOrEmpty(contenu)
            && Suppression().Matches(contenu).Any(m => !m.Groups["corps"].Value.Any(char.IsDigit));

        /// <summary>
        /// LA DICTÉE EN ATTENTE À LAQUELLE RATTACHER UNE CORRECTION — ou null :
        /// aucune ne correspond, c'est une autre dictée (22/11/2026).
        ///
        /// La clé exacte d'abord (la plus récente à égalité) ; sinon, s'il n'y
        /// en a qu'une, la <see cref="Correspondance"/>. JAMAIS « la seule en
        /// attente » par défaut : c'est ce qui a réécrit la dictée « chat. » de
        /// la veille avec la copie d'une dictée faite le lendemain (#58,
        /// commentaire 34).
        ///
        /// PLUSIEURS EN ATTENTE : LA CLÉ EXACTE SEULEMENT (v2, contrôle d'Omar
        /// du 22/11/2026) — c'était la règle du master, et elle reste : entre
        /// deux dictées en attente, un rapprochement approché peut choisir la
        /// mauvaise. Aucune clé exacte : une nouvelle dictée, rien n'est écrasé.
        ///
        /// GARDE CONDITIONNELLE (v3, contrôle d'Omar du 23/11/2026) : le
        /// rapprochement APPROCHÉ vers une dictée d'une AUTRE conversation n'est
        /// permis que si la conversation courante n'a pas sa propre dictée avec
        /// copie reçue. « Le petit chat dort. » en attente d'hier ne reçoit pas
        /// la correction de « Le petit chat joue. », dictée et rendue aujourd'hui.
        /// Une dictée corrigée au cours SUIVANT, sans nouvelle dictée, reste
        /// rattachée (la raison d'origine : « planté » pour « plantés »).
        ///
        /// UNE DICTÉE EN ATTENTE PLUS ANCIENNE QUE LA DERNIÈRE DICTÉE DE CE COURS (signalement #105, 30/11/2026) :
        /// la conversation d'une matière vit des mois, « même conversation » ne veut pas dire « même dictée ».
        /// Si ce cours a dicté une NOUVELLE dictée, copie reçue, APRÈS l'archivage de la dictée en attente, c'est
        /// la nouvelle qu'on corrige : l'ancienne ne la reçoit que si ses mots pleins sont LES MÊMES (« planté » /
        /// « plantés » — score 1.0 de <see cref="Correspondance"/>). Sinon « chat, noir, grand, petit, lit » en
        /// attente recevait la copie de « Le petit chat noir dort sur le lit », et l'enfant perdait sa copie.
        /// </summary>
        internal static int? DicteeARattacher(
            IReadOnlyList<(int Id, string? TexteDicte, int ConversationId, DateTime? CreeeLe)> enAttente,
            string? texteDicte, int conversationId, bool dicteePropreAvecCopie, DateTime? derniereDicteeIciLe = null)
        {
            var exacte = CleDictee(texteDicte);
            if (exacte.Length == 0) return null;

            var memeTexte = enAttente
                .Where(c => CleDictee(c.TexteDicte) == exacte)
                .Select(c => (int?)c.Id)
                .Max();

            if (memeTexte is not null || enAttente.Count != 1) return memeTexte;

            var seule = enAttente[0];
            if (seule.ConversationId != conversationId && dicteePropreAvecCopie) return null;

            if (dicteePropreAvecCopie
                && derniereDicteeIciLe is DateTime dicteeIci
                && seule.CreeeLe is DateTime creeeLe
                && creeeLe < dicteeIci)
            {
                return Correspondance(seule.TexteDicte, texteDicte) is >= 1.0 ? seule.Id : null;
            }

            return Correspondance(seule.TexteDicte, texteDicte) is null ? null : seule.Id;
        }

        /// <summary>
        /// Quand le professeur a dicté, pour la dernière fois, dans cette conversation (dernier message qui porte
        /// un bloc [DICTEE]) — null s'il n'y en a pas dans la fenêtre. Voir <see cref="DicteeARattacher"/> (#105).
        /// </summary>
        private async Task<DateTime?> DateDerniereDicteeAsync(int conversationId, int eleveId, CancellationToken ct)
        {
            var messages = await _context.Messages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId && m.Conversation!.EleveId == eleveId)
                .OrderByDescending(m => m.Id)
                .Take(FenetreDerniereDictee)
                .Select(m => new { m.Role, m.Contenu, m.DateCreation })
                .ToListAsync(ct);

            return messages
                .Where(m => EstDuProfesseur(m.Role) && TexteDicteOral(m.Contenu) is not null)
                .Select(m => (DateTime?)m.DateCreation)
                .FirstOrDefault();
        }

        /// <summary>
        /// Les dictées en attente qui sont CELLE dont on parle — pour la
        /// SUPPRIMER. La clé exacte ; sinon, s'il n'y en a qu'une, la
        /// <see cref="Correspondance"/> corrigée — et SEULEMENT DANS LA MÊME
        /// CONVERSATION (v3, contrôle d'Omar du 23/11/2026) : une suppression
        /// ne se rattrape pas, une dictée d'un autre cours ne part jamais sur
        /// un texte approché. Avant le 22/11/2026, l'ancienne ressemblance
        /// (« la moitié du plus court ») faisait supprimer la dictée « chat. »
        /// avec une dictée de mots qui contenait « chat ».
        /// </summary>
        internal static List<int> DicteesCorrespondantes(
            IReadOnlyList<(int Id, string? TexteDicte, int ConversationId)> enAttente, string? texteDicte,
            int conversationId)
        {
            var exacte = CleDictee(texteDicte);
            if (exacte.Length == 0) return [];

            var memeTexte = enAttente.Where(c => CleDictee(c.TexteDicte) == exacte).Select(c => c.Id).ToList();
            if (memeTexte.Count > 0 || enAttente.Count != 1) return memeTexte;

            var seule = enAttente[0];
            if (seule.ConversationId != conversationId) return [];

            return Correspondance(seule.TexteDicte, texteDicte) is null ? [] : [seule.Id];
        }

        /// <summary>
        /// Deux textes de dictée assez proches pour être la même — la règle du
        /// master, gardée pour <see cref="PeutArchiverAsync"/> seulement (v3,
        /// décision du coordinateur du 23/11/2026, B9) : plusieurs dictées en
        /// attente et un texte approché, l'archivage est permis, et
        /// <see cref="AjouterAsync"/> ouvre alors une nouvelle dictée.
        /// </summary>
        private static bool Ressemblent(HashSet<string> a, HashSet<string> b) =>
            a.Count > 0 && b.Count > 0
            && a.Count(b.Contains) * 2 >= Math.Min(a.Count, b.Count);

        /// <summary>
        /// À quel point le texte d'une dictée archivée est CELUI qu'on corrige —
        /// null s'il ne l'est pas.
        ///
        /// SEULS LES MOTS PLEINS COMPTENT (v2, contrôle d'Omar du 22/11/2026) :
        /// « le », « est », « dans » sont dans toutes les phrases. Les compter
        /// faisait correspondre « Le petit chat est dans le jardin. » et « Le
        /// petit chien est dans la cour. ». Liste <see cref="MotsOutils"/>, la
        /// même que celle de l'écran (`ligneDeCopie.js`).
        ///
        /// TROIS BORNES, ET IL EN FAUT TROIS :
        ///   - DEUX mots pleins communs au moins : un seul ne dit pas que c'est
        ///     le même texte (« chat. » contre une dictée de mots qui contient
        ///     « chat ») ;
        ///   - PLUS de la moitié des mots pleins du plus court : le modèle
        ///     régénère le texte (« planté » pour « plantés »), et une dictée
        ///     archivée au départ de l'élève peut ne porter que le dernier
        ///     passage dicté ;
        ///   - un quart au moins des mots pleins du plus long.
        /// Exception : les mêmes mots pleins des deux côtés (« chat. » et
        /// « chats. ») — c'est le même texte, même s'il n'a qu'un mot.
        ///
        /// Les mots sont comparés à leur racine (pluriel et e final retirés) :
        /// « chat » et « chats », « planté » et « plantés » sont le même mot.
        /// </summary>
        internal static double? Correspondance(string? archive, string? texteDicte)
        {
            if (string.IsNullOrWhiteSpace(archive) || string.IsNullOrWhiteSpace(texteDicte)) return null;

            // Mot pour mot : c'est elle, sans discussion.
            if (CleDictee(archive) == CleDictee(texteDicte)) return 2.0;

            var a = Racines(archive);
            var b = Racines(texteDicte);
            if (a.Count == 0 || b.Count == 0) return null;

            if (a.SetEquals(b)) return 1.0;

            var communs = a.Count(b.Contains);

            if (communs < 2) return null;
            if (communs * 2 <= Math.Min(a.Count, b.Count)) return null;
            if (communs * 4 < Math.Max(a.Count, b.Count)) return null;

            return (double)communs / Math.Max(a.Count, b.Count);
        }

        /// <summary>
        /// Les mots qui ne disent rien du texte : ils sont dans toutes les
        /// phrases. Même liste que `MOTS_OUTILS` de l'écran
        /// (`src/lib/storage/ligneDeCopie.js`), écritures de CP comprises.
        /// </summary>
        internal static readonly HashSet<string> MotsOutils =
        [
            "le", "la", "les", "l", "un", "une", "des", "de", "du", "d", "au", "aux",
            "et", "ou", "a", "en", "dans", "sur", "sous", "pour", "par", "avec", "sans",
            "je", "j", "tu", "il", "elle", "on", "nous", "vous", "ils", "elles",
            "me", "m", "te", "t", "se", "s", "ne", "n", "pas", "plus", "que", "qu", "qui",
            "ce", "c", "cette", "ces", "mon", "ma", "mes", "ton", "ta", "tes", "son", "sa", "ses",
            "est", "es", "suis", "sont", "y",
            "o", "lo", "e",
        ];

        /// <summary>
        /// Les mots PLEINS d'un texte, ramenés à leur racine — voir
        /// <see cref="Racine"/> et <see cref="MotsOutils"/>.
        /// </summary>
        private static HashSet<string> Racines(string texte) =>
            Mots(texte).Where(m => !MotsOutils.Contains(m)).Select(Racine).ToHashSet();

        /// <summary>
        /// Le mot sans sa marque de pluriel ni son e final : « plantés » →
        /// « plant », « chats » → « chat ». Les mots de trois lettres ou moins
        /// restent tels quels (« riz », « sac », « les »).
        /// </summary>
        private static string Racine(string mot)
        {
            var racine = mot;
            if (racine.Length > 3 && (racine.EndsWith('s') || racine.EndsWith('x'))) racine = racine[..^1];
            if (racine.Length > 3 && racine.EndsWith('e')) racine = racine[..^1];
            return racine;
        }

        /// <summary>
        /// La copie rendue au clavier : l'écran la marque au moment du rendu,
        /// et c'est le seul message de l'élève qui porte ce marqueur.
        /// </summary>
        private static bool EstCopieClavier(string? contenu) =>
            Contient(contenu, "[DICTÉE AU CLAVIER");

        /// <summary>
        /// La dernière dictée de la conversation : les messages qui l'ont
        /// suivie, et si sa copie est vraiment arrivée — rendue au clavier, ou
        /// en photo. Rien d'autre ne compte comme copie.
        /// </summary>
        private async Task<(bool Existe, List<MessageLu> Apres, bool CopieRecue)> LireDerniereDicteeAsync(
            int conversationId, int eleveId, CancellationToken ct)
        {
            var messages = await _context.Messages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId && m.Conversation!.EleveId == eleveId)
                .OrderByDescending(m => m.Id)
                .Take(FenetreDerniereDictee)
                .Select(m => new MessageLu(m.Id, m.Role, m.Contenu))
                .ToListAsync(ct);

            messages.Reverse();

            var index = messages.FindLastIndex(
                m => EstDuProfesseur(m.Role) && TexteDicteOral(m.Contenu) is not null);

            if (index < 0) return (false, [], false);

            var apres = messages.Skip(index + 1).ToList();
            var deLEleve = apres.Where(m => !EstDuProfesseur(m.Role)).ToList();

            if (deLEleve.Any(m => EstCopieClavier(m.Contenu))) return (true, apres, true);

            var ids = deLEleve.Select(m => m.Id).ToList();

            var photo = ids.Count > 0 && await _context.PiecesJointes
                .AsNoTracking()
                .AnyAsync(p => p.MessageId != null && ids.Contains(p.MessageId.Value), ct);

            return (true, apres, photo);
        }

        public async Task<InterruptionDictee> EtatInterruptionAsync(
            int conversationId, int eleveId, CancellationToken ct = default)
        {
            var (existe, apres, copieRecue) = await LireDerniereDicteeAsync(conversationId, eleveId, ct);
            if (!existe) return InterruptionDictee.Aucune;

            // Corrigée : elle est allée au bout.
            if (apres.Any(m => EstDuProfesseur(m.Role) && Contient(m.Contenu, "[DICTEE_CORRIGEE]")))
                return InterruptionDictee.Aucune;

            // L'élève n'en voulait plus : elle n'existe plus, rien à annoncer.
            if (apres.Any(m => EstDuProfesseur(m.Role) && SupprimeLaDerniere(m.Contenu)))
                return InterruptionDictee.Aucune;

            // Déjà déclarée perdue. Elle reste « à annoncer » tant que l'élève
            // n'a pas reparlé : c'est son retour qui doit l'apprendre, pas le
            // compte rendu écrit après son départ.
            var abandon = apres.FindLastIndex(
                m => EstDuProfesseur(m.Role) && Contient(m.Contenu, MarqueursDictee.Abandon));

            if (abandon >= 0)
            {
                return apres.Skip(abandon + 1).Any(m => !EstDuProfesseur(m.Role))
                    ? InterruptionDictee.Aucune
                    : InterruptionDictee.DejaNotee;
            }

            // Sa copie est là : ce n'est pas une interruption, c'est une
            // dictée en attente de correction — elle, s'archive.
            if (copieRecue) return InterruptionDictee.Aucune;

            if (apres.Count(m => EstDuProfesseur(m.Role)) > MessagesProfesseurMaxSansCopie)
                return InterruptionDictee.Aucune;

            return InterruptionDictee.ANoter;
        }

        public async Task<bool> PeutArchiverAsync(
            int conversationId, int eleveId, string texteDicte, CancellationToken ct = default)
        {
            var (existe, apres, copieRecue) = await LireDerniereDicteeAsync(conversationId, eleveId, ct);

            // Une dictée dont l'élève n'a plus voulu ne s'archive jamais, même
            // si sa copie était arrivée : elle a été supprimée de partout.
            var supprimee = apres.Any(m => EstDuProfesseur(m.Role) && SupprimeLaDerniere(m.Contenu));

            if (existe && copieRecue && !supprimee) return true;

            // Pas de copie pour la dernière : il peut encore s'agir de corriger
            // une dictée plus ancienne, restée en attente. On l'admet si le
            // texte déclaré lui ressemble — le modèle le redonne rarement au
            // mot près, jamais au point d'en changer la moitié.
            var matiereId = await _context.Conversations
                .AsNoTracking()
                .Where(c => c.Id == conversationId && c.EleveId == eleveId)
                .Select(c => (int?)c.MatiereId)
                .FirstOrDefaultAsync(ct);

            if (matiereId is null) return false;

            var attendus = Mots(texteDicte);
            if (attendus.Count == 0) return false;

            var enAttente = await _context.Dictees
                .AsNoTracking()
                .Where(d => d.EleveId == eleveId
                            && d.MatiereId == matiereId
                            && d.Etat == EtatDictee.EnAttente)
                .Select(d => new { d.Id, d.TexteDicte, d.ConversationId, d.DateCreation })
                .ToListAsync(ct);

            // RÈGLE DU MASTER (v3, B9) : autoriser l'archivage n'écrase rien —
            // c'est `AjouterAsync` qui décide du rattachement, et il ouvre une
            // nouvelle dictée quand aucune ne correspond. Elle est GARDÉE telle
            // quelle, plus ce que `AjouterAsync` saurait rattacher (« chats. »
            // pour « chat. ») : jamais un NON là où le master disait OUI.
            return enAttente.Any(d => Ressemblent(Mots(d.TexteDicte), attendus))
                || DicteeARattacher(
                    enAttente.Select(d => (d.Id, (string?)d.TexteDicte, d.ConversationId, (DateTime?)d.DateCreation))
                        .ToList(), texteDicte, conversationId, existe && copieRecue) is not null;
        }

        public async Task<int> SupprimerAsync(
            int conversationId, int eleveId, int? dicteeId, CancellationToken ct = default)
        {
            var conversation = await _context.Conversations
                .AsNoTracking()
                .Where(c => c.Id == conversationId && c.EleveId == eleveId)
                .Select(c => new { c.MatiereId })
                .FirstOrDefaultAsync(ct);

            if (conversation is null) return 0;

            List<Dictee> cibles;

            if (dicteeId is int id)
            {
                cibles = await _context.Dictees
                    .Where(d => d.Id == id && d.EleveId == eleveId && d.Etat == EtatDictee.EnAttente)
                    .ToListAsync(ct);
            }
            else
            {
                // La dernière dictée de la conversation : si sa copie était
                // arrivée, elle a pu être archivée « en attente ». On la
                // retrouve par son texte. Si elle ne l'a jamais été, il n'y a
                // rien à supprimer — le bloc, resté dans le message, suffit à
                // ce qu'elle ne le soit jamais.
                var messages = await _context.Messages
                    .AsNoTracking()
                    .Where(m => m.ConversationId == conversationId && m.Conversation!.EleveId == eleveId)
                    .OrderByDescending(m => m.Id)
                    .Take(FenetreDerniereDictee)
                    .Select(m => new { m.Role, m.Contenu })
                    .ToListAsync(ct);

                var texte = messages
                    .Where(m => EstDuProfesseur(m.Role))
                    .Select(m => TexteDicteOral(m.Contenu))
                    .FirstOrDefault(t => t is not null);

                if (texte is null) return 0;

                var enAttente = await _context.Dictees
                    .Where(d => d.EleveId == eleveId
                                && d.MatiereId == conversation.MatiereId
                                && d.Etat == EtatDictee.EnAttente)
                    .ToListAsync(ct);

                // Même règle que le rattachement (22/11/2026) : l'ancienne
                // ressemblance supprimait aussi la dictée « chat. » de la veille
                // quand l'élève ne voulait plus d'une dictée de mots qui
                // contenait « chat ».
                var ids = DicteesCorrespondantes(
                    enAttente.Select(d => (d.Id, (string?)d.TexteDicte, d.ConversationId)).ToList(), texte,
                    conversationId);

                cibles = enAttente.Where(d => ids.Contains(d.Id)).ToList();
            }

            if (cibles.Count == 0) return 0;

            _context.Dictees.RemoveRange(cibles);
            await _context.SaveChangesAsync(ct);

            return cibles.Count;
        }

        /// <summary>
        /// UNE DICTÉE SANS TITRE PREND LE DÉBUT DE SON TEXTE.
        ///
        /// Relevé par Camara le 11/09/2026 : dans « Mes dictées », une ligne
        /// intitulée « Dictée », entre « Le chat qui dormait » et « Karim le
        /// jour de l'examen ». Le titre vient du bloc du professeur ; quand il
        /// ne l'écrit pas, les six premiers mots disent au moins de quoi il
        /// s'agit.
        /// </summary>
        private static string? TitreParDefaut(string? texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) return null;

            var premierePhrase = texte.Split(['.', '!', '?', '\n'], 2)[0].Trim();
            var mots = premierePhrase.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            return mots.Length <= 6
                ? premierePhrase
                : string.Join(' ', mots.Take(6)) + "…";
        }

        private const string RemarqueCorrigeeEnSeance =
            "Corrigée en séance, avec les erreurs reprises une à une.";

        private const string DebutRemarqueSansCorrection = "La séance s'est terminée avant la correction";

        /// <summary>Deux textes de dictée QUASI identiques — plus strict que <see cref="Ressemblent"/>.</summary>
        private static bool Identiques(HashSet<string> a, HashSet<string> b) =>
            a.Count > 0 && b.Count > 0
            && a.Count(b.Contains) * 10 >= Math.Max(a.Count, b.Count) * 8;

        [GeneratedRegex(@"\[ARDOISE\](?<corps>.*?)\[/ARDOISE\]",
            RegexOptions.Singleline | RegexOptions.IgnoreCase)]
        private static partial Regex Ardoise();

        [GeneratedRegex(@"^\s*(la\s+)?dict[ée]e\s*:?\s*$", RegexOptions.IgnoreCase)]
        private static partial Regex TitreDicteeTableau();

        [GeneratedRegex(@"^\s*(ta\s+)?copie\s*:?\s*$", RegexOptions.IgnoreCase)]
        private static partial Regex TitreCopieTableau();

        /// <summary>
        /// La copie telle qu'elle a été posée la PREMIÈRE fois au tableau,
        /// sous « Ta copie » — au cahier, c'est la retranscription de la
        /// photo, faite avant toute correction.
        /// </summary>
        private static string? CopieDuTableau(IEnumerable<MessageLu> messages)
        {
            foreach (var message in messages.Where(m => EstDuProfesseur(m.Role)))
            {
                foreach (Match bloc in Ardoise().Matches(message.Contenu ?? ""))
                {
                    var lignes = bloc.Groups["corps"].Value.Split('\n');
                    var dictee = Array.FindIndex(lignes, l => TitreDicteeTableau().IsMatch(l));
                    if (dictee < 0) continue;

                    var copie = Array.FindIndex(lignes, dictee + 1, l => TitreCopieTableau().IsMatch(l));
                    if (copie < 0) continue;

                    var texte = string.Join('\n', lignes.Skip(copie + 1)).Trim();
                    if (!string.IsNullOrWhiteSpace(texte)) return texte;
                }
            }

            return null;
        }

        public async Task<DicteeEleve?> MarquerRepriseCorrigeeAsync(
            int dicteeId, int eleveId, CancellationToken ct = default)
        {
            var dictee = await _context.Dictees
                .FirstOrDefaultAsync(d => d.Id == dicteeId && d.EleveId == eleveId && d.Etat == EtatDictee.EnAttente, ct);

            if (dictee is null) return null;

            // La remarque d'une dictée en attente dit ce qui RESTE à revoir (« il manque encore le « t » final ») :
            // une fois tout réécrit juste, elle est fausse — la fiche du parent la montrerait encore (#117).
            dictee.Etat = EtatDictee.Corrigee;
            dictee.Remarque = RemarqueCorrigeeEnSeance;
            dictee.Titre ??= TitreParDefaut(dictee.TexteDicte);
            dictee.DateMiseAJour = DateTime.UtcNow;

            await _context.SaveChangesAsync(ct);

            return await _context.Dictees
                .AsNoTracking()
                .Where(d => d.Id == dictee.Id)
                .Select(Projection)
                .FirstAsync(ct);
        }

        public async Task<DicteeEleve?> ConstaterCorrectionAsync(
            int conversationId, int eleveId, CancellationToken ct = default)
        {
            var (existe, apres, copieRecue) = await LireDerniereDicteeAsync(conversationId, eleveId, ct);
            if (!existe || !copieRecue) return null;

            if (apres.Any(m => EstDuProfesseur(m.Role) && SupprimeLaDerniere(m.Contenu))) return null;

            var conversation = await _context.Conversations
                .AsNoTracking()
                .Where(c => c.Id == conversationId && c.EleveId == eleveId)
                .Select(c => new { c.Id, c.MatiereId })
                .FirstOrDefaultAsync(ct);

            if (conversation is null) return null;

            var texte = await TexteDicteCompletAsync(conversationId, eleveId, ct);
            if (string.IsNullOrWhiteSpace(texte)) return null;

            var attendus = Mots(texte);
            var maintenant = DateTime.UtcNow;

            var siennes = await _context.Dictees
                .Where(d => d.EleveId == eleveId && d.MatiereId == conversation.MatiereId)
                .ToListAsync(ct);

            // Déjà corrigée : rien à faire.
            if (siennes.Any(d => d.Etat == EtatDictee.Corrigee && Identiques(Mots(d.TexteDicte), attendus)))
                return null;

            var copieTableau = CopieDuTableau(apres);

            // Archivée en attente — le plus souvent au départ de l'élève : elle
            // passe corrigée, et perd la remarque qui disait le contraire.
            //
            // MÊME RAPPROCHEMENT QUE `AjouterAsync` (22/11/2026) : « un mot en
            // commun avec la plus courte » faisait passer « corrigée » la
            // dictée « chat. » de la veille dès qu'une dictée de mots
            // contenant « chat » était corrigée aujourd'hui.
            // #105 : une dictée en attente archivée AVANT la dernière dictée de ce cours n'est pas celle-ci.
            var idExistante = DicteeARattacher(
                siennes.Where(d => d.Etat == EtatDictee.EnAttente)
                    .Select(d => (d.Id, (string?)d.TexteDicte, d.ConversationId, (DateTime?)d.DateCreation)).ToList(),
                texte, conversationId, dicteePropreAvecCopie: true,
                await DateDerniereDicteeAsync(conversationId, eleveId, ct));

            var existante = siennes.FirstOrDefault(d => d.Id == idExistante);

            var dictee = existante;

            if (dictee is null)
            {
                var copie = apres
                    .Where(m => !EstDuProfesseur(m.Role) && EstCopieClavier(m.Contenu))
                    .Select(m => TexteUtile(m.Contenu))
                    .LastOrDefault(t => t is not null)
                    ?? copieTableau;

                if (copie is null) return null;

                var niveauId = await _context.Eleves
                    .AsNoTracking()
                    .Where(e => e.Id == eleveId)
                    .Select(e => e.NiveauScolaireId)
                    .FirstOrDefaultAsync(ct);

                dictee = new Dictee
                {
                    EleveId = eleveId,
                    MatiereId = conversation.MatiereId,
                    ConversationId = conversation.Id,
                    TexteDicte = texte.Trim(),
                    Copie = copie,
                    DateCreation = maintenant,
                    NiveauScolaireId = niveauId == 0 ? null : niveauId,
                };

                _context.Dictees.Add(dictee);
            }
            else if (dictee.Copie.StartsWith("(La copie est arrivée en photo", StringComparison.Ordinal)
                     && copieTableau is not null)
            {
                // Au cahier : la retranscription du tableau vaut mieux que la
                // mention « arrivée en photo » — c'est elle qui porte les badges.
                dictee.Copie = copieTableau;
            }

            dictee.Etat = EtatDictee.Corrigee;
            dictee.Titre ??= TitreParDefaut(dictee.TexteDicte);

            if (string.IsNullOrWhiteSpace(dictee.Remarque)
                || dictee.Remarque.StartsWith(DebutRemarqueSansCorrection, StringComparison.Ordinal))
            {
                dictee.Remarque = RemarqueCorrigeeEnSeance;
            }

            dictee.DateMiseAJour = maintenant;

            await _context.SaveChangesAsync(ct);

            return await _context.Dictees
                .AsNoTracking()
                .Where(d => d.Id == dictee.Id)
                .Select(Projection)
                .FirstAsync(ct);
        }

        /// <summary>
        /// Le texte du DERNIER bloc [DICTEE] (ou [DICTEE:CLAVIER]) de ce
        /// message — celui, purement vocal, qui pilote le débit lent côté
        /// client (voir `ardoise.js`). Distinct du bloc [DICTEE_CORRIGEE] lu
        /// par <see cref="LecteurDictee"/> : ceci est le texte tel qu'il a
        /// été dicté à l'oral, jamais encore une archive.
        /// </summary>
        private static string? TexteDicteOral(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;

            var correspondances = System.Text.RegularExpressions.Regex.Matches(
                message, @"\[DICTEE(?::CLAVIER)?\](?<corps>.*?)\[/DICTEE\]",
                System.Text.RegularExpressions.RegexOptions.Singleline
                    | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            if (correspondances.Count == 0) return null;

            var texte = correspondances[^1].Groups["corps"].Value.Trim();
            return string.IsNullOrWhiteSpace(texte) ? null : texte;
        }

        /// <summary>
        /// Ce qu'un message de l'élève porte de réellement écrit, une fois
        /// le marqueur technique de dictée au cahier retiré — ou null s'il ne
        /// reste rien (copie vide).
        ///
        /// #135 : PLUS AUCUN SEUIL DE LONGUEUR. Il n'est appelé que sur une copie
        /// que l'écran a MARQUÉE comme rendue au clavier : c'est le marqueur qui
        /// prouve que c'est une copie, pas sa longueur. L'ancien seuil (15
        /// caractères, hérité du temps où l'on devinait la copie parmi les
        /// messages) jetait les copies courtes d'une dictée de mots — « lou ra
        /// dent » (11) : la dictée quittée pendant sa correction n'était jamais
        /// archivée, et la reprise n'avait aucune ligne pour redemander « rat ».
        /// </summary>
        internal static string? TexteUtile(string? contenu)
        {
            if (string.IsNullOrWhiteSpace(contenu)) return null;

            var sansMarqueur = System.Text.RegularExpressions.Regex.Replace(
                contenu, @"\n?\[DICTÉE AU (?:CAHIER|CLAVIER)[^\]]*\]$", string.Empty,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();

            return sansMarqueur.Length > 0 ? sansMarqueur : null;
        }

        public async Task<IEnumerable<DicteeEleve>> GetParMatiereAsync(
            int eleveId, int matiereId, CancellationToken ct = default) =>
            await _context.Dictees
                .AsNoTracking()
                .Where(d => d.EleveId == eleveId && d.MatiereId == matiereId)
                .OrderByDescending(d => d.DateMiseAJour)
                .Select(Projection)
                .ToListAsync(ct);

        public async Task<IReadOnlyList<string>> MessagesEleveDepuisAsync(
            int eleveId, int matiereId, DateTime depuis, CancellationToken ct = default)
        {
            var messages = await _context.Messages
                .AsNoTracking()
                .Where(m => m.Conversation!.EleveId == eleveId
                    && m.Conversation.MatiereId == matiereId
                    && m.DateCreation >= depuis
                    && m.Role != "assistant"
                    && m.Contenu != null)
                .OrderByDescending(m => m.Id)
                .Take(200)
                .Select(m => m.Contenu!)
                .ToListAsync(ct);

            messages.Reverse();
            return messages;
        }

        public async Task<IReadOnlyList<(string? Role, string? Contenu)>> FilDepuisAsync(
            int eleveId, int matiereId, DateTime depuis, CancellationToken ct = default)
        {
            var messages = await _context.Messages
                .AsNoTracking()
                .Where(m => m.Conversation!.EleveId == eleveId
                    && m.Conversation.MatiereId == matiereId
                    && m.DateCreation >= depuis
                    && m.Contenu != null)
                .OrderByDescending(m => m.Id)
                .Take(400)
                .Select(m => new { m.Role, m.Contenu })
                .ToListAsync(ct);

            messages.Reverse();
            return messages.Select(m => ((string?)m.Role, (string?)m.Contenu)).ToList();
        }

        public async Task<DateTime> DateDeLaCopieAsync(
            int conversationId, int eleveId, DateTime repli, CancellationToken ct = default)
        {
            var messages = await _context.Messages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId && m.Conversation!.EleveId == eleveId
                    && m.DateCreation <= repli)
                .OrderByDescending(m => m.Id)
                .Take(FenetreDerniereDictee)
                .Select(m => new { m.Role, m.Contenu, m.DateCreation })
                .ToListAsync(ct);

            return DateDeLaCopie(messages.Select(m => (m.Role, m.Contenu, m.DateCreation)), repli);
        }

        /// <summary>
        /// #107 v2 (Ismail) : une dictée « en attente » est créée au DÉPART de la séance (<see cref="ArchiverAbandonneeAsync"/>),
        /// donc APRÈS les corrections faites dans la même séance que la copie (Adam : copie 01:08:56, « rue » 01:13,
        /// « nez » 01:14:43, archivage ≈ 01:15). On compte donc à partir de la dernière copie au clavier de l'élève
        /// rendue au plus tard à <paramref name="repli"/> (la date de création) ; sans copie trouvée (photo, fenêtre
        /// dépassée) : <paramref name="repli"/>.
        /// </summary>
        public static DateTime DateDeLaCopie(
            IEnumerable<(string? Role, string? Contenu, DateTime Date)> messagesConversation, DateTime repli) =>
            messagesConversation
                .Where(m => !EstDuProfesseur(m.Role) && m.Date <= repli && EstCopieClavier(m.Contenu))
                .Select(m => (DateTime?)m.Date)
                .Max() ?? repli;

        public async Task<DicteeEleve?> GetDetailAsync(
            int dicteeId, int eleveId, CancellationToken ct = default) =>
            // Le filtre sur l'élève est la garde d'accès.
            await _context.Dictees
                .AsNoTracking()
                .Where(d => d.Id == dicteeId && d.EleveId == eleveId)
                .Select(d => new DicteeEleve
                {
                    Id = d.Id,
                    MatiereId = d.MatiereId,
                    MatiereLibelle = d.Matiere!.Libelle,
                    ProfPrenom = d.Matiere.ProfPrenom,
                    ProfCouleur = d.Matiere.ProfCouleur,
                    ConversationId = d.ConversationId,
                    Titre = d.Titre,
                    TexteDicte = d.TexteDicte,
                    Copie = d.Copie,
                    Remarque = d.Remarque,
                    Etat = d.Etat,
                    DateCreation = d.DateCreation,
                    DateMiseAJour = d.DateMiseAJour,
                    DateConsultation = d.DateConsultation,
                    ElevePrenom = d.Eleve!.Prenom,
                    EleveNom = d.Eleve.Nom,
                    EleveNiveau = d.Eleve.NiveauScolaire!.Libelle,
                })
                .FirstOrDefaultAsync(ct);

        public async Task<bool> MarquerVueAsync(
            int dicteeId, int eleveId, CancellationToken ct = default)
        {
            var dictee = await _context.Dictees
                .FirstOrDefaultAsync(d => d.Id == dicteeId && d.EleveId == eleveId, ct);

            if (dictee is null) return false;

            dictee.DateConsultation = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);

            return true;
        }

        public async Task<IReadOnlyDictionary<int, CompteurDictees>> CompterParMatiereAsync(
            int eleveId, CancellationToken ct = default)
        {
            var lignes = await _context.Dictees
                .AsNoTracking()
                .Where(d => d.EleveId == eleveId)
                .GroupBy(d => d.MatiereId)
                .Select(g => new
                {
                    MatiereId = g.Key,
                    Total = g.Count(),
                    // Une dictée mise à jour (correction arrivée après coup)
                    // redevient « à consulter », même déjà lue une fois —
                    // même logique que les fiches de révision.
                    Nouveautes = g.Count(d =>
                        d.DateConsultation == null || d.DateConsultation < d.DateMiseAJour),
                })
                .ToListAsync(ct);

            return lignes.ToDictionary(
                x => x.MatiereId, x => new CompteurDictees(x.Total, x.Nouveautes));
        }

        private static readonly System.Linq.Expressions.Expression<Func<Dictee, DicteeEleve>> Projection =
            d => new DicteeEleve
            {
                Id = d.Id,
                MatiereId = d.MatiereId,
                MatiereLibelle = d.Matiere!.Libelle,
                ProfPrenom = d.Matiere.ProfPrenom,
                ProfCouleur = d.Matiere.ProfCouleur,
                ConversationId = d.ConversationId,
                Titre = d.Titre,
                TexteDicte = d.TexteDicte,
                Copie = d.Copie,
                Remarque = d.Remarque,
                Etat = d.Etat,
                DateCreation = d.DateCreation,
                DateMiseAJour = d.DateMiseAJour,
                DateConsultation = d.DateConsultation,
            };

        /// <summary>
        /// Le texte vient d'un modèle : rien ne garantit qu'il respecte la
        /// longueur de colonne. On tronque plutôt que de laisser SQL Server
        /// rejeter l'insertion et perdre la dictée.
        /// </summary>
        private static string? Tronquer(string? texte, int max)
        {
            if (string.IsNullOrWhiteSpace(texte)) return null;

            var propre = texte.Trim();
            return propre.Length <= max ? propre : propre[..max];
        }

        /// <summary>
        /// La clé de rapprochement de deux textes dictés.
        ///
        /// Accents et casse écartés, espaces multiples ramenés à un seul :
        /// des différences de frappe, pas de contenu. Contrairement à
        /// <c>FicheRepository.CleNotion</c>, les MOTS NE SONT PAS TRIÉS —
        /// l'ordre est le texte lui-même dans une dictée, le perdre ferait
        /// rapprocher deux dictées différentes qui partagent leurs mots.
        /// </summary>

        /// <summary>
        /// LE TEXTE VRAIMENT DICTE PENDANT CETTE DICTEE, RELU DANS LES MESSAGES.
        ///
        /// Releve le 11/09/2026 : une dictee de plusieurs phrases archivee avec
        /// UNE SEULE — la derniere, celle que le professeur venait de relire
        /// parce que l eleve ne l avait pas retenue. En archivant, il ne
        /// recopie que ce qu il a sous les yeux.
        ///
        /// Le texte, lui, est dans les messages : chaque passage dicte est
        /// entoure de sa balise, mot pour mot, puisque c est elle qui commande
        /// la voix. Il n y a donc rien a deviner, seulement a relire.
        ///
        /// LES RELECTURES NE DOIVENT PAS SE DOUBLER. Une phrase redite trois
        /// fois apparait trois fois dans les messages et ne compte qu une : on
        /// deduplique sur la meme cle normalisee que le rapprochement, en
        /// gardant l ordre de premiere apparition — c est celui de la dictee.
        ///
        /// DEUX BORNES, ET IL EN FAUT DEUX.
        ///
        /// Le dernier [DICTEE_CORRIGEE] d abord : ce qui precede appartient a
        /// une dictee close, meme dans la meme seance.
        ///
        /// Mais cette borne seule ne suffit pas, et l essai sur donnees
        /// reelles l a montre avant la mise en service : une conversation
        /// portait TROIS dictees et pas une correction — le professeur n avait
        /// jamais pose le bloc. La fenetre remontait alors au premier message
        /// du fil et fusionnait les trois textes en un seul.
        ///
        /// D ou la seconde borne, temporelle : une dictee se fait d une traite,
        /// dans une seance qui dure une heure. Au-dela de trois heures, ce
        /// n est plus la meme.
        /// </summary>
        /// <summary>En deca, c est une replique de l eleve, pas une copie.</summary>
        private const int MotsMinimumCopie = 12;

        /// <summary>Part des mots qu une copie partage au moins avec le texte dicte.</summary>
        private const int PourcentMotsCommuns = 35;

        /// <summary>Au-dela, ce n est plus la meme dictee — une seance dure une heure.</summary>
        private static readonly TimeSpan FenetreDictee = TimeSpan.FromHours(3);

        public async Task<string?> TexteDicteCompletAsync(
            int conversationId, int eleveId, CancellationToken ct = default)
        {
            var depuisQuand = DateTime.UtcNow - FenetreDictee;

            var messages = await _context.Messages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId
                            && m.Conversation!.EleveId == eleveId
                            && m.DateCreation >= depuisQuand)
                .OrderBy(m => m.DateCreation)
                .Select(m => new { m.Role, m.Contenu })
                .ToListAsync(ct);

            if (messages.Count == 0) return null;

            return TexteDicte(messages.Select(m => (m.Role ?? "", m.Contenu ?? "")).ToList());
        }

        /// <summary>
        /// Le texte de la dictée EN COURS, relu dans les messages. Pur, donc
        /// vérifiable sans base.
        ///
        /// UNE DICTÉE ABANDONNÉE OU RECOMMENCÉE NE SE MÉLANGE PAS À LA SUIVANTE
        /// — Camara, le 04/10/2026 : « j'ai demandé une dictée de trois lignes,
        /// et à la correction il m'affiche une dictée beaucoup plus longue ».
        /// Le professeur avait d'abord dicté cinq phrases ; l'élève en a voulu
        /// moins, il a redicté les deux premières. Tout ce qui portait la balise
        /// depuis la dernière correction était additionné : le tableau montrait
        /// les cinq phrases PLUS la variante raccourcie de la deuxième, et la
        /// copie de deux phrases n'y retrouvait rien.
        ///
        /// Deux règles de plus, donc :
        ///   - [DICTEE_SUPPRIMEE] ferme une dictée, comme [DICTEE_CORRIGEE] —
        ///     et ce qui suit la balise DANS LE MÊME MESSAGE appartient déjà à
        ///     la suivante (le professeur abandonne et redicte d'un seul élan) ;
        ///   - un passage de plusieurs phrases qui REPART DE LA PREMIÈRE est la
        ///     dictée recommencée : on repart de lui. Une phrase relue seule
        ///     reste une relecture, dédoublonnée comme avant.
        /// </summary>
        internal static string? TexteDicte(IReadOnlyList<(string Role, string Contenu)> messages)
        {
            // LA CLÔTURE QUI COMPTE EST CELLE D'AVANT LA DERNIÈRE DICTÉE — 01/11/2026.
            //
            // On cherchait la dernière clôture du fil, tout court. Or le message
            // du professeur qui porte [DICTEE_CORRIGEE] est ENREGISTRÉ AVANT
            // d'être lu : sa propre clôture était donc la dernière, rien n'était
            // dicté après elle, et le texte rendu était vide. Avec « dicte: »
            // laissé vide — ce que la consigne autorise depuis le 19/09/2026 —
            // l'archive « corrigée » n'était jamais écrite, et la dictée restait
            // « en attente de correction ». Relevé en local sur deux dictées de
            // mots de Zakariya, corrigées en séance, toutes deux restées en
            // attente.
            //
            // On part donc du dernier passage dicté, et on ne retient que les
            // clôtures qui le PRÉCÈDENT : celle qui le suit est l'archive en
            // train d'être écrite, pas la fin d'une dictée précédente.
            var dernierPassageMessage = -1;
            var dernierPassagePosition = 0;

            for (var i = messages.Count - 1; i >= 0 && dernierPassageMessage < 0; i--)
            {
                if (messages[i].Role != "assistant") continue;

                var passage = Passages().Matches(messages[i].Contenu).LastOrDefault();
                if (passage is null) continue;

                dernierPassageMessage = i;
                dernierPassagePosition = passage.Index;
            }

            if (dernierPassageMessage < 0) return null;

            var depuis = -1;
            var apres = 0;

            for (var i = dernierPassageMessage; i >= 0 && depuis < 0; i--)
            {
                var fin = Clotures().Matches(messages[i].Contenu)
                    .LastOrDefault(m => i < dernierPassageMessage || m.Index < dernierPassagePosition);
                if (fin is null) continue;

                depuis = i;
                apres = fin.Index + fin.Length;
            }

            var phrases = new List<string>();
            var vues = new HashSet<string>();

            for (var i = Math.Max(0, depuis); i < messages.Count; i++)
            {
                if (messages[i].Role != "assistant") continue;

                var contenu = i == depuis ? messages[i].Contenu[apres..] : messages[i].Contenu;

                foreach (Match passage in Passages().Matches(contenu))
                {
                    var dictees = Decouper(passage.Groups["texte"].Value).ToList();

                    if (dictees.Count >= 2 && phrases.Count > 0
                        && CleDictee(dictees[0]) == CleDictee(phrases[0]))
                    {
                        phrases.Clear();
                        vues.Clear();
                    }

                    // UN PASSAGE SANS AUCUNE PHRASE CONNUE EST UNE AUTRE DICTÉE —
                    // 01/11/2026. Trois dictées de la même séance (six…dix,
                    // chat…lune, bleu…noir) sont sorties COLLÉES dans une seule
                    // archive, avec la copie d'une autre. Même règle que l'écran
                    // (`ouvreUneNouvelleDictee`) : une seule phrase déjà entendue
                    // dit qu'on est dans la même dictée (le professeur relit) ;
                    // aucune, et il recommence autre chose.
                    if (phrases.Count > 0 && !dictees.Any(d => vues.Contains(CleDictee(d))))
                    {
                        phrases.Clear();
                        vues.Clear();
                    }

                    foreach (var phrase in dictees)
                    {
                        if (vues.Add(CleDictee(phrase))) phrases.Add(phrase);
                    }
                }
            }

            return phrases.Count == 0 ? null : string.Join(" ", phrases);
        }

        /// <summary>Ce qui ferme une dictée : sa correction archivée, ou son abandon.</summary>
        /// <summary>
        /// Ce qui REFERME une dictée dans le fil : son archive, sa suppression,
        /// son abandon par le serveur (l'élève est parti — 01/11/2026), et la
        /// question « mots ou phrases ? » qui n'ouvre jamais que la SUIVANTE.
        /// </summary>
        [GeneratedRegex(
            @"\[/?DICTEE_CORRIGEE\]|\[/?DICTEE_SUPPRIMEE\]|\[DICTEE_ABANDONNEE\]|\[TYPE_DICTEE\]",
            RegexOptions.IgnoreCase)]
        private static partial Regex Clotures();

        [GeneratedRegex(@"\[DICTEE\](?<texte>.*?)\[/DICTEE\]",
            RegexOptions.Singleline | RegexOptions.IgnoreCase)]
        private static partial Regex Passages();

        /// <summary>
        /// Une dictee, phrase par phrase.
        ///
        /// C est le grain de la relecture : le professeur redit UNE phrase, pas
        /// tout le passage. Deduplique au bloc entier, la phrase relue seule
        /// serait comptee comme un passage neuf et le texte doublerait.
        /// </summary>
        private static IEnumerable<string> Decouper(string passage)
        {
            var courante = new StringBuilder();

            foreach (var c in passage.Replace('\n', ' ').Replace('\r', ' '))
            {
                courante.Append(c);

                if (c is '.' or '!' or '?')
                {
                    var phrase = courante.ToString().Trim();
                    if (phrase.Length > 0) yield return phrase;
                    courante.Clear();
                }
            }

            // La derniere phrase n a pas toujours sa ponctuation : le professeur
            // relit parfois un fragment, et le perdre serait pire que le garder.
            var reste = courante.ToString().Trim();
            if (reste.Length > 0) yield return reste;
        }


        /// <summary>
        /// LA COPIE QUE L ELEVE A VRAIMENT RENDUE, RELUE DANS SES MESSAGES.
        ///
        /// Symetrique de <see cref="TexteDicteCompletAsync"/>, et pour la meme
        /// raison : le professeur ne recopie dans son bloc que ce qu il a sous
        /// les yeux. Releve le 11/09/2026 — la copie archivee tenait en une
        /// ligne quand l eleve en avait ecrit dix.
        ///
        /// LE PLUS LONG MESSAGE NE SUFFIT PAS COMME CRITERE. Une autre dictee
        /// avait archive « Il est place avant. » : une phrase de conversation
        /// prise pour une copie. On exige donc que le texte PARTAGE DES MOTS
        /// avec ce qui a ete dicte — une copie, meme fautive, reprend forcement
        /// l essentiel du vocabulaire du texte.
        ///
        /// Null si rien de credible n a ete trouve : mieux vaut garder ce que
        /// le professeur a ecrit que de lui substituer un bavardage.
        /// </summary>
        public async Task<string?> CopieCompleteAsync(
            int conversationId, int eleveId, string texteDicte, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(texteDicte)) return null;

            var depuisQuand = DateTime.UtcNow - FenetreDictee;

            var tous = await _context.Messages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId
                            && m.Conversation!.EleveId == eleveId
                            && m.DateCreation >= depuisQuand)
                .OrderBy(m => m.DateCreation)
                .Select(m => new MessageLu(m.Id, m.Role, m.Contenu))
                .ToListAsync(ct);

            // APRÈS LA DERNIÈRE DICTÉE SEULEMENT — 01/11/2026. La copie d'une
            // dictée précédente de la séance (« six sept huit neuf dix », rendue
            // au clavier une heure plus tôt) a été archivée comme copie d'une
            // dictée de couleurs faite au cahier. Une copie suit toujours sa
            // dictée : rien d'antérieur au dernier passage dicté ne la concerne.
            var dernierPassage = tous.FindLastIndex(
                m => EstDuProfesseur(m.Role) && Passages().IsMatch(m.Contenu ?? string.Empty));
            var apres = tous.Skip(dernierPassage + 1).ToList();

            var messages = apres
                .Where(m => !EstDuProfesseur(m.Role))
                .Select(m => m.Contenu)
                .ToList();

            var attendus = Mots(texteDicte);
            if (attendus.Count == 0) return null;

            // LA COPIE RENDUE AU CLAVIER SE RECONNAÎT À SON MARQUEUR — 01/11/2026.
            //
            // Le seuil de douze mots plus bas protège d'une réplique de l'élève
            // prise pour une copie. Mais il rejetait aussi toute copie COURTE :
            // une dictée de mots de CP (« six sept huit neuf dix ») n'était
            // jamais retrouvée, et son archive « corrigée » n'était jamais
            // écrite — elle restait « en attente de correction » dans « Mes
            // dictées » alors que le professeur l'avait corrigée. Le message
            // qui porte « [DICTÉE AU CLAVIER » EST la copie : on le prend en
            // premier, le plus récent, à condition qu'il parle bien de CETTE
            // dictée (mêmes mots, même règle d'un tiers) — une copie d'une
            // dictée précédente de la séance ne doit pas passer pour celle-ci.
            for (var i = messages.Count - 1; i >= 0; i--)
            {
                if (!EstCopieClavier(messages[i])) continue;

                var rendue = SansMarqueurs(messages[i]);
                var siens = Mots(rendue);
                if (siens.Count == 0) continue;

                if (siens.Count(attendus.Contains) * 100 >= siens.Count * PourcentMotsCommuns)
                {
                    return rendue;
                }
            }

            string? meilleure = null;

            foreach (var brut in messages)
            {
                // Le marqueur du mode d ecriture voyage avec le message de
                // l eleve : il n appartient pas a sa copie.
                var texte = SansMarqueurs(brut);
                if (string.IsNullOrWhiteSpace(texte)) continue;

                // DOUZE MOTS AU MOINS : une copie de dictee est longue.
                //
                // C est ce seuil, plus que la ressemblance, qui ecarte les
                // repliques de l eleve. « Est-ce que tu peux repeter la
                // phrase ? » partage la moitie de ses mots avec le texte
                // dicte — elle passerait n importe quel test de vocabulaire.
                var mots = Mots(texte);
                if (mots.Count < MotsMinimumCopie) continue;

                // UN TIERS DE MOTS COMMUNS, PAS LA MOITIE.
                //
                // Mesure sur une copie reelle : 41 % de mots en commun avec le
                // texte dicte, et c etait bien une copie. Les fautes changent
                // les mots — « rit » pour « ri », « inatendu » pour
                // « inattendue » — et une exigence a la moitie rejetait
                // justement les copies les plus fautives, celles qui ont le
                // plus besoin d etre corrigees.
                var communs = mots.Count(attendus.Contains);
                if (communs * 100 < mots.Count * PourcentMotsCommuns) continue;

                if (meilleure is null || texte.Length > meilleure.Length) meilleure = texte;
            }

            // AU CAHIER, LA COPIE EST AU TABLEAU — 01/11/2026. La photo n'est
            // pas un texte ; ce que le professeur en a retranscrit sous « Ta
            // copie » l'est. Sans ce repli, une dictée corrigée au cahier dont
            // le professeur laissait `copie:` vide n'était PAS archivée (« aucune
            // copie »), et le filet du départ la laissait « en attente ».
            return meilleure ?? CopieDuTableau(apres);
        }

        /// <summary>Les mots normalises d un texte, pour comparer sans l orthographe.</summary>
        private static HashSet<string> Mots(string texte) =>
            CleDictee(texte).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();

        /// <summary>
        /// Retire ce que l interface a joint au message de l eleve.
        ///
        /// Le marqueur du mode d ecriture est ajoute par l ecran, entre
        /// crochets et en fin de message. Le laisser gonflerait la copie d une
        /// phrase que l enfant n a jamais ecrite.
        /// </summary>
        private static string SansMarqueurs(string? texte) =>
            string.IsNullOrWhiteSpace(texte)
                ? string.Empty
                : Marqueur().Replace(texte, string.Empty).Trim();

        // AU CLAVIER aussi : ce marqueur voyageait avec la copie, et la copie
        // archivée le portait en clair, phrase technique comprise.
        [GeneratedRegex(@"\[[^\]]*(?:AU CAHIER|AU CLAVIER|DEMANDE_DOCUMENT)[^\]]*\]",
            RegexOptions.IgnoreCase)]
        private static partial Regex Marqueur();

        private static string CleDictee(string? texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) return string.Empty;

            var sansAccents = new StringBuilder();

            foreach (var c in texte.Normalize(NormalizationForm.FormD))
            {
                var categorie = CharUnicodeInfo.GetUnicodeCategory(c);
                if (categorie == UnicodeCategory.NonSpacingMark) continue;

                sansAccents.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
            }

            var mots = sansAccents.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return string.Join(' ', mots);
        }
    }
}
