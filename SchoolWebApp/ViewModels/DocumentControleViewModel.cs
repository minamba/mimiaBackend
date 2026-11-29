using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Api.ViewModels
{
    public class DocumentControleViewModel
    {
        public int Id { get; set; }

        public string NomFichier { get; set; } = string.Empty;

        public string TypeMime { get; set; } = string.Empty;

        public int Taille { get; set; }

        public int NombrePages { get; set; }

        /// <summary>Le professeur l'a-t-il déjà lu ? Faux pendant les quelques secondes de transcription.</summary>
        public bool Lu { get; set; }

        /// <summary>
        /// Lu, mais rien n'a pu en être tiré (mention d'échec) : l'écran ne dit plus « Lu par ton professeur »
        /// (28/11/2026, un Word fait de photos affiché « lu » alors que le professeur n'avait rien).
        /// </summary>
        public bool Illisible { get; set; }

        /// <summary>L'élève peut-il encore l'ouvrir ? Faux une semaine après le contrôle (fichier purgé).</summary>
        public bool Consultable { get; set; }

        /// <summary>Le fichier a été effacé par la purge : l'écran dit pourquoi l'aperçu n'est plus là.</summary>
        public bool Purge { get; set; }

        /// <summary>image, pdf, word, excel, powerpoint ou autre : l'écran choisit son aperçu.</summary>
        public string Genre { get; set; } = "autre";

        public DateTime DateCreation { get; set; }

        public static DocumentControleViewModel Depuis(DocumentControle d) => new()
        {
            Id = d.Id,
            NomFichier = d.NomFichier,
            TypeMime = d.TypeMime,
            Taille = d.Taille,
            NombrePages = d.NombrePages,
            Lu = d.Lu,
            // Posé par les listes (qui ne chargent pas le texte) ; calculé ici pour le document tout juste déposé.
            Illisible = d.Illisible
                || d.Transcription?.StartsWith(DocumentControle.PrefixeIllisible, StringComparison.Ordinal) == true,
            Consultable = d.Consultable,
            Purge = d.Purge,
            Genre = d.Genre,
            DateCreation = d.DateCreation,
        };
    }
}
