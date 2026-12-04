using System.Collections.Concurrent;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// UN MESSAGE ENVOYÉ DEUX FOIS APRÈS UNE COUPURE (#128, retest d'Adam du 04/12/2026). Le réseau coupe 0,5 s après
    /// l'envoi ; le serveur reçoit le message, produit et enregistre la réponse pendant la coupure ; au retour du réseau,
    /// l'écran relance le même message → message de l'élève ET réponse enregistrés deux fois, réponse payée deux fois.
    ///
    /// Le front donne à chaque envoi un identifiant (<c>envoiId</c>, aléatoire) et le RÉUTILISE pour tout nouvel essai
    /// du même message (relance automatique, bouton « Relancer »). Ce registre se souvient, pour chaque envoi récent,
    /// de la réponse produite :
    ///   - 1er POST : il s'inscrit et génère normalement ; à la fin, la réponse complète est gardée ;
    ///   - POST suivant avec le même identifiant : il attend la fin du premier s'il tourne encore, puis REJOUE la
    ///     réponse gardée (aucun appel au modèle, rien d'enregistré en base) ;
    ///   - si le premier a échoué ou a été interrompu, l'inscription est retirée : l'essai suivant génère.
    ///
    /// En mémoire seulement (une seule instance de l'API, comme <see cref="ScanMobile.JetonsScanMobile"/>) : aucune
    /// migration. Un redémarrage de l'API oublie les envois : le nouvel essai génère alors comme avant.
    /// </summary>
    public sealed class EnvoisIdempotents
    {
        /// <summary>Un envoi n'est rejoué que pendant ce délai : largement plus que « Relancer » (≈ 20 s).</summary>
        public static readonly TimeSpan Duree = TimeSpan.FromMinutes(10);

        /// <summary>Un identifiant d'envoi raisonnable (le front envoie un UUID) ; au-delà, on l'ignore.</summary>
        public const int LongueurMax = 64;

        public sealed record Reponse(string Texte, bool VerdictPose, bool? SonJuste, string? VerdictContenu);

        public enum Etat { Inconnu, EnCours, Fini }

        private sealed class Entree
        {
            public readonly TaskCompletionSource<Reponse?> Fin = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public DateTime Echeance;
        }

        private readonly ConcurrentDictionary<string, Entree> _envois = new();
        private readonly Func<DateTime> _maintenant;

        public EnvoisIdempotents() : this(() => DateTime.UtcNow) { }

        internal EnvoisIdempotents(Func<DateTime> maintenant) => _maintenant = maintenant;

        public static bool Valide(string? envoiId) =>
            !string.IsNullOrWhiteSpace(envoiId) && envoiId.Length <= LongueurMax;

        private static string Cle(int conversationId, string envoiId) => $"{conversationId}:{envoiId}";

        /// <summary>
        /// Inscrit l'envoi. Rend <c>null</c> si c'est le premier (l'appelant génère puis appelle <see cref="Terminer"/>
        /// ou <see cref="Abandonner"/>) ; sinon la tâche qui rendra la réponse du premier (<c>null</c> s'il a échoué).
        /// </summary>
        public Task<Reponse?>? Inscrire(int conversationId, string envoiId)
        {
            Purger();
            var cle = Cle(conversationId, envoiId);
            var nouvelle = new Entree { Echeance = _maintenant() + Duree };
            var entree = _envois.GetOrAdd(cle, nouvelle);
            return ReferenceEquals(entree, nouvelle) ? null : entree.Fin.Task;
        }

        /// <summary>Le premier essai est allé au bout : sa réponse sera rejouée aux essais suivants.</summary>
        public void Terminer(int conversationId, string envoiId, Reponse reponse)
        {
            if (_envois.TryGetValue(Cle(conversationId, envoiId), out var entree))
            {
                entree.Echeance = _maintenant() + Duree;
                entree.Fin.TrySetResult(reponse);
            }
        }

        /// <summary>Le premier essai a échoué ou a été interrompu : l'essai suivant générera.</summary>
        public void Abandonner(int conversationId, string envoiId)
        {
            if (_envois.TryRemove(Cle(conversationId, envoiId), out var entree))
            {
                entree.Fin.TrySetResult(null);
            }
        }

        /// <summary>Pour la relecture du front au retour du réseau : le serveur a-t-il fini cette réponse ?</summary>
        public Etat EtatDe(int conversationId, string envoiId)
        {
            Purger();
            if (!_envois.TryGetValue(Cle(conversationId, envoiId), out var entree)) return Etat.Inconnu;
            return entree.Fin.Task.IsCompleted
                ? (entree.Fin.Task.Result is null ? Etat.Inconnu : Etat.Fini)
                : Etat.EnCours;
        }

        private void Purger()
        {
            var maintenant = _maintenant();
            foreach (var (cle, entree) in _envois)
            {
                // Un envoi encore en cours n'est jamais purgé : son essai suivant doit l'attendre.
                if (entree.Fin.Task.IsCompleted && entree.Echeance < maintenant)
                {
                    _envois.TryRemove(cle, out _);
                }
            }
        }
    }
}
