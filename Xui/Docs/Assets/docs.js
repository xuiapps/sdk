document.querySelectorAll('.start-prompt').forEach(card => {
    const guide = card.querySelector('[data-prompt-guide]');
    const prompt = card.querySelector('.starter-prompt');
    const appName = card.querySelector('.prompt-app-name');
    const button = card.querySelector('.copy-prompt');
    const symbol = button.querySelector('.copy-symbol');
    const label = button.querySelector('.copy-label');
    const status = card.querySelector('.copy-status');
    const wink = card.querySelector('.gigi-wink');
    // Resolve beside the article, preserving a GitHub Pages project subpath.
    guide.href = new URL(guide.getAttribute('href'), new URL(location.pathname, location.origin)).href;
    guide.textContent = guide.href;
    let reset;
    let copying = false;

    function clearFeedback() {
        clearTimeout(reset);
        card.classList.remove('is-copied');
        symbol.textContent = '⧉';
        label.textContent = 'Copy prompt';
        status.textContent = '';
    }
    appName.addEventListener('input', () => {
        appName.setCustomValidity('');
        clearFeedback();
    });
    appName.addEventListener('focus', () => appName.select());
    appName.addEventListener('click', () => appName.select());

    if (!navigator.clipboard?.writeText) return; // The prompt remains selectable.
    button.hidden = false;
    button.addEventListener('click', async () => {
        if (copying) return;
        appName.setCustomValidity(appName.value.trim() ? '' : 'Enter an app name.');
        if (!appName.reportValidity()) return;
        copying = true;
        clearFeedback();
        try {
            // Input values are not part of textContent. Substitute the current
            // value in a detached copy, keeping the visible and copied wording aligned.
            const copy = prompt.cloneNode(true);
            copy.querySelector('input').replaceWith(document.createTextNode(`'${appName.value.trim()}'`));
            await navigator.clipboard.writeText(copy.textContent.trim());
            symbol.textContent = '✓';
            label.textContent = 'Copied';
            status.textContent = 'Copied to clipboard.';
            // Both poses are already loaded; decoding avoids a first-click flash.
            try { await wink.decode(); } catch { /* Copy still succeeded. */ }
            card.classList.add('is-copied');
            reset = setTimeout(clearFeedback, 3000);
        } catch {
            symbol.textContent = '⧉';
            label.textContent = 'Copy prompt';
            status.textContent = 'Could not copy. Select the prompt and copy it manually.';
        } finally {
            copying = false;
        }
    });
});

// Open the bundled editor on this site, or an explicitly configured editor host.
const playgroundConfigurations = new Map();
document.querySelectorAll('[data-playground-demo]').forEach(async link => {
    try {
        const configUrl = new URL(link.dataset.playgroundConfig, location.href).href;
        if (!playgroundConfigurations.has(configUrl)) playgroundConfigurations.set(configUrl,
            fetch(configUrl).then(response => response.ok ? response.json() : null));
        const config = await playgroundConfigurations.get(configUrl);
        if (!config?.url) return;
        const url = new URL(config.url, configUrl);
        if (!['http:', 'https:'].includes(url.protocol)) return;
        // Demo IDs remain readable paths in the query.
        url.search = `?demo=${link.dataset.playgroundDemo}`;
        link.href = url.href;
        link.hidden = false;
        link.closest('.docs-demo-editor')?.removeAttribute('hidden');
    } catch { /* The SVG and in-page demo remain available without an editor. */ }
});

// A fresh iframe owns each live demo. Closing it releases the WASM app and its resources.
document.querySelectorAll('.docs-demo').forEach(card => {
    const stage = card.querySelector('.docs-demo-stage');
    const start = card.querySelector('.docs-demo-start');
    const pill = start.querySelector('.docs-demo-pill');
    const close = card.querySelector('.docs-demo-close');
    const status = card.querySelector('.docs-demo-status');
    let frame, timeout, reveal, started;
    start.hidden = false;

    function reset() {
        clearTimeout(timeout);
        clearTimeout(reveal);
        frame?.remove();
        frame = null;
        card.classList.remove('is-loading', 'is-live');
        stage.setAttribute('aria-busy', 'false');
        start.hidden = false;
        start.disabled = false;
        pill.textContent = 'Start demo';
        start.removeAttribute('aria-hidden');
        start.style.setProperty('--progress', '0%');
        close.hidden = true;
        status.textContent = '';
    }
    function fail() {
        reset();
        status.textContent = 'Could not start the demo. Try again or open it separately.';
    }
    start.addEventListener('click', () => {
        if (frame) return;
        reset();
        started = performance.now();
        start.disabled = true;
        pill.textContent = 'Starting demo…';
        close.hidden = false;
        stage.setAttribute('aria-busy', 'true');
        card.classList.add('is-loading');
        frame = document.createElement('iframe');
        frame.title = 'Interactive Xui example';
        frame.src = card.dataset.demoUrl;
        frame.inert = true;
        const created = frame;
        frame.addEventListener('error', () => { if (frame === created) fail(); });
        stage.append(frame);
        timeout = setTimeout(fail, 90000);
    });
    close.addEventListener('click', () => { reset(); start.focus(); });
    window.addEventListener('message', event => {
        if (!frame || event.origin !== location.origin || event.source !== frame.contentWindow) return;
        if (event.data?.type === 'xui-demo-progress') {
            const progress = Math.max(0, Math.min(100, Number(event.data.percentage) || 0));
            start.style.setProperty('--progress', `${progress}%`);
        } else if (event.data?.type === 'xui-demo-ready') {
            clearTimeout(timeout);
            start.style.setProperty('--progress', '100%');
            // Avoid a flash when a cached app starts almost immediately.
            reveal = setTimeout(() => {
                card.classList.remove('is-loading');
                card.classList.add('is-live');
                stage.setAttribute('aria-busy', 'false');
                start.setAttribute('aria-hidden', 'true');
                frame.inert = false;
            }, Math.max(0, 600 - (performance.now() - started)));
        } else if (event.data?.type === 'xui-demo-error') fail();
    });
});
