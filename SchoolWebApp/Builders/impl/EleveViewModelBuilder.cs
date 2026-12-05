using AutoMapper;
using SchoolWebApp.Api.Request;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Api.ViewModels;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Services;
using DomainEleve = SchoolWebApp.Domain.Models.Eleve;

namespace SchoolWebApp.Api.Builders.impl
{
    public class EleveViewModelBuilder : IEleveViewModelBuilder
    {
        private readonly IMapper _mapper;
        private readonly IEleveService _eleveService;
        private readonly IParentService _parentService;
        private readonly IReferentielService _referentielService;
        private readonly ICurrentUserAccessor _currentUser;
        private readonly ILogger<EleveViewModelBuilder> _logger;

        public EleveViewModelBuilder(
            IMapper mapper,
            IEleveService eleveService,
            IParentService parentService,
            IReferentielService referentielService,
            ICurrentUserAccessor currentUser,
            ILogger<EleveViewModelBuilder> logger)
        {
            _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
            _eleveService = eleveService ?? throw new ArgumentNullException(nameof(eleveService));
            _parentService = parentService ?? throw new ArgumentNullException(nameof(parentService));
            _referentielService = referentielService ?? throw new ArgumentNullException(nameof(referentielService));
            _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<IEnumerable<EleveViewModel>> GetElevesAsync()
        {
            var parent = await ResoudreParentAsync();
            var eleves = await _eleveService.GetElevesByParentAsync(parent.Id);
            return _mapper.Map<IEnumerable<EleveViewModel>>(eleves);
        }

        /// <summary>
        /// Les matières de cet élève, telles que le SERVEUR les décide.
        ///
        /// POURQUOI CETTE ROUTE EXISTE PLUTÔT QU'UN FILTRE DANS LA GRILLE
        /// -------------------------------------------------------------
        /// La grille recevait toutes les matières et écartait elle-même celles
        /// qui ne concernaient pas l'élève. La règle vivait donc deux fois — en
        /// C# et en JavaScript — et la copie JavaScript avait un défaut : quand
        /// le niveau de l'élève n'était pas encore connu, elle n'écartait plus
        /// RIEN. Un enfant de sixième s'est vu proposer la philosophie.
        ///
        /// Ici la question est posée au serveur, qui connaît l'élève et la
        /// règle. Le front affiche ce qu'on lui donne. Il n'y a plus de seconde
        /// copie à maintenir, ni de moment où elle s'ouvre en grand.
        ///
        /// LES MATIÈRES « À VENIR » SONT INCLUSES, avec leur drapeau `Active` à
        /// faux. Elles concernent bien la classe de l'élève ; c'est leur
        /// ouverture qui n'est pas faite. La grille les montre en « Bientôt »,
        /// et ce n'est pas la même information que « pas pour toi ».
        /// </summary>
        public async Task<IEnumerable<MatiereViewModel>?> GetMatieresDeLEleveAsync(int id)
        {
            var parent = await ResoudreParentAsync();
            var eleve = await _eleveService.GetEleveForParentAsync(id, parent.Id);
            if (eleve is null) return null;

            var niveaux = await _referentielService.GetNiveauxScolairesAsync();
            var niveau = niveaux.FirstOrDefault(n => n.Id == eleve.NiveauScolaireId);

            if (niveau is null)
            {
                // Un élève sans niveau lisible ne reçoit RIEN plutôt que TOUT.
                // C'est exactement le choix inverse de celui que faisait la
                // grille, et c'est le seul défendable : on ne sait pas ce qui
                // le concerne, donc on ne lui propose pas d'ouvrir un cours au
                // hasard.
                _logger.LogWarning(
                    "Eleve {EleveId} sans niveau lisible ({NiveauId}) : aucune matiere proposee.",
                    eleve.Id, eleve.NiveauScolaireId);

                return [];
            }

            var matieres = await _referentielService.GetMatieresAsync(activesSeulement: false);

            var siennes = matieres
                .Where(m => VoiesScolaires.EstAuProgramme(m, niveau, eleve.Lv2Espagnol, eleve.Specialites))
                .ToList();

            return _mapper.Map<IEnumerable<MatiereViewModel>>(siennes);
        }

        public async Task<EleveViewModel?> GetEleveByIdAsync(int id)
        {
            var parent = await ResoudreParentAsync();
            var eleve = await _eleveService.GetEleveForParentAsync(id, parent.Id);
            return eleve is null ? null : _mapper.Map<EleveViewModel>(eleve);
        }

        public async Task<EleveViewModel?> AddEleveAsync(EleveRequest model, int? parentId = null)
        {
            var niveau = await _referentielService.GetNiveauScolaireByIdAsync(model.NiveauScolaireId);

            // UNE CLASSE DE REGROUPEMENT NE SE CHOISIT PAS — « Terminale STMG
            // (tronc commun) » porte des compétences, pas des élèves. Un élève
            // créé là n'aurait aucune de ses spécialités.
            if (niveau is null || !VoiesScolaires.EstSelectionnable(niveau.Code))
            {
                _logger.LogWarning("Niveau scolaire {NiveauId} inexistant ou non selectionnable.", model.NiveauScolaireId);
                return null;
            }

            // Le parent connecté, ou celui que l'administration a choisi : la
            // route d'admin a déjà vérifié qu'il existe et qu'on en a le droit.
            var idParent = parentId ?? (await ResoudreParentAsync()).Id;

            var eleve = _mapper.Map<DomainEleve>(model);
            eleve.Id = 0;
            eleve.ParentId = idParent;       // jamais depuis la requête
            eleve.DateCreation = DateTime.UtcNow;
            eleve.Specialites = VoiesScolaires.SpecialitesRetenues(niveau.Code, model.Specialites);

            // ET SES AUTRES LANGUES VIVANTES B, rangées avec les spécialités —
            // voir `VoiesScolaires.LanguesAuChoix`. Seulement celles qui sont
            // ouvertes : une langue éteinte n'a pas de case, donc ne se coche pas.
            var ouvertesALaCreation = await CodesOuvertsAsync();

            eleve.Specialites.AddRange(
                VoiesScolaires.LanguesRetenues(niveau.Code, model.Langues).Where(ouvertesALaCreation.Contains));

            // ET SA FILIÈRE PROFESSIONNELLE, dans la même liste (15/10/2026).
            eleve.Specialites.AddRange(VoiesScolaires.FiliereProRetenue(
                niveau.Code, model.FamilleMetiers, model.SpecialitePro, model.SpecialiteProLibre));

            var cree = await _eleveService.AddEleveAsync(eleve);

            _logger.LogInformation("Profil eleve {EleveId} cree pour le parent {ParentId}.", cree.Id, idParent);

            return _mapper.Map<EleveViewModel>(cree);
        }

        public async Task<EleveViewModel?> GetEleveAdminAsync(int id)
        {
            var brut = await _eleveService.GetEleveByIdAsync(id);
            if (brut is null) return null;

            // Relu comme le lit son parent : la même forme, les mêmes champs.
            var eleve = await _eleveService.GetEleveForParentAsync(id, brut.ParentId);
            return eleve is null ? null : _mapper.Map<EleveViewModel>(eleve);
        }

        public async Task<EleveViewModel?> UpdateEleveAsync(EleveRequest model, int? parentId = null)
        {
            // Le parent connecté, ou celui de l'enfant quand c'est l'administration qui modifie : la route d'admin a
            // relu le parent de l'enfant en base, jamais depuis la requête.
            var idParent = parentId ?? (await ResoudreParentAsync()).Id;

            // Vérifie la propriété AVANT toute écriture.
            var existant = await _eleveService.GetEleveForParentAsync(model.Id, idParent);
            if (existant is null) return null;

            var codeNiveau = existant.NiveauCode;

            if (model.NiveauScolaireId > 0)
            {
                var niveau = await _referentielService.GetNiveauScolaireByIdAsync(model.NiveauScolaireId);
                if (niveau is null) return null;

                codeNiveau = niveau.Code;

                // Une classe de regroupement ne se choisit pas. L'élève qui y
                // est déjà — une ancienne « première technologique » sans série —
                // peut la garder le temps que son parent précise la série.
                if (!VoiesScolaires.EstSelectionnable(niveau.Code)
                    && niveau.Id != existant.NiveauScolaireId)
                {
                    return null;
                }
            }

            var eleve = _mapper.Map<DomainEleve>(model);
            eleve.ParentId = idParent;

            // Un changement de classe rebat les cartes : les trois spécialités de
            // première ne passent pas telles quelles en terminale, où il n'en
            // reste que deux, ni en voie technologique, où il n'y en a aucune.
            eleve.Specialites = VoiesScolaires.SpecialitesRetenues(codeNiveau, model.Specialites);

            // UNE LANGUE ÉTEINTE NE FAIT PAS PERDRE SON CHOIX À L'ÉLÈVE — voir
            // `LanguesVivantes`. L'espagnol masqué, sa case n'est plus à
            // l'écran : le formulaire la renvoie décochée. On garde donc ce qui
            // était enregistré, pour qu'il le retrouve quand la langue revient.
            var ouvertes = await CodesOuvertsAsync();

            if (!ouvertes.Contains("ESPAGNOL")) eleve.Lv2Espagnol = existant.Lv2Espagnol;

            // SES AUTRES LANGUES, avec la même prudence. Trois cas :
            //   - le champ n'a pas été envoyé (un écran antérieur) : on garde tout ;
            //   - la langue est ouverte : c'est le formulaire qui décide ;
            //   - la langue est éteinte : sa case n'était pas à l'écran, on garde
            //     ce qui était enregistré.
            // Puis le filtre de classe : une langue ne survit pas à un passage
            // dans une classe sans LVB.
            var dejaChoisies = VoiesScolaires.LanguesDe(existant.Specialites);

            var languesVoulues = model.Langues is null
                ? dejaChoisies
                : VoiesScolaires.LanguesDe(model.Langues).Where(ouvertes.Contains)
                    .Concat(dejaChoisies.Where(l => !ouvertes.Contains(l)))
                    .Distinct()
                    .ToList();

            eleve.Specialites.AddRange(VoiesScolaires.LanguesRetenues(codeNiveau, languesVoulues));

            // LA FILIÈRE PROFESSIONNELLE (15/10/2026) : un écran qui ne l'envoie
            // pas la laisse telle qu'elle était ; un passage hors de la voie pro
            // l'efface (le filtre de classe s'en charge).
            var filiere = model.FamilleMetiers is null && model.SpecialitePro is null && model.SpecialiteProLibre is null
                ? VoiesScolaires.FiliereProDe(existant.Specialites)
                : new VoiesScolaires.FiliereProfessionnelle(model.FamilleMetiers, model.SpecialitePro, model.SpecialiteProLibre);
            eleve.Specialites.AddRange(VoiesScolaires.FiliereProRetenue(codeNiveau, filiere.Famille, filiere.Specialite, filiere.Libre));

            var maj = await _eleveService.UpdateEleveAsync(eleve);
            return maj is null ? null : _mapper.Map<EleveViewModel>(maj);
        }

        /// <summary>
        /// Les codes des matières ouvertes — donc sans les langues éteintes, que
        /// la liste des matières écarte à la source (voir `LanguesVivantes`).
        /// </summary>
        private async Task<HashSet<string>> CodesOuvertsAsync() =>
            (await _referentielService.GetMatieresAsync(activesSeulement: true))
                .Select(m => m.Code)
                .Where(c => c is not null)
                .Select(c => c!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

        public async Task<IEnumerable<EleveViewModel>> GetArchivesAsync()
        {
            var parent = await ResoudreParentAsync();
            var eleves = await _eleveService.GetArchivesByParentAsync(parent.Id);
            return _mapper.Map<IEnumerable<EleveViewModel>>(eleves);
        }

        public async Task<bool> ArchiverEleveAsync(int id) =>
            await AppartientAuParentAsync(id) && await _eleveService.ArchiverEleveAsync(id);

        public async Task<bool> RestaurerEleveAsync(int id)
        {
            // `GetEleveForParentAsync` ne rend que les profils ACTIFS : un
            // profil retiré n'y figure plus, et la garde d'accès habituelle
            // refuserait donc systématiquement sa restauration.
            var parent = await ResoudreParentAsync();

            var archives = await _eleveService.GetArchivesByParentAsync(parent.Id);
            if (!archives.Any(e => e.Id == id)) return false;

            return await _eleveService.RestaurerEleveAsync(id);
        }

        public async Task<bool> AnonymiserEleveAsync(int id)
        {
            var parent = await ResoudreParentAsync();

            // Effaçable qu'il soit actif ou déjà retiré : un parent qui a mis
            // un profil de côté doit pouvoir aller au bout de sa démarche.
            var actif = await _eleveService.GetEleveForParentAsync(id, parent.Id);
            var archives = await _eleveService.GetArchivesByParentAsync(parent.Id);

            if (actif is null && !archives.Any(e => e.Id == id)) return false;

            _logger.LogWarning(
                "Effacement des donnees de l'eleve {EleveId} demande par le parent {ParentId}.",
                id, parent.Id);

            return await _eleveService.AnonymiserEleveAsync(id);
        }

        private async Task<bool> AppartientAuParentAsync(int id)
        {
            var parent = await ResoudreParentAsync();
            return await _eleveService.GetEleveForParentAsync(id, parent.Id) is not null;
        }

        /// <summary>
        /// Résout le parent métier depuis le JWT, en le créant au premier appel.
        /// </summary>
        private async Task<Domain.Models.Parent> ResoudreParentAsync()
        {
            var identityUserId = _currentUser.IdentityUserId;
            if (string.IsNullOrWhiteSpace(identityUserId))
            {
                throw new UnauthorizedAccessException("Le jeton ne contient pas de claim `sub`.");
            }

            return await _parentService.GetOrCreateAsync(
                identityUserId,
                _currentUser.Mail,
                _currentUser.Prenom,
                _currentUser.Nom,

                // SEULEMENT SI CE N EST PAS L ENFANT. Son jeton porte le « sub »
                // du parent : sans ce test, chaque clic d un enfant ferait
                // passer son parent pour présent.
                noterLaVenue: _currentUser.EleveId is null);
        }
    }
}
