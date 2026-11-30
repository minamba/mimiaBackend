using SchoolWebApp.Api.Services.Prompts;
using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// L'ESPAGNOL TRANSCRIT EN FRANÇAIS (Min's, 29/11/2026, avec Lucía) : « se » → « C », « te » → « T. »,
    /// « se llama » → « Seiyama ». La session annonçait `languages: ["fr","es"]` mais ne montrait au
    /// transcripteur aucun mot espagnol écrit (vocabulaire et mots-clés vides hors anglais, arabe, chinois).
    /// </summary>
    public class VocabulaireTranscriptionLanguesTests
    {
        [Theory]
        [InlineData("ESPAGNOL", "es", "se llama")]
        [InlineData("LLCER_ESPAGNOL", "es", "se llama")]
        [InlineData("ALLEMAND", "de", "ich heiße")]
        [InlineData("ITALIEN", "it", "si chiama")]
        public void Une_langue_vivante_montre_ses_mots_au_transcripteur(string matiere, string iso, string mot)
        {
            Assert.Equal(["fr", iso], VocabulaireTranscription.Langues(matiere));
            Assert.Null(VocabulaireTranscription.Langue(matiere));
            Assert.Contains(mot, VocabulaireTranscription.Pour(matiere));
            Assert.Contains(mot, VocabulaireTranscription.MotsCles(matiere)!);
        }

        [Fact]
        public void Les_mots_courts_espagnols_sont_nommes()
        {
            var motsCles = VocabulaireTranscription.MotsCles("ESPAGNOL")!;
            Assert.Contains("se", motsCles);
            Assert.Contains("te", motsCles);
            Assert.Contains("él", motsCles);
        }

        [Theory]
        [InlineData("ANGLAIS")]
        [InlineData("LLCER_ANGLAIS")]
        [InlineData("AMC")]
        public void L_anglais_et_ses_specialites_gardent_leurs_mots(string matiere)
        {
            Assert.Contains("drank", VocabulaireTranscription.MotsCles(matiere)!);
        }

        [Theory]
        [InlineData("MATHS")]
        [InlineData("FRANCAIS")]
        [InlineData("HISTOIRE_GEO")]
        public void Une_matiere_ordinaire_reste_en_francais_seul(string matiere)
        {
            Assert.Equal("fr", VocabulaireTranscription.Langue(matiere));
            Assert.Null(VocabulaireTranscription.Langues(matiere));
            Assert.Null(VocabulaireTranscription.MotsCles(matiere));
        }

        [Fact]
        public void Arabe_chinois_et_informatique_inchanges()
        {
            Assert.Contains("اسمي", VocabulaireTranscription.MotsCles("ARABE")!);
            Assert.Contains("你好", VocabulaireTranscription.MotsCles("CHINOIS")!);
            Assert.Contains("enqueue", VocabulaireTranscription.MotsCles("NSI")!);
        }

        // DIT AU MICRO (Min's, 29/11/2026, verdict d'Omar) : « juge le SON » n'est plus une règle permanente du
        // socle — elle validait aussi une réponse TAPÉE qui sonne pareil (« yama » pour « llama »). C'est un fait
        // posé au tour, seulement si le navigateur dit que le message vient du micro, et seulement en langue étrangère.
        [Theory]
        [InlineData("agent-espagnol")]
        [InlineData("agent-anglais")]
        [InlineData("agent-allemand")]
        [InlineData("agent-francais")]
        [InlineData("agent-maths")]
        [InlineData("agent-histoire-geo")]
        public void Aucun_socle_ne_porte_plus_la_regle_permanente(string agent)
        {
            var specialite = PromptsPedagogiques.Specialite(agent);
            Assert.DoesNotContain("juge le SON", specialite);
            // LOT 5 (30/11/2026) : le bloc commun des langues étrangères (#94-#99) peut CITER le marqueur
            // « [DIT AU MICRO] » comme seule exception au jugement de l'orthographe tapée ; ce qui est interdit
            // dans le socle, c'est le fait lui-même (posé au tour) et l'ancienne section permanente.
            // Sans crochet (🟡 Omar) : couvre « [DIT AU MICRO, puis transcrit » (fait actuel) comme
            // « [Ce message de l'élève a été DIT AU MICRO, puis transcrit » (ancienne rédaction du fait).
            Assert.DoesNotContain("DIT AU MICRO, puis transcrit", specialite);
            Assert.DoesNotContain("Une réponse dite au micro s'écrit parfois", specialite);
        }

        [Theory]
        [InlineData("ESPAGNOL")]
        [InlineData("LLCER_ESPAGNOL")]
        [InlineData("ANGLAIS")]
        [InlineData("ALLEMAND")]
        [InlineData("ITALIEN")]
        [InlineData("ARABE")]
        public void Langue_etrangere_dite_au_micro_le_fait_est_pose(string matiere)
        {
            var fait = ReponseDiteAuMicro.Fait(true, matiere);
            Assert.NotNull(fait);
            Assert.Contains("juge le SON", fait);
            Assert.Contains("DIT AU MICRO", fait);
            // La limite est écrite : une réponse tapée et un exercice d'écriture se jugent sur l'orthographe.
            Assert.Contains("une réponse tapée se juge sur l'orthographe", fait);
            Assert.Contains("fais-le TAPER", fait);
        }

        [Theory]
        [InlineData("ESPAGNOL")]
        [InlineData("ANGLAIS")]
        [InlineData("FRANCAIS")]
        [InlineData("MATHS")]
        public void Message_tape_aucun_fait(string matiere)
        {
            Assert.Null(ReponseDiteAuMicro.Fait(false, matiere));
        }

        [Theory]
        [InlineData("FRANCAIS")]
        [InlineData("MATHS")]
        [InlineData("HISTOIRE_GEO")]
        [InlineData("NSI")]
        [InlineData(null)]
        public void Hors_langue_etrangere_jamais_de_fait_meme_au_micro(string? matiere)
        {
            Assert.Null(ReponseDiteAuMicro.Fait(true, matiere));
        }

        [Theory]
        [InlineData("ESPAGNOL", "son")]
        [InlineData("ESPAGNOL", "bien")]
        [InlineData("ESPAGNOL", "es")]
        [InlineData("ESPAGNOL", "nos")]
        [InlineData("ESPAGNOL", "vive")]
        [InlineData("ESPAGNOL", "dos")]
        [InlineData("ESPAGNOL", "tres")]
        [InlineData("ALLEMAND", "es")]
        [InlineData("ALLEMAND", "du")]
        [InlineData("ITALIEN", "si")]
        [InlineData("ITALIEN", "tu")]
        [InlineData("ITALIEN", "lui")]
        public void Pas_de_mot_cle_identique_a_un_mot_francais(string matiere, string mot)
        {
            Assert.DoesNotContain(mot, VocabulaireTranscription.MotsCles(matiere)!);
        }
    }
}
