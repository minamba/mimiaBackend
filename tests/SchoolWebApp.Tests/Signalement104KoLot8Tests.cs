using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #104 KO au retest du lot 8 (Adam, 30/11/2026, 3e, Lucía) : messages EXACTS du fil brut
    /// (pièce « fil-lot8-es3e.txt » du #110), professeur compris.
    /// </summary>
    public class Signalement104KoLot8Tests
    {
        private const string Agent = "agent-espagnol";

        private const string ProfApresEsCansada =
            "[ES]Hola de nuevo, Adam. Vamos a ver tu frase.[/ES]\n\n[ARDOISE]\nMi madre es cansada hoy.\n"
            + "✗ « es » : no es el verbo correcto aquí\n[/ARDOISE]\n\n[ES]Piensa un momento: \"cansada hoy\" ¿es algo "
            + "permanente, como su nombre o su nacionalidad? ¿O es algo que cambia, como hoy está así pero mañana puede "
            + "estar diferente? ¿Ser o estar, entonces?[/ES]";

        private const string ProfApresEstaCansado =
            "[ES]Vas mejorando, Adam, pero todavía hay dos cositas que corregir.[/ES]\n\n[ARDOISE]\nMi madre esta cansado hoy.\n"
            + "[/ARDOISE]\n\n[ES]Primero, falta un acento en \"esta\" para decir \"elle est\". Segundo, piensa: \"madre\" ¿es "
            + "masculino o femenino? Y el adjetivo debe concordar con eso.[/ES]";

        private const string ProfPronombre =
            "[ES]¡Muy bien, Adam! \"Mi hermano es alto\" — ser, porque es una característica que no cambia.[/ES]\n\n\n\n"
            + "[ES]Piensa: \"se\" es para él o ella. Tú hablas de ti mismo, con \"yo\". ¿Qué pronombre necesitas entonces?[/ES]";

        // ------------------------------------------------ 🔴 1 : « esta cansado » sans aucun ✗

        [Fact]
        public void Message_exact_esta_cansado_deux_fautes_deux_lignes_x()
        {
            const string msg = "C'est un état. Donc : Mi madre esta cansado hoy.";
            var fautes = LangueEtrangereAuTour.FautesEspagnol(msg);
            Assert.Contains(fautes, f => f.Tape == "esta");
            Assert.Contains(fautes, f => f.Tape == "cansado" && f.Pourquoi.StartsWith("accord"));

            var tableau = LangueEtrangereAuTour.TableauDesFautes(msg, fautes);
            Assert.StartsWith("Mi madre esta cansado hoy.\n", tableau);
            Assert.Contains("✗ « esta »", tableau);
            Assert.Contains("✗ « cansado » : revois l'accord", tableau);
            Assert.DoesNotContain("cansada", tableau);   // jamais la forme juste
            Assert.DoesNotContain("está", tableau);

            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", msg, ProfApresEsCansada, null, ditAuMicro: false)!;
            Assert.Contains("✗ « cansado »", fait);
            Assert.DoesNotContain("rien d'autre", fait);
            Assert.Contains("Pour chaque AUTRE faute, ajoute sa ligne", fait);   // audit 1105 : formulation « relis toute la phrase »
        }

        [Fact]
        public void Message_exact_feminin_esta_cansada_n_est_pas_valide()
        {
            const string msg = "Féminin. Mi madre esta cansada hoy.";
            var fautes = LangueEtrangereAuTour.FautesEspagnol(msg);
            Assert.Single(fautes);
            Assert.Equal("esta", fautes[0].Tape);
            Assert.DoesNotContain(LangueEtrangereAuTour.RegleApresBonneReponse,
                LangueEtrangereAuTour.Fait(Agent, "3E", msg, ProfApresEstaCansado, null, ditAuMicro: false)!);
        }

        [Theory]
        [InlineData("Mi madre está cansada hoy.")]
        [InlineData("Mi hermano está cansado.")]
        [InlineData("Ella es alta y él es alto.")]
        [InlineData("Mi madre está muy contenta.")]
        [InlineData("Mi madre tiene un coche rojo.")]       // aucun adjectif après ser/estar
        [InlineData("La madre de mi amigo es profesora.")]  // nom de métier, pas dans la liste des adjectifs
        [InlineData("La madre de mi amigo es alta.")]       // le sujet est « madre », pas « amigo »
        [InlineData("El hermano de mi madre es alto.")]
        public void Accord_juste_ou_hors_liste_aucune_faute_d_accord(string msg)
        {
            Assert.DoesNotContain(LangueEtrangereAuTour.FautesEspagnol(msg), f => f.Pourquoi.StartsWith("accord"));
        }

        [Theory]
        [InlineData("Mi hermana es alto.", "alto")]
        [InlineData("Mi padre está cansada.", "cansada")]
        [InlineData("Ella está muy enfadado.", "enfadado")]
        [InlineData("mi abuela es simpatico", "simpatico")]
        public void Accord_faux_avec_une_personne_au_genre_sur(string msg, string tape)
        {
            Assert.Contains(LangueEtrangereAuTour.FautesEspagnol(msg), f => f.Tape == tape && f.Pourquoi.StartsWith("accord"));
        }

        [Fact]
        public void Au_micro_l_accord_n_est_pas_une_erreur_de_transcription()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", "Mi madre esta cansado hoy.", ProfApresEsCansada, null, ditAuMicro: true)!;
            Assert.Contains("« esta » sans ses accents", fait); // #95 KO lot 9 : sans sa forme accentuée
            Assert.DoesNotContain("cansado", fait);
            Assert.DoesNotContain("está", fait);
        }

        // ------------------------------------------------ 🔴 2 : forme juste sans règle après une bonne réponse

        [Fact]
        public void Message_exact_me_levanto_bonne_reponse_la_regle_est_demandee()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", "Me levanto a las siete.", ProfPronombre, null, ditAuMicro: false)!;
            Assert.Contains(LangueEtrangereAuTour.RegleApresBonneReponse, fait);
        }

        [Fact]
        public void Phrase_juste_apres_les_deux_fautes_la_regle_est_demandee()
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", "Féminin. Mi madre está cansada hoy.", ProfApresEstaCansado, null, ditAuMicro: false)!;
            Assert.Contains(LangueEtrangereAuTour.RegleApresBonneReponse, fait);
        }

        [Fact]
        public void Regle_apres_bonne_reponse_aussi_en_anglais()
        {
            var fait = LangueEtrangereAuTour.Fait("agent-anglais", "3E", "I am tired today.",
                "What's wrong? How do you say « je suis fatiguée » in English?", null, ditAuMicro: false)!;
            Assert.Contains(LangueEtrangereAuTour.RegleApresBonneReponse, fait);
        }

        [Theory]
        [InlineData("Tu peux me lire un autre petit texte pour la compréhension orale, s'il te plaît ?")] // question
        [InlineData("Oui")]                                                                         // < 3 mots
        [InlineData("On passe à un autre exercice, d'accord.")]                                       // passe à autre chose
        public void Pas_de_rappel_de_regle_hors_reponse(string msg)
        {
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", msg, ProfPronombre, null, ditAuMicro: false);
            Assert.DoesNotContain(LangueEtrangereAuTour.RegleApresBonneReponse, fait ?? string.Empty);
        }

        [Fact]
        public void Pas_de_rappel_sans_question_du_professeur_ni_en_correction_en_cours()
        {
            Assert.DoesNotContain(LangueEtrangereAuTour.RegleApresBonneReponse,
                LangueEtrangereAuTour.Fait(Agent, "3E", "Me levanto a las siete.", "[ES]Muy bien.[/ES]", null, false) ?? string.Empty);
            // Correction en cours (lignes ✗) : le fait 5 dit déjà « forme juste + règle » : pas de doublon.
            var fait = LangueEtrangereAuTour.Fait(Agent, "3E", "Mi madre está cansada hoy.", ProfApresEsCansada, null, false)!;
            Assert.Contains("CORRECTION EN COURS", fait);
            Assert.DoesNotContain(LangueEtrangereAuTour.RegleApresBonneReponse, fait);
        }
    }
}
