(() => {
    const list = document.querySelector('[data-review-list]');
    const url = new URL(window.location.href);
    url.searchParams.set('fragment', 'true');

    let lastHtml;
    let refreshing = false;
    let pending = false;

    async function refresh() {
        pending = true;
        if (refreshing) return;

        refreshing = true;
        try {
            while (pending) {
                pending = false;
                const response = await fetch(url, { redirect: 'manual' });
                if (!response.ok) continue;

                const html = await response.text();
                if (html === lastHtml) continue;
                const focusedLink = document.activeElement.closest('a');
                const focusedHref = list.contains(focusedLink) ? focusedLink.href : null;

                list.innerHTML = html;
                lastHtml = html;
                if (focusedHref) {
                    Array.from(list.querySelectorAll('a'))
                        .find(link => link.href === focusedHref)?.focus({ preventScroll: true });
                }
            }
        } catch {
            // The next stream event retries a failed request.
        } finally {
            refreshing = false;
        }
    }

    const updates = new EventSource(list.dataset.reviewUpdates);
    updates.addEventListener('message', refresh);
})();
