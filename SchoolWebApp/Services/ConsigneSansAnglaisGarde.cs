using System.Text;
using System.Text.RegularExpressions;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// #119 (Adam, lot 15, 5e) : Lucía écrit « Répète after moi : [ES]Mi madre está cansada.[/ES] » — de l'anglais dans une
    /// consigne française d'un cours d'ESPAGNOL, affiché et lu à voix haute. Le fait D7 (<see cref="DemandeDeRepetition.Fait"/>)
    /// dicte pourtant « Répète après moi : » : c'est un glissement du modèle, pas une consigne manquante.
    ///
    /// GARANTIE PAR LE CODE, en sortie (aucun jeton de consigne en plus à chaque échange) : dans un cours de langue AUTRE que
    /// l'anglais, « after moi » et « répète… after me » deviennent « après moi ». Rien d'autre n'est touché (un vrai texte
    /// anglais d'un cours d'anglais garde « after me » : le cours d'anglais n'est pas concerné).
    ///
    /// Flux : le texte est retenu sur les <see cref="Retenue"/> derniers caractères (une tournure coupée entre deux morceaux
    /// est reconnue), rendu à <see cref="Terminer"/>. PORTÉE : GÉNÉRIQUE langues étrangères (hors anglais).
    /// </summary>
    public sealed partial class ConsigneSansAnglaisGarde
    {
        private const int Retenue = 40;

        private readonly StringBuilder _attente = new();

        public int Remplacements { get; private set; }

        private ConsigneSansAnglaisGarde() { }

        /// <summary>Un garde pour ce tour, ou null si le professeur n'est pas un professeur de langue autre que l'anglais.</summary>
        public static ConsigneSansAnglaisGarde? Depuis(string? agentSlug) =>
            PromptsPedagogiques.LangueDe(agentSlug) is { } langue && langue != "en" ? new ConsigneSansAnglaisGarde() : null;

        [GeneratedRegex(@"(?<!\p{L})after\s+moi(?!\p{L})|(?<=(?<!\p{L})r[ée]p[èée]t\p{L}*(?:-\p{L}+)?\s+)after\s+me(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Anglais();

        /// <summary>Le texte corrigé (sans les tournures en anglais), à remplacer dans une réponse déjà complète.</summary>
        public string Corriger(string texte) => Anglais().Replace(texte, m =>
        {
            Remplacements += 1;
            return char.IsUpper(m.Value[0]) ? "Après moi" : "après moi";
        });

        public string Passer(string morceau)
        {
            _attente.Append(morceau);
            if (_attente.Length <= Retenue) return string.Empty;

            var texte = Corriger(_attente.ToString());
            var coupe = texte.Length - Retenue;
            if (char.IsLowSurrogate(texte[coupe])) coupe -= 1;
            _attente.Clear().Append(texte[coupe..]);
            return texte[..coupe];
        }

        public string Terminer()
        {
            var texte = Corriger(_attente.ToString());
            _attente.Clear();
            return texte;
        }
    }
}
