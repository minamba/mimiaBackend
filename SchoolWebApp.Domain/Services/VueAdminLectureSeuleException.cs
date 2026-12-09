namespace SchoolWebApp.Domain.Services
{
    /// <summary>
    /// Levée par le garde EF (VueParentAdminGardeEf, côté API) quand une écriture en base est tentée pendant
    /// « Voir comme le parent ». Dans le Domain pour que les dépôts puissent la reconnaître (ex. : rafraîchissement
    /// d'abonnement recalculé en mémoire, non enregistré).
    /// </summary>
    public class VueAdminLectureSeuleException : InvalidOperationException
    {
        public VueAdminLectureSeuleException()
            : base("Vue parent admin : écriture en base refusée (lecture seule).") { }
    }
}
