using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Repositories;
using DomainParent = SchoolWebApp.Domain.Models.Parent;

namespace SchoolWebApp.Dal.Repositories
{
    public class ParentRepository : IParentRepository
    {
        private readonly SchoolWebAppDatabaseContext _context;

        public ParentRepository(SchoolWebAppDatabaseContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<IEnumerable<DomainParent>> GetParentsAsync()
        {
            var entities = await _context.Parents.AsNoTracking().ToListAsync();
            return entities.Select(Map).ToList();
        }

        public async Task<IReadOnlyList<string>> GetAdressesParentsAsync(
            CancellationToken ct = default) =>
            await _context.Parents
                .AsNoTracking()
                .Where(p => p.Mail != null && p.Mail != "")
                .Select(p => p.Mail!)
                .ToListAsync(ct);

        public async Task<DomainParent?> GetParentByIdAsync(int id)
        {
            var entity = await _context.Parents.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            return entity is null ? null : Map(entity);
        }

        /// <summary>Sert à l'admin, qui pense en adresse et non en identifiant.</summary>
        public async Task<DomainParent?> GetParentByMailAsync(string mail)
        {
            var entity = await _context.Parents.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Mail == mail);

            return entity is null ? null : Map(entity);
        }

        /// <summary>
        /// Combien de temps on laisse passer avant de renoter une venue.
        ///
        /// Cette méthode est le point de passage de CHAQUE requête authentifiée
        /// d'un parent : écrire à chaque fois ferait une écriture en base par
        /// clic, pour une information qui se lit au jour près.
        /// </summary>
        private static readonly TimeSpan PasDeConnexion = TimeSpan.FromHours(1);

        /// <param name="noterLaVenue">
        /// Vrai seulement quand c'est LE PARENT qui appelle.
        ///
        /// LE JETON D'UN ENFANT PORTE LE « sub » DE SON PARENT — c'est voulu,
        /// tous les contrôles d'appartenance en dépendent. Conséquence : cette
        /// méthode est traversée aussi bien par les requêtes du parent que par
        /// celles de l'enfant, et rien ici ne permet de les distinguer.
        ///
        /// Noter la venue sans ce garde-fou aurait rendu la colonne inutile :
        /// un enfant qui travaille tous les jours aurait fait passer son parent
        /// pour un visiteur quotidien, et « dernière connexion » serait devenue
        /// une copie de « dernière activité » — c'est-à-dire l'exact inverse du
        /// signal cherché.
        ///
        /// Le défaut est FAUX à dessein : un appelant qui oublie de trancher ne
        /// fausse rien, il ne note simplement pas.
        /// </param>
        public async Task<DomainParent?> GetParentByIdentityUserIdAsync(
            string identityUserId, bool noterLaVenue = false)
        {
            // SUIVI PAR LE CONTEXTE quand il y a une venue à noter : c'est ce
            // qui permet de l'écrire sans une seconde requête.
            var requete = noterLaVenue
                ? _context.Parents
                : _context.Parents.AsNoTracking();

            var entity = await requete
                .FirstOrDefaultAsync(p => p.IdentityUserId == identityUserId);

            if (entity is null) return null;
            if (!noterLaVenue) return Map(entity);

            // LA VENUE DU PARENT SE NOTE ICI, ET NULLE PART AILLEURS.
            //
            // Pas à la connexion proprement dite : celle-ci se passe chez le
            // serveur d'identité, dans une autre base, et une session dure des
            // heures — un parent connecté lundi et revenu vendredi n'aurait
            // qu'une seule date. Ce qu'on veut savoir est « quand est-il venu
            // pour la dernière fois », pas « quand a-t-il saisi son mot de
            // passe ».
            var maintenant = DateTime.UtcNow;

            if (entity.DerniereConnexion is null
                || maintenant - entity.DerniereConnexion.Value >= PasDeConnexion)
            {
                entity.DerniereConnexion = maintenant;
                await _context.SaveChangesAsync();
            }

            return Map(entity);
        }

        public async Task<DomainParent> AddParentAsync(DomainParent model)
        {
            var entity = new Parent
            {
                IdentityUserId = model.IdentityUserId,
                Prenom = model.Prenom,
                Nom = model.Nom,
                Mail = model.Mail,
                DateCreation = model.DateCreation == default ? DateTime.UtcNow : model.DateCreation
            };

            _context.Parents.Add(entity);
            await _context.SaveChangesAsync();

            model.Id = entity.Id;
            model.DateCreation = entity.DateCreation;
            return model;
        }

        public async Task<(DomainParent Parent, bool Cree)> AjouterSiAbsentAsync(DomainParent model)
        {
            var entity = new Parent
            {
                IdentityUserId = model.IdentityUserId,
                Prenom = model.Prenom,
                Nom = model.Nom,
                Mail = model.Mail,
                DateCreation = model.DateCreation == default ? DateTime.UtcNow : model.DateCreation
            };

            _context.Parents.Add(entity);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Une autre requête l'a créée entre notre lecture et notre écriture (index unique). On retire du contexte
                // TOUT ce que cette sauvegarde ratée devait insérer (notre fiche ET tout ce qui y serait accroché ou en
                // attente) — sinon la prochaine sauvegarde de cette requête retenterait l'insertion et échouerait encore,
                // ou créerait un 2e essai — puis on relit celle qui a gagné.
                foreach (var ajoutee in _context.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
                    ajoutee.State = EntityState.Detached;
                var gagnante = await _context.Parents.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.IdentityUserId == model.IdentityUserId);
                if (gagnante is null) throw;
                return (Map(gagnante), false);
            }

            model.Id = entity.Id;
            model.DateCreation = entity.DateCreation;
            return (model, true);
        }

        public async Task<DomainParent?> UpdateParentAsync(DomainParent model)
        {
            var entity = await _context.Parents.FirstOrDefaultAsync(p => p.Id == model.Id);
            if (entity is null) return null;

            if (model.Prenom is not null) entity.Prenom = model.Prenom;
            if (model.Nom is not null) entity.Nom = model.Nom;
            if (model.Mail is not null) entity.Mail = model.Mail;

            await _context.SaveChangesAsync();
            return Map(entity);
        }

        public async Task<bool> DeleteParentAsync(int id)
        {
            var entity = await _context.Parents.FirstOrDefaultAsync(p => p.Id == id);
            if (entity is null) return false;

            _context.Parents.Remove(entity);
            await _context.SaveChangesAsync();
            return true;
        }

        /// <summary>
        /// Efface le compte et TOUT ce qui s'y rattache. Sans retour possible.
        ///
        /// POURQUOI À LA MAIN, ALORS QUE LES CASCADES EXISTENT
        /// -------------------------------------------------
        /// `DELETE FROM Parent` échouerait. Trois clés étrangères sont en NO
        /// ACTION — ConsommationEleve→Eleve, Evaluation→Conversation,
        /// RapportSeance→Conversation — parce que SQL Server refuse les
        /// chemins de cascade multiples : ces tables sont atteignables par
        /// deux routes à la fois, et il ne veut pas arbitrer. Le serveur
        /// rendrait donc une violation de contrainte, et le parent un écran
        /// d'erreur au moment le plus sensible de son parcours.
        ///
        /// L'ordre ci-dessous n'est pas une précaution : c'est le seul qui
        /// passe. Chaque ligne part avant celle dont elle dépend.
        ///
        /// POURQUOI EFFACER PLUTÔT QU'ANONYMISER
        /// ------------------------------------
        /// Un profil d'enfant retiré est anonymisé : la consommation reste,
        /// sinon on rendrait à la famille les heures déjà utilisées. Ici la
        /// famille entière s'en va — il n'y a plus de quota à protéger, plus
        /// de fratrie à qui les heures pourraient profiter. La demande est
        /// « qu'il ne reste plus rien », et c'est ce qui est fait.
        /// </summary>
        public async Task<bool> SupprimerCompteAsync(
            int parentId, CancellationToken ct = default)
        {
            var existe = await _context.Parents.AnyAsync(p => p.Id == parentId, ct);
            if (!existe) return false;

            // TOUT OU RIEN.
            //
            // Sans transaction, une coupure au milieu laisserait un compte
            // amputé de ses cours mais toujours connectable — le pire des
            // deux états. Une transaction rend l'échec propre : rien n'a
            // bougé, le parent redemande.
            await using var transaction = await _context.Database.BeginTransactionAsync(ct);

            var eleves = await _context.Eleves
                .Where(e => e.ParentId == parentId)
                .Select(e => e.Id)
                .ToListAsync(ct);

            var conversations = await _context.Conversations
                .Where(c => eleves.Contains(c.EleveId))
                .Select(c => c.Id)
                .ToListAsync(ct);

            var abonnements = await _context.Abonnements
                .Where(a => a.ParentId == parentId)
                .Select(a => a.Id)
                .ToListAsync(ct);

            // Les pièces jointes avant les messages : elles pointent sur les
            // deux, et le lien vers le message est en NO ACTION.
            await _context.PiecesJointes
                .Where(p => conversations.Contains(p.ConversationId)).ExecuteDeleteAsync(ct);

            await _context.Messages
                .Where(m => conversations.Contains(m.ConversationId)).ExecuteDeleteAsync(ct);

            // Notes et comptes rendus avant les conversations dont ils
            // dépendent — le lien est volontairement en NO ACTION, pour qu'une
            // conversation purgée au bout d'un an n'emporte pas la note.
            await _context.Evaluations
                .Where(e => eleves.Contains(e.EleveId)).ExecuteDeleteAsync(ct);

            await _context.RapportsSeance
                .Where(r => eleves.Contains(r.EleveId)).ExecuteDeleteAsync(ct);

            await _context.RapportsOrientation
                .Where(r => eleves.Contains(r.EleveId)).ExecuteDeleteAsync(ct);

            await _context.FichesRevision
                .Where(f => eleves.Contains(f.EleveId)).ExecuteDeleteAsync(ct);

            await _context.MaitrisesEleves
                .Where(m => eleves.Contains(m.EleveId)).ExecuteDeleteAsync(ct);

            await _context.SessionsEleves
                .Where(s => eleves.Contains(s.EleveId)).ExecuteDeleteAsync(ct);

            await _context.Conversations
                .Where(c => eleves.Contains(c.EleveId)).ExecuteDeleteAsync(ct);

            // La comptabilité de l'abonnement : elle tient à l'élève ET à
            // l'abonnement, donc elle part avant les deux.
            await _context.ConsommationsEleves
                .Where(c => eleves.Contains(c.EleveId) || abonnements.Contains(c.AbonnementId))
                .ExecuteDeleteAsync(ct);

            await _context.Recharges
                .Where(r => abonnements.Contains(r.AbonnementId)).ExecuteDeleteAsync(ct);

            // SES PROPRES FICHES (espace parent, 16/10/2026) : le lien du cours vers
            // le parent est en NO ACTION (deux chemins de cascade sont refusés),
            // ils partent donc ici, avec leurs pages et leurs fiches (en cascade
            // depuis le cours). Ses catégories suivent le parent, en cascade.
            // Fiches ET podcasts (15/11/2026) : le filtre de nature ne doit rien laisser derrière.
            await _context.CoursImportes.IgnoreQueryFilters().Where(c => c.ParentId == parentId).ExecuteDeleteAsync(ct);

            await _context.Eleves.Where(e => e.ParentId == parentId).ExecuteDeleteAsync(ct);
            await _context.Abonnements.Where(a => a.ParentId == parentId).ExecuteDeleteAsync(ct);
            await _context.Parents.Where(p => p.Id == parentId).ExecuteDeleteAsync(ct);

            await transaction.CommitAsync(ct);
            return true;
        }

        /// <summary>
        /// Retient le client Stripe créé pour ce parent.
        ///
        /// Écrit UNE FOIS, à la première visite de la caisse : le rappeler
        /// ensuite créerait un second client, et le parent perdrait la carte
        /// enregistrée et l'historique de factures rattachés au premier.
        /// </summary>
        public async Task EnregistrerClientStripeAsync(
            int parentId, string clientId, CancellationToken ct = default)
        {
            await _context.Parents
                .Where(p => p.Id == parentId)
                .ExecuteUpdateAsync(m => m.SetProperty(p => p.StripeClientId, clientId), ct);
        }

        /// <summary>
        /// Le parent derrière un client Stripe. C'est le chemin de retour des
        /// webhooks : un événement Stripe ne connaît pas nos identifiants.
        /// </summary>
        public async Task<DomainParent?> GetParentParClientStripeAsync(
            string clientId, CancellationToken ct = default)
        {
            var entity = await _context.Parents
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.StripeClientId == clientId, ct);

            return entity is null ? null : Map(entity);
        }

        private static DomainParent Map(Parent entity) => new()
        {
            Id = entity.Id,
            IdentityUserId = entity.IdentityUserId,
            Prenom = entity.Prenom,
            Nom = entity.Nom,
            Mail = entity.Mail,
            StripeClientId = entity.StripeClientId,
            DateCreation = entity.DateCreation,
            EstAdministrateur = entity.EstAdministrateur,
            PeutAjouterEnfant = entity.PeutAjouterEnfant,
            TutorielVuLe = entity.TutorielVuLe,
            TutorielFicheVuLe = entity.TutorielFicheVuLe,
            TutorielEnfantsVuLe = entity.TutorielEnfantsVuLe,
            ConditionsVersion = entity.ConditionsVersion,
            ConditionsAccepteesLe = entity.ConditionsAccepteesLe,
            OffresEmail = entity.OffresEmail,
            OffresEmailConsentiLe = entity.OffresEmailConsentiLe,
            OffresEmailRetireLe = entity.OffresEmailRetireLe,
            AdressesCopie = new[] { entity.MailCopie1, entity.MailCopie2 }
                .Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a!).ToArray(),
        };

        /// <summary>
        /// LES ADRESSES EN COPIE (13/12/2026), déjà validées par <c>AdressesCopie.Valider</c> : la première dans
        /// `mail_copie_1`, la seconde dans `mail_copie_2`, les cases manquantes vidées. Rien d'autre du compte n'est
        /// réécrit. Faux si le parent n'existe pas.
        /// </summary>
        public async Task<bool> DefinirAdressesCopieAsync(int parentId, IReadOnlyList<string> adresses, CancellationToken ct = default)
        {
            var premiere = adresses.Count > 0 ? adresses[0] : null;
            var seconde = adresses.Count > 1 ? adresses[1] : null;

            var lignes = await _context.Parents
                .Where(p => p.Id == parentId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.MailCopie1, premiere)
                    .SetProperty(p => p.MailCopie2, seconde), ct);

            return lignes > 0;
        }

        public async Task<IReadOnlyDictionary<string, string[]>> GetAdressesCopieParMailAsync(
            IReadOnlyCollection<string> mails, CancellationToken ct = default)
        {
            var cherchees = mails.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim()).Distinct().ToList();
            if (cherchees.Count == 0) return new Dictionary<string, string[]>();

            // La collation de la base ignore la casse : `Contains` retrouve « Maman@… » comme « maman@… ».
            var lignes = await _context.Parents
                .AsNoTracking()
                .Where(p => p.Mail != null && cherchees.Contains(p.Mail)
                            && (p.MailCopie1 != null || p.MailCopie2 != null))
                .Select(p => new { p.Mail, p.MailCopie1, p.MailCopie2 })
                .ToListAsync(ct);

            var resultat = new Dictionary<string, string[]>();
            foreach (var l in lignes)
            {
                var copies = new[] { l.MailCopie1, l.MailCopie2 }
                    .Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a!.Trim()).ToArray();
                if (copies.Length > 0) resultat[l.Mail!.Trim().ToLowerInvariant()] = copies;
            }

            return resultat;
        }

        /// <summary>Écriture directe et ciblée, comme pour le tutoriel : rien d'autre du compte n'est réécrit.</summary>
        public Task AccepterConditionsAsync(int parentId, string version, DateTime le, CancellationToken ct = default) =>
            _context.Parents
                .Where(p => p.Id == parentId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.ConditionsVersion, version)
                    .SetProperty(p => p.ConditionsAccepteesLe, le), ct);

        /// <summary>
        /// Le parent coche lui-même la case des offres. Un consentement déjà donné garde sa date d'origine ; la date d'un
        /// retrait passé reste aussi, c'est l'historique. Avec sa source et sa ligne de journal (19/11/2026).
        /// </summary>
        public Task ConsentirOffresEmailAsync(int parentId, DateTime le, string source, CancellationToken ct = default) =>
            ConsentementOffres.ChangerAsync(_context, parentId, true, source, le, ct);

        /// <summary>
        /// La première date reste : le tutoriel n'est dû qu'une fois. Écriture
        /// directe et ciblée, pour ne rien réécrire d'autre du compte.
        /// </summary>
        public Task MarquerTutorielVuAsync(int parentId, CancellationToken ct = default) =>
            _context.Parents
                .Where(p => p.Id == parentId && p.TutorielVuLe == null)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.TutorielVuLe, DateTime.UtcNow), ct);

        /// <summary>Comme le tutoriel de la page de l'enfant : la première date reste.</summary>
        public Task MarquerTutorielEnfantsVuAsync(int parentId, CancellationToken ct = default) =>
            _context.Parents
                .Where(p => p.Id == parentId && p.TutorielEnfantsVuLe == null)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.TutorielEnfantsVuLe, DateTime.UtcNow), ct);

        public Task MarquerTutorielFicheVuAsync(int parentId, CancellationToken ct = default) =>
            _context.Parents
                .Where(p => p.Id == parentId && p.TutorielFicheVuLe == null)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.TutorielFicheVuLe, DateTime.UtcNow), ct);
    }
}
