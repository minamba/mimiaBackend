namespace SchoolWebApp.Api.Services.AnnalesExamens
{
    /// <summary>
    /// UN SEUL TRAVAIL D'ANNALES À LA FOIS (29/11/2026) : une recherche télécharge une centaine de PDF, une génération
    /// écrit des dizaines de fiches. Ils tournent en arrière-plan (l'admin n'attend pas une minute derrière un bouton),
    /// et jamais deux en même temps — le worker et un clic dans l'admin passeraient sinon deux fois chez le modèle.
    /// </summary>
    public sealed class AnnalesTravaux
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<AnnalesTravaux> _logger;
        private int _enCours;

        public AnnalesTravaux(IServiceScopeFactory scopes, ILogger<AnnalesTravaux> logger)
        {
            _scopes = scopes;
            _logger = logger;
        }

        public bool EnCours => Volatile.Read(ref _enCours) == 1;

        /// <summary>Ce qui tourne (« recherche 2026 », « fiches 2026 »…), null sinon.</summary>
        public string? Tache { get; private set; }

        public DateTime? DepuisLe { get; private set; }

        /// <summary>Lance un travail en arrière-plan. Faux si un autre tourne déjà.</summary>
        public bool Lancer(string tache, Func<AnnalesService, CancellationToken, Task> travail)
        {
            if (!Prendre(tache)) return false;

            _ = Task.Run(async () =>
            {
                try
                {
                    using var portee = _scopes.CreateScope();
                    await travail(portee.ServiceProvider.GetRequiredService<AnnalesService>(), CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Annales : travail « {Tache} » en echec.", tache);
                }
                finally
                {
                    Rendre();
                }
            });

            return true;
        }

        /// <summary>Exécute un travail et l'attend (le worker). Faux si un autre tourne déjà.</summary>
        public async Task<bool> ExecuterAsync(string tache, Func<AnnalesService, CancellationToken, Task> travail, CancellationToken ct)
        {
            if (!Prendre(tache)) return false;

            try
            {
                using var portee = _scopes.CreateScope();
                await travail(portee.ServiceProvider.GetRequiredService<AnnalesService>(), ct);
                return true;
            }
            finally
            {
                Rendre();
            }
        }

        private bool Prendre(string tache)
        {
            if (Interlocked.CompareExchange(ref _enCours, 1, 0) != 0) return false;
            Tache = tache;
            DepuisLe = DateTime.UtcNow;
            return true;
        }

        private void Rendre()
        {
            Tache = null;
            DepuisLe = null;
            Volatile.Write(ref _enCours, 0);
        }
    }
}
