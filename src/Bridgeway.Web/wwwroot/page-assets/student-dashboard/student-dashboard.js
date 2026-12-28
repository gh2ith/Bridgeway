// Explicit handlers keep HTML presentation-only and preserve native event semantics.
document.getElementById('tabBadgeProgress')?.remove();
(function () {
  document.querySelectorAll('[data-onclick="switchTab-tab-progress-1"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-progress'); };
  });
})();
