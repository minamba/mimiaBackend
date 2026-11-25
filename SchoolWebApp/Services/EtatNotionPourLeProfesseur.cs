using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// CE QUE LE PROFESSEUR LIT DE L'ÉTAT D'UNE NOTION DE PRÉPARATION.
    ///
    /// Signalement #74 d'Adam (23/11/2026, brevet blanc, Maths, Pythagore) :
    /// à la 6e séance de préparation, la fiche affichait « Le théorème de
    /// Pythagore — en cours, 60 % », et Nora ouvrait par « Le théorème de
    /// Pythagore, on ne l'a pas encore travaillé ensemble ». À la conclusion,
    /// son mot disait que le calcul d'une longueur manquante n'avait « pas
    /// encore pu » être vu, alors que l'élève l'avait réussi deux fois.
    ///
    /// LA CAUSE ÉTAIT DANS LE FAIT, PAS DANS LE MODÈLE. Le dépôt classe une
    /// notion `a-decouvrir` dès qu'il n'existe aucune ligne de MAÎTRISE
    /// mesurée — notion en texte libre (lue dans un dossier de l'examen
    /// blanc), ou séances trop courtes pour l'observateur (moins de dix
    /// minutes). Or `TravailleeLe` (travaillée en préparation) et le jugement
    /// du professeur lui-même (`EtatProfesseur`) ne changeaient que l'écran de
    /// l'enfant : au professeur, on écrivait « JAMAIS TRAVAILLÉES AVEC TOI (à
    /// enseigner, pas à réviser) ». Il disait donc exactement ce qu'on lui
    /// avait dit.
    ///
    /// LA RÈGLE : « jamais travaillée » seulement si RIEN ne dit le contraire
    /// — ni mesure, ni séance de préparation, ni jugement du professeur, ni
    /// copie corrigée. Une notion travaillée mais pas encore mesurée se dit
    /// telle quelle, avec le dernier jugement du professeur s'il existe. La
    /// mesure reste la seule source des états « tenue / en cours / fragile »
    /// (voir le commentaire de `ProgrammePourVerdict` : l'encouragement montré
    /// à l'enfant ne doit pas faire passer une notion pour consolidée).
    ///
    /// PORTÉE GÉNÉRIQUE : tous les professeurs, contrôles, examens blancs et
    /// épreuves d'examen — à l'arrivée (faits de préparation), au tour de
    /// conclusion (programme pour le verdict) et dans le filet de
    /// l'observateur.
    /// </summary>
    public static class EtatNotionPourLeProfesseur
    {
        /// <summary>
        /// Vraiment jamais abordée : pas de mesure, et aucune trace de travail
        /// ni de jugement.
        /// </summary>
        public static bool JamaisTravaillee(NotionControle notion) =>
            notion.EtatMesure == "a-decouvrir"
            && notion.TravailleeLe is null
            && notion.EtatProfesseur is null
            && notion.Resultat is null;

        /// <summary>
        /// Travaillée avec lui (séance de préparation, jugement ou copie), mais
        /// sans mesure de maîtrise.
        /// </summary>
        public static bool TravailleeSansMesure(NotionControle notion) =>
            notion.EtatMesure == "a-decouvrir" && !JamaisTravaillee(notion);

        /// <summary>
        /// L'état en quelques mots, pour une ligne de programme : « tenue »,
        /// « en cours »…, « déjà travaillée ensemble, pas encore mesurée — tu
        /// l'avais jugée en cours le 23/11 », ou « jamais travaillée avec toi ».
        /// </summary>
        public static string Libelle(NotionControle notion) => notion.EtatMesure switch
        {
            "acquise" => "tenue",
            "a-confirmer" => "à confirmer",
            "en-cours" => "en cours",
            "fragile" => "fragile",
            _ when JamaisTravaillee(notion) => "jamais travaillée avec toi",
            _ => "déjà travaillée ensemble, pas encore mesurée" + DernierJugement(notion),
        };

        /// <summary>
        /// Le libellé de la notion suivi de son dernier jugement, pour une liste
        /// de faits : « Le théorème de Pythagore (tu l'avais jugée en cours le
        /// 23/11) ».
        /// </summary>
        public static string AvecJugement(NotionControle notion)
        {
            var jugement = DernierJugement(notion);
            return jugement.Length == 0
                ? notion.Libelle
                : $"{notion.Libelle} ({jugement[3..]})";
        }

        /// <summary>« — tu l'avais jugée en cours le 23/11 », ou vide sans jugement.</summary>
        private static string DernierJugement(NotionControle notion)
        {
            var mot = notion.EtatProfesseur switch
            {
                PretControle.NotionTenue => "tenue",
                PretControle.NotionEnCours => "en cours",
                PretControle.NotionFragile => "fragile",
                _ => null,
            };

            if (mot is null) return string.Empty;

            var quand = notion.EtatProfesseurLe is DateTime le
                ? $" le {HeureFrance.Locale(le):dd/MM}"
                : string.Empty;

            return $" — tu l'avais jugée {mot}{quand}";
        }
    }
}
