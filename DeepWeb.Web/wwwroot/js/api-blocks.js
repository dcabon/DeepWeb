// Odświeżanie bloków API, które mają ustawione data-refresh (sekundy).
(function () {
    document.querySelectorAll('[data-api-block][data-refresh]').forEach(function (block) {
        const seconds = parseInt(block.dataset.refresh, 10);
        const body = block.querySelector('.api-block-body');
        if (!body || !(seconds > 0)) return;

        setInterval(async function () {
            if (document.hidden) return;
            try {
                const response = await fetch('/blocks/' + block.dataset.apiBlock, { headers: { 'Accept': 'text/html' } });
                if (response.ok) {
                    body.innerHTML = await response.text();
                }
            } catch (e) {
                // Sieć chwilowo niedostępna — zostawiamy poprzednie dane.
            }
        }, Math.max(seconds, 5) * 1000);
    });
})();
