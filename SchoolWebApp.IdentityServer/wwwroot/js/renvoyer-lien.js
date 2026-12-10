/*
 * « RENVOYER LE LIEN » ATTEND 60 SECONDES APRÈS UN ENVOI (10/12/2026). On a vu 3 mails en 24 s pour la même
 * adresse : les renvois rapprochés ne font pas arriver le mail plus vite. Le serveur applique la même garde
 * (AccountController.EnvoyerConfirmationSiPasTropTotAsync) ; ici, on montre simplement le temps qui reste.
 */
(function () {
  'use strict';

  var bouton = document.getElementById('btn-renvoyer');
  var form = document.getElementById('form-renvoyer');
  var info = document.getElementById('renvoyer-attente');
  if (!bouton || !form) return;

  var minuteur = null;

  function bloquer(secondes) {
    if (secondes <= 0) return;
    var fin = Date.now() + secondes * 1000;
    bouton.disabled = true;

    var maj = function () {
      var reste = Math.ceil((fin - Date.now()) / 1000);
      if (reste <= 0) {
        clearInterval(minuteur);
        bouton.disabled = false;
        if (info) { info.hidden = true; info.textContent = ''; }
        return;
      }
      if (info) {
        info.hidden = false;
        info.textContent = 'Un lien vient de partir. Vous pourrez en redemander un dans ' + reste + ' s.';
      }
    };

    clearInterval(minuteur);
    maj();
    minuteur = setInterval(maj, 1000);
  }

  // Un double clic n'envoie qu'une demande.
  form.addEventListener('submit', function (e) {
    if (bouton.disabled) { e.preventDefault(); return; }
    setTimeout(function () { bouton.disabled = true; }, 0);
  });

  bloquer(parseInt(bouton.getAttribute('data-attente') || '0', 10) || 0);
})();
