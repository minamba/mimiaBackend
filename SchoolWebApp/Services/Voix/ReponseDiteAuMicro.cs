namespace SchoolWebApp.Api.Services.Voix
{
    /// <summary>
    /// UNE RÉPONSE DITE AU MICRO, EN COURS DE LANGUE, SE JUGE AU SON — Min's, le 29/11/2026 (Lucía, espagnol).
    ///
    /// Un mot court de la langue étudiée ressort parfois de la transcription écrit à la française : « se » arrive
    /// « C », « te » arrive « T. », « se llama » arrive « seyama ». Le professeur répondait « ce n'est pas C ».
    ///
    /// POURQUOI UN FAIT AU TOUR ET PAS UNE RÈGLE DU SOCLE (verdict d'Omar, même jour) : le serveur ne savait pas
    /// d'où venait la réponse, et une règle permanente « juge le son » valait aussi pour une réponse TAPÉE —
    /// « yama » tapé pour « llama » aurait été validé (même piège que le signalement #57). Le navigateur dit
    /// désormais si le message vient du micro ; le fait n'est posé QUE dans ce cas, et seulement en langue
    /// étrangère. Une réponse tapée, la réponse donnée après « tape-le » et tout exercice d'écriture se jugent sur
    /// l'orthographe. Gain au passage : ~250 jetons de moins dans le socle à chaque échange.
    /// </summary>
    public static class ReponseDiteAuMicro
    {
        public const string Texte =
            "[Ce message de l'élève a été DIT AU MICRO, puis transcrit : un mot court de la langue étudiée peut "
            + "arriver écrit à la française (« se » → « C », « te » → « T. », « se llama » → « seyama »). Pour CE "
            + "message, juge le SON de sa réponse, pas l'orthographe : même son que la réponse attendue = juste "
            + "(valide, puis montre comment ça s'écrit : « oui, \"se\", s-e ») ; son différent = faux, même si "
            + "l'écriture ressemble. Si l'exercice porte sur l'écriture (orthographe, accents) ou en cas de doute, "
            + "fais-le TAPER : une réponse tapée se juge sur l'orthographe.]";

        /// <summary>
        /// Le fait à poser au tour, ou null : message tapé, ou cours qui n'est pas une langue étrangère (français,
        /// maths, histoire-géographie, NSI…).
        /// </summary>
        public static string? Fait(bool ditAuMicro, string? matiereCode) =>
            ditAuMicro && VocabulaireTranscription.LangueEtrangere(matiereCode) is not null ? Texte : null;
    }
}
