using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #113 (Adam, 30/11/2026, Espagnol, Lucía) — « [COMPREHENSION_ORALA][/COMPREHENSION_ORALA] » puis
    /// « [COMPREHENSION_ORAL] … [/COMPREHENSION_ORAL] » : le bilan pour le parent s'affichait et était lu à l'élève.
    /// Message EXACT du fil d'Adam (fil-es2de.txt, 05:01:32). Aucun appel au modèle.
    /// </summary>
    public class Signalement113BalisesMalEcritesTests
    {
        private const string MessageAdam = """
            ¡Muy bien! [ES]Pedro olvidó su mochila, es correcto.[/ES] También se levantó temprano, desayunó rápido y fue a la escuela en bicicleta — la idea principal la captaste bien.

            [ES]Vale, vamos a practicar la pronunciación. Repite: perro.[/ES]

            Adelante, dilo al micrófono cuando estés listo.

            [COMPREHENSION_ORALA]
            [/COMPREHENSION_ORALA]

            [COMPREHENSION_ORAL]
            langue: es
            passage:
            Pedro se levantó temprano. Desayunó rápido y fue a la escuela en bicicleta. Cuando llegó, se dio cuenta de que había olvidado su mochila en casa.
            reponse:
            Pedro olvidó su mochila.
            comprehension:
            Adam a saisi l'information principale et la plus marquante de l'histoire, l'oubli du sac à dos. Les détails précédents (se lever tôt, le petit-déjeuner rapide, aller à l'école en vélo) n'ont pas été restitués dans sa réponse.
            remarque:
            Bonne compréhension globale pour une première écoute. On pourra retravailler la restitution plus complète d'un récit court la prochaine fois.
            [/COMPREHENSION_ORAL]
            """;

        private static string ParFlux(string texte, int taille)
        {
            var filtre = new ApartesInternes.Filtre();
            var sortie = string.Empty;
            for (var i = 0; i < texte.Length; i += taille)
            {
                sortie += filtre.Passer(texte.Substring(i, Math.Min(taille, texte.Length - i)));
            }

            return sortie + filtre.Terminer();
        }

        private static int Occurrences(string texte, string motif) =>
            (texte.Length - texte.Replace(motif, string.Empty).Length) / motif.Length;

        [Fact]
        public void Texte_complet_noms_corriges_bloc_vide_retire_et_archive_lisible()
        {
            var corrige = BalisesMalEcrites.Corriger(MessageAdam);

            Assert.DoesNotContain("ORALA", corrige);
            Assert.DoesNotContain("[COMPREHENSION_ORAL]", corrige);
            Assert.DoesNotContain("[/COMPREHENSION_ORAL]", corrige);
            Assert.Equal(1, Occurrences(corrige, "[COMPREHENSION_ORALE]"));
            Assert.Equal(1, Occurrences(corrige, "[/COMPREHENSION_ORALE]"));

            // Le bilan pour le parent est bien enregistrable (le lecteur cherche le nom exact).
            Assert.Null(LecteurComprehensionOrale.Lire(MessageAdam));
            var archive = LecteurComprehensionOrale.Lire(corrige);
            Assert.NotNull(archive);

            // Et, une fois retiré comme le fait le front, il ne reste rien du bilan.
            var visible = LecteurComprehensionOrale.Retirer(corrige);
            Assert.DoesNotContain("comprehension:", visible);
            Assert.DoesNotContain("COMPREHENSION", visible);
            Assert.Contains("Adelante, dilo al micrófono", visible);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(5)]
        [InlineData(7)]
        [InlineData(13)]
        [InlineData(40)]
        public void Flux_en_morceaux_meme_resultat_que_le_texte_entier(int taille)
        {
            var flux = ParFlux(MessageAdam, taille);

            Assert.DoesNotContain("[COMPREHENSION_ORAL]", flux);
            Assert.DoesNotContain("[/COMPREHENSION_ORAL]", flux);
            Assert.DoesNotContain("ORALA]", flux);
            Assert.Equal(ApartesInternes.Retirer(MessageAdam), BalisesMalEcrites.Corriger(flux));
            // Dans le flux, les noms sont corrigés ; le bloc vide (corrigé lui aussi) est masqué par le front.
            Assert.Equal(2, Occurrences(flux, "[COMPREHENSION_ORALE]"));
        }

        [Theory]
        [InlineData("[RELECTURE]\nforma: perro\n[/RELECTURE]\n¡Muy bien!")]
        [InlineData("[ARDOISE]\n3 + 4 = 7\n[/ARDOISE]")]
        [InlineData("[DICTEE]Le chat dort.[/DICTEE]")]
        [InlineData("[COMPREHENSION_ORALE]\nlangue: es\n[/COMPREHENSION_ORALE]")]
        [InlineData("[TYPE_DICTEE] [ES]hola[/ES] [sic] [A_ECOUTER]3[/A_ECOUTER] [FIN_SEANCE]")]
        [InlineData("Regarde [ceci] et [CECI] : (3 + 4) × 2 = 14 [")]
        [InlineData("[DICTEE_SUPPRIMEE]12[/DICTEE_SUPPRIMEE] [EXPRESSION_ECRITE]x[/EXPRESSION_ECRITE]")]
        public void Balises_connues_et_texte_ordinaire_inchanges(string texte)
        {
            Assert.Equal(texte, BalisesMalEcrites.Corriger(texte));
            foreach (var taille in new[] { 1, 2, 4, 9 })
            {
                var filtre = new BalisesMalEcrites.Filtre();
                var sortie = string.Empty;
                for (var i = 0; i < texte.Length; i += taille)
                    sortie += filtre.Passer(texte.Substring(i, Math.Min(taille, texte.Length - i)));
                Assert.Equal(texte, sortie + filtre.Terminer());
            }
        }

        [Theory]
        [InlineData("EXPRESION_ORALE", "EXPRESSION_ORALE")]
        [InlineData("DICTEE_CORRIGE", "DICTEE_CORRIGEE")]
        [InlineData("COMPREHENSION_ORAL", "COMPREHENSION_ORALE")]
        [InlineData("EVALUATON", "EVALUATION")]
        public void Autres_balises_de_bilan_mal_ecrites(string faute, string juste)
        {
            Assert.Equal(juste, BalisesMalEcrites.NomCorrige(faute));
        }

        [Theory]
        [InlineData("RAPORT")]       // trop court : jamais corrigé
        [InlineData("ARDOISE")]
        [InlineData("RELECTURE")]
        [InlineData("COMPREHENSION_ORALE")]
        [InlineData("TOUT_AUTRE_CHOSE")]
        public void Pas_de_correction_hors_bilan(string nom)
        {
            Assert.Null(BalisesMalEcrites.NomCorrige(nom));
        }
    }
}
