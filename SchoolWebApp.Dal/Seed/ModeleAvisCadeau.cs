namespace SchoolWebApp.Dal.Seed
{
    /// <summary>
    /// LE COURRIEL « 1 H CADEAU » (AVIS_CADEAU) — Min's, le 07/12/2026 (5256) : texte de la tâche, habillage des courriels
    /// actuels (même carte bleue, même bouton orange que « Essai pas encore commencé »). HTML COMPLET : il finit par
    /// `<!--mimia:html-complet-->`. Modifiable ensuite dans Admin › Mails › Automatique.
    /// Variables : {{prenom}}, {{finPeriode}} (JJ/MM). Le bouton pointe en dur sur /connexion?suite=%2Feleves.
    /// </summary>
    public static class ModeleAvisCadeau
    {
        public const string Sujet = "Merci pour votre avis : 1 heure de cours vous est offerte 🎁";

        public const string Titre = "Merci pour votre avis";

        public const string Html = """
<!DOCTYPE html>
<html lang="fr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>1 heure de cours vous est offerte</title>
<style>:root{color-scheme:light only;supported-color-schemes:light}u + .body .gm-s{background:#000;mix-blend-mode:screen}u + .body .gm-d{background:#000;mix-blend-mode:difference}[data-ogsc] .c002D61{color:#002D61!important}[data-ogsc] .cC9D6F5{color:#C9D6F5!important}[data-ogsc] .cF2F6FF{color:#F2F6FF!important}[data-ogsc] .cFFC83D{color:#FFC83D!important}[data-ogsc] .cFFFFFF{color:#FFFFFF!important}[data-ogsb] .b002D61{background-color:#002D61!important}[data-ogsb] .b0B2552{background-color:#0B2552!important}[data-ogsb] .b1C408C{background-color:#1C408C!important}[data-ogsb] .bD63F1C{background-color:#D63F1C!important}@media (max-width:620px){.carte{padding:26px 18px!important}.titre{font-size:27px!important}.ext{padding:16px 10px!important}.btn{padding:15px 26px!important;font-size:16px!important;white-space:nowrap}}</style></head>
<body style="margin:0;padding:0;background:#002D61" class="b002D61 body">
<div style="display:none;max-height:0;overflow:hidden;opacity:0;color:#002D61" class="c002D61">Pour vous remercier de votre avis, 1 heure de cours vient d’être ajoutée à votre forfait.</div>
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="#002D61" style="background:#002D61;background-image:radial-gradient(60% 40% at 0% 0%,rgba(0,136,255,.28),rgba(0,0,0,0) 70%),radial-gradient(60% 40% at 100% 100%,rgba(255,122,92,.14),rgba(0,0,0,0) 70%),linear-gradient(#002D61,#002D61)" class="b002D61"><tr><td align="center" class="ext" style="padding:28px 16px">
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width:600px">
<tr><td align="center" style="padding:0 0 22px"><a href="https://mimia.fr/" style="text-decoration:none"><img src="https://mimia.fr/email/logo-sombre.png" width="140" height="40" alt="mimia.fr" style="display:block;border:0;width:140px;height:auto"></a></td></tr>
<tr><td class="carte b1C408C" bgcolor="#1C408C" style="background:#1C408C;background-image:linear-gradient(180deg,rgba(74,134,230,.55),rgba(28,64,140,.92) 45%,#0E265C),linear-gradient(#1C408C,#1C408C);border:2px solid #7AB8FF;box-shadow:0 0 0 1px rgba(122,184,255,.35),0 0 26px rgba(0,136,255,.35);border-radius:24px;padding:32px 34px">
<h1 class="titre cFFFFFF" style="margin:0 0 22px;font-family:Outfit,Arial,Helvetica,sans-serif;font-style:italic;font-weight:800;font-size:31px;line-height:1.2;color:#FFFFFF"><span class="gm-s"><span class="gm-d">Merci pour votre avis&nbsp;!</span></span><br><span style="color:#FFC83D" class="cFFC83D">1 heure vous est offerte 🎁</span></h1>
<p style="margin:0 0 16px;font-family:Outfit,Arial,Helvetica,sans-serif;font-size:16px;line-height:1.6;color:#F2F6FF" class="cF2F6FF"><span class="gm-s"><span class="gm-d">Bonjour {{prenom}},</span></span></p>
<p style="margin:0 0 16px;font-family:Outfit,Arial,Helvetica,sans-serif;font-size:16px;line-height:1.6;color:#F2F6FF" class="cF2F6FF"><span class="gm-s"><span class="gm-d">Merci d’avoir pris le temps de donner votre avis sur Mimia.</span></span></p>
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin:4px 0 20px"><tr><td bgcolor="#0B2552" style="background:#0B2552;background-image:linear-gradient(#0B2552,#0B2552);border:1px solid #4F7FC4;border-radius:18px;padding:16px 18px;font-family:Outfit,Arial,Helvetica,sans-serif;font-size:16px;line-height:1.6;color:#F2F6FF" class="b0B2552 cF2F6FF"><span class="gm-s"><span class="gm-d">Pour vous remercier, nous venons d’ajouter </span></span><strong style="color:#FFC83D" class="cFFC83D">1 heure de cours offerte</strong><span class="gm-s"><span class="gm-d"> au forfait de votre compte. Elle est utilisable jusqu’à la fin de votre période en cours (</span></span><strong style="color:#FFFFFF" class="cFFFFFF">{{finPeriode}}</strong><span class="gm-s"><span class="gm-d">).</span></span></td></tr></table>
<table role="presentation" cellpadding="0" cellspacing="0" border="0" align="center" style="margin:6px auto 0"><tr><td align="center" bgcolor="#D63F1C" style="border-radius:999px;background:#D63F1C;background-image:linear-gradient(180deg,#E6723B,#D63F1C 58%,#C53718),linear-gradient(#D63F1C,#D63F1C);border:2px solid #EE9A71;box-shadow:0 0 0 1px rgba(214,63,28,.3),0 0 14px rgba(214,63,28,.55),0 6px 16px rgba(0,0,0,.22)" class="bD63F1C"><a class="btn cFFFFFF" href="https://mimia.fr/connexion?suite=%2Feleves" style="display:inline-block;padding:16px 36px;font-family:Outfit,Arial,Helvetica,sans-serif;font-size:17px;font-weight:800;line-height:1.2;color:#FFFFFF;text-decoration:none;border-radius:999px"><span class="gm-s"><span class="gm-d">Lancer un cours&nbsp;&rarr;</span></span></a></td></tr></table>
<p style="margin:22px 0 16px;font-family:Outfit,Arial,Helvetica,sans-serif;font-size:14px;line-height:1.5;color:#C9D6F5" class="cC9D6F5"><span class="gm-s"><span class="gm-d">Une question&nbsp;? Envoyez-nous un message à </span></span><a href="mailto:support@mimia.fr?subject=Heure%20offerte%20Mimia" style="color:#FFC83D;font-weight:700;text-decoration:underline" class="cFFC83D">support@mimia.fr</a><span class="gm-s"><span class="gm-d">&nbsp;: une personne de l’équipe vous répond.</span></span></p>
<p style="margin:0;font-family:Outfit,Arial,Helvetica,sans-serif;font-size:16px;line-height:1.6;color:#F2F6FF" class="cF2F6FF"><span class="gm-s"><span class="gm-d">À bientôt,</span></span><br><span class="gm-s"><span class="gm-d">L’équipe Mimia</span></span></p>
</td></tr>
<tr><td align="center" style="padding:18px 10px 0;font-family:Outfit,Arial,Helvetica,sans-serif;font-size:13px;line-height:1.5;color:#C9D6F5" class="cC9D6F5"><span class="gm-s"><span class="gm-d">Votre enfant bloque&nbsp;? Son professeur cherche pourquoi.</span></span></td></tr>
</table></td></tr></table>
</body></html>
<!--mimia:html-complet-->
""";
    }
}
