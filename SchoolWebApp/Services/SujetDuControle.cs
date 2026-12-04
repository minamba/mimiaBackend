using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LE SUJET DONNÉ PAR L'ÉLÈVE FIXE CE QU'ON TRAVAILLE — retour d'une maman, conversation 67 (espagnol, 29/11/2026).
    ///
    /// Contrôle n° 64, sujet tapé par l'élève : « Les verbes irréguliers ser tener estar et les verbes pronominaux ».
    /// Lucía a fait tener, puis est partie d'elle-même sur poder, querer, preferir (« un verbe du même type ») ; l'enfant :
    /// « c'est pas du tout ce que j'ai ». Pire : elle a écrit ce détour dans [CONTROLE_NOTIONS] (notion « verbes à
    /// diphtongue », source PREPARATION, 18:37), qui est ainsi ENTRÉ au programme du contrôle pour les séances
    /// suivantes. Les pronominaux, eux, n'ont été vus qu'à la dernière minute, à la demande de l'enfant.
    ///
    /// La consigne du bloc disait seulement « s'il veut faire autre chose, suis-le » : rien n'empêchait le professeur
    /// d'élargir LUI-MÊME. Une phrase, posée seulement quand le sujet est précis (pas « contrôle d'espagnol ») et le
    /// programme connu ; elle CITE le sujet pour que le modèle compare à du texte, pas à une idée.
    /// </summary>
    public static class SujetDuControle
    {
        public static string Consigne(string? sujet, string? matiereLibelle, bool perimetreConnu)
        {
            var propre = (sujet ?? string.Empty).Trim();
            if (!perimetreConnu || propre.Length == 0 || TitreDeControle.EstGenerique(propre, matiereLibelle)) return string.Empty;

            // PROGRAMME DÉJÀ LISTÉ = DANS LE CADRE (CORRIGER d'Ismail, 04/12) : le programme connu peut contenir plus
            // que le sujet tapé, et [CONTROLE_PRET] + « travaille les notions où il hésite » portent sur TOUT ce
            // programme. Seul est interdit ce qui n'est NI dans le sujet NI dans le programme listé ici.
            return $"Son sujet (« {propre} ») fixe ce que vous travaillez : chaque élément qu'il y nomme passe en "
                + "priorité. N'ajoute de toi-même aucune notion qui n'est ni dans ce sujet ni dans le programme déjà "
                + "listé ici (pas d'autres verbes ni d'autres règles « du même type »), sauf s'il le demande ; dans "
                + "[CONTROLE_NOTIONS], n'écris que des notions de ce sujet ou de ce programme. ";
        }
    }
}
