/*
 * L'INSCRIPTION PAR GOOGLE (OU APPLE) ATTEND LES DEUX CASES OBLIGATOIRES — Camara, le 30/11/2026 : « tant que le parent
 * n'a pas coché au moins les deux premières cases, quand il cliquera sur Google il ne pourra pas y aller : un message
 * dans une fenêtre ». Les boutons externes de la page d'inscription portent la classe `inscription-externe`.
 *
 * Depuis le 09/12/2026 (Min's), ces deux cases n'en font plus qu'une (`AccepteConditions`).
 *
 * Case cochée : les réponses partent avec la demande (champs cachés `conditions` et `offres`), pour être gardées
 * sur le compte créé, comme par le formulaire. Sinon : la fenêtre, et rien ne part.
 */
(function () {
  'use strict';

  function caseCochee(id) {
    var c = document.getElementById(id);
    return Boolean(c && c.checked);
  }

  function ouvrirFenetre(premiereManquante) {
    var fenetre = document.getElementById('fenetre-cases-requises');
    if (!fenetre) return;

    var fermer = function () {
      if (typeof fenetre.close === 'function') fenetre.close();
      else fenetre.removeAttribute('open');
      if (premiereManquante) {
        premiereManquante.focus();
        premiereManquante.scrollIntoView({ block: 'center', behavior: 'smooth' });
      }
    };

    var bouton = fenetre.querySelector('[data-fermer]');
    if (bouton) bouton.onclick = fermer;

    if (typeof fenetre.showModal === 'function') fenetre.showModal();
    else fenetre.setAttribute('open', '');
  }

  document.addEventListener('submit', function (e) {
    var formulaire = e.target;
    if (!formulaire.classList || !formulaire.classList.contains('inscription-externe')) return;

    // UNE SEULE CASE OBLIGATOIRE DEPUIS LE 09/12/2026 : elle porte la certification parentale ET les conditions.
    if (!caseCochee('AccepteConditions')) {
      e.preventDefault();
      ouvrirFenetre(document.getElementById('AccepteConditions'));
      return;
    }

    var champConditions = formulaire.querySelector('input[name="conditions"]');
    var champOffres = formulaire.querySelector('input[name="offres"]');
    if (champConditions) champConditions.value = 'true';
    if (champOffres) champOffres.value = caseCochee('AccepteOffresEmail') ? 'true' : 'false';
  });
})();
