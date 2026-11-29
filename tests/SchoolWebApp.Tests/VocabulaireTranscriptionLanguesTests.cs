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

        [Theory]
        [InlineData("agent-espagnol")]
        [InlineData("agent-anglais")]
        [InlineData("agent-allemand")]
        public void Le_professeur_de_langue_juge_le_son_d_une_reponse_dite(string agent)
        {
            var specialite = PromptsPedagogiques.Specialite(agent);
            Assert.Contains("juge le SON", specialite);
            Assert.Contains("n'est pas C", specialite);
        }

        [Fact]
        public void Un_professeur_hors_langue_ne_recoit_pas_la_regle()
        {
            Assert.DoesNotContain("juge le SON", PromptsPedagogiques.Specialite("agent-maths"));
        }
    }
}
