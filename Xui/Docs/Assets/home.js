const stage = document.getElementById('demo-stage');
const mount = document.getElementById('demo-mount');
const launch = document.getElementById('demo-launch');
const launchButton = document.getElementById('launch-demo');
const launchLabel = document.getElementById('launch-label');
const status = document.getElementById('demo-status');
const progress = document.getElementById('demo-progress');
const poster = document.getElementById('demo-poster');
const art = document.getElementById('preview-art');
const section = document.getElementById('demo');
const dialog = document.getElementById('demo-dialog');
const curtain = document.getElementById('demo-transition');
const closeButton = document.getElementById('close-demo');
const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
const placeholder = document.createComment('Demo position in the homepage');
section.before(placeholder);
const switches = [...document.querySelectorAll('[data-device][aria-pressed]')];
let device = 'phone';
let requestedDevice = device, previewSequence = 0, previewFade = null;
let frame = null, timeout = null, activeRun = null, fade = null;
let scrollPosition = 0, returnFocus = null;
const delay = milliseconds => new Promise(resolve => setTimeout(resolve, milliseconds));

// A single white curtain covers every layout or surface change. Cancelling a run
// also cancels its fade; continuations check identity before touching the new run.
async function fadeTo(opacity) {
    curtain.hidden = false;
    if (reducedMotion.matches) {
        curtain.style.opacity = opacity;
        return;
    }
    const animation = curtain.animate(
        [{ opacity: getComputedStyle(curtain).opacity }, { opacity }],
        { duration: reducedMotion.matches ? 0 : 300, easing: 'ease-in-out', fill: 'forwards' });
    fade = animation;
    await animation.finished.catch(() => {});
    if (fade === animation) {
        curtain.style.opacity = opacity;
        animation.cancel();
        fade = null;
    }
}
function cancelRun() {
    activeRun = null;
    clearTimeout(timeout);
    if (fade) {
        curtain.style.opacity = getComputedStyle(curtain).opacity;
        fade.cancel();
        fade = null;
    }
}
function expand() {
    if (dialog.open) return;
    // Capture focus and scroll at click time, before the launch button is disabled.
    dialog.append(section, curtain);
    document.documentElement.classList.add('demo-active');
    closeButton.hidden = false;
    dialog.showModal();
    closeButton.focus({ preventScroll: true });
}
function closeDemo() {
    cancelPreviewTransition();
    cancelRun();
    curtain.hidden = true;
    curtain.style.opacity = 0;
    document.body.append(curtain);
    select(device);
    if (dialog.open) dialog.close();
    closeButton.hidden = true;
    placeholder.after(section);
    document.documentElement.classList.remove('demo-active');
    window.scrollTo({ top: scrollPosition, behavior: 'instant' });
    returnFocus?.focus({ preventScroll: true });
}
closeButton.addEventListener('click', closeDemo);
dialog.addEventListener('cancel', event => {
    event.preventDefault();
    closeDemo();
});
document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && activeRun && !dialog.open) closeDemo();
});
function fit() {
    if (!frame || device !== 'desktop') return;
    // Matches DesktopDemoShell.CompactWidth: wrap first, then scale the icon-rail layout.
    const scale = Math.min(1, stage.clientWidth / 600);
    frame.style.width = `${stage.clientWidth / scale}px`;
    frame.style.height = `${stage.clientHeight / scale}px`;
    frame.style.transform = `scale(${scale})`;
}
function visibility() {
    frame?.contentWindow?.postMessage({ type: 'xui-demo-visibility', visible: dialog.open && !document.hidden }, location.origin);
}
function select(next) {
    device = next;
    requestedDevice = next;
    stage.dataset.device = device;
    switches.forEach(button => button.setAttribute('aria-pressed', String(button.dataset.device === device)));
    poster.src = `/demo-${device}.png`;
    poster.alt = device === 'desktop' ? 'The Xui desktop gallery with demo navigation and examples' : 'The Xui mobile gallery inside the phone emulator';
    poster.width = device === 'desktop' ? 1120 : 430;
    poster.height = device === 'desktop' ? 700 : 660;
    clearTimeout(timeout);
    frame?.remove(); frame = null;
    stage.dataset.state = 'idle';
    art.hidden = false; launch.hidden = false;
    launchButton.disabled = false;
    launchButton.style.setProperty('--load-progress', 0);
    launchButton.removeAttribute('aria-busy');
    progress.hidden = true;
    progress.value = 0;
    launchLabel.textContent = `Start ${device} demo`;
    status.textContent = 'Interactive preview · No installation';
}
function cancelPreviewTransition() {
    previewSequence++;
    previewFade?.cancel();
    previewFade = null;
    stage.style.opacity = 1;
}
async function fadePreview(opacity) {
    const from = getComputedStyle(stage).opacity;
    previewFade?.cancel();
    previewFade = null;
    stage.style.opacity = from;
    if (reducedMotion.matches) { stage.style.opacity = opacity; return; }
    const animation = stage.animate([{ opacity: from }, { opacity }],
        { duration: 300, easing: 'ease-in-out', fill: 'forwards' });
    previewFade = animation;
    await animation.finished.catch(() => {});
    if (previewFade === animation) {
        stage.style.opacity = opacity;
        animation.cancel();
        previewFade = null;
    }
}
async function selectPreview(next) {
    const sequence = ++previewSequence;
    requestedDevice = next;
    launchButton.disabled = true;
    const image = new Image();
    image.src = `/demo-${next}.png`;
    const decoded = image.decode().catch(() => {});
    await fadePreview(0);
    await decoded;
    if (sequence !== previewSequence) return;
    select(next);
    launchButton.disabled = true;
    await poster.decode().catch(() => {});
    if (sequence !== previewSequence) return;
    await fadePreview(1);
    if (sequence !== previewSequence) return;
    launchButton.disabled = false;
}
function reportProgress(value) {
    const run = activeRun;
    if (!run || run.failed || run.ready || !Number.isFinite(value)) return;
    run.progress = Math.max(run.progress, Math.min(100, Math.max(0, value)));
    progress.value = run.progress;
    launchButton.style.setProperty('--load-progress', run.progress / 100);
    status.textContent = run.progress < 100 ? 'Downloading app files. The first visit takes a moment.' : 'Files loaded. Preparing the first frame…';
}
function fail() {
    const run = activeRun;
    if (!run || run.failed) return;
    run.failed = true;
    clearTimeout(timeout);
    frame?.remove(); frame = null;
    // If rendering fails during the final reveal, release the curtain as well.
    if (run.revealing) {
        fade?.cancel(); fade = null;
        curtain.hidden = true;
        curtain.style.opacity = 0;
    }
    stage.dataset.state = 'error';
    launch.hidden = false;
    launchButton.disabled = false;
    launchButton.removeAttribute('aria-busy');
    progress.hidden = true;
    launchLabel.textContent = 'Try again';
    status.textContent = 'The demo could not start. Retry here or close the demo.';
}
async function reveal(run) {
    if (run !== activeRun || !run.ready || !run.loaderVisible || run.revealing || run.failed) return;
    run.revealing = true;
    // Even a cached, instant startup gets one calm, readable loading state.
    await delay(Math.max(0, 600 - (performance.now() - run.shownAt)));
    if (run !== activeRun || run.failed) return;
    await fadeTo(1);
    if (run !== activeRun || run.failed) return;
    launch.hidden = true;
    launchButton.removeAttribute('aria-busy');
    frame.style.opacity = 1;
    frame.inert = false;
    visibility();
    await fadeTo(0);
    if (run !== activeRun || run.failed) return;
    curtain.hidden = true;
    stage.dataset.state = 'running';
}
async function start(next = device) {
    if (!dialog.open && activeRun) return;
    cancelPreviewTransition();
    requestedDevice = next;
    if (!dialog.open) {
        scrollPosition = window.scrollY;
        returnFocus = document.activeElement;
    }
    cancelRun();
    const run = { progress: 0, ready: false, failed: false, loaderVisible: false, revealing: false };
    activeRun = run;
    stage.dataset.state = 'transitioning';
    launchButton.disabled = true;
    await fadeTo(1);
    if (run !== activeRun) return;
    expand();
    select(next);
    stage.dataset.state = 'loading';
    art.hidden = true;
    launchButton.disabled = true;
    launchButton.setAttribute('aria-busy', 'true');
    progress.hidden = false;
    launchLabel.textContent = 'Starting demo…';
    status.textContent = 'Loading the app. The first visit takes a moment.';
    frame = document.createElement('iframe');
    run.frame = frame;
    frame.title = `Xui interactive ${device} demo`;
    frame.src = `/wasm/?device=${device}&embed=1`;
    frame.allow = 'fullscreen';
    frame.style.opacity = 0;
    frame.inert = true;
    frame.addEventListener('load', visibility);
    mount.replaceChildren(frame);
    fit();
    timeout = setTimeout(fail, 60000);
    await fadeTo(0);
    if (run !== activeRun) return;
    curtain.hidden = true;
    run.loaderVisible = true;
    run.shownAt = performance.now();
    void reveal(run);
}
window.addEventListener('message', event => {
    if (event.origin !== location.origin || !frame || event.source !== frame.contentWindow) return;
    const run = activeRun;
    if (!run || run.frame !== frame || run.failed) return;
    if (event.data?.type === 'xui-demo-progress') {
        reportProgress(event.data.percentage);
    } else if (event.data?.type === 'xui-demo-ready') {
        clearTimeout(timeout);
        reportProgress(100);
        run.ready = true;
        status.textContent = 'Opening the gallery…';
        void reveal(run);
    } else if (event.data?.type === 'xui-demo-error') fail();
});
switches.forEach(button => button.addEventListener('click', () => {
    if (requestedDevice !== button.dataset.device) {
        if (dialog.open) void start(button.dataset.device);
        else if (!activeRun) void selectPreview(button.dataset.device);
    }
}));
launchButton.addEventListener('click', () => void start());
new ResizeObserver(fit).observe(stage);
document.addEventListener('visibilitychange', visibility);
select(device);


// DemoApp builds are prereleases, which GitHub excludes from /releases/latest.
async function resolveDesktopDownloads() {
    const links = [...document.querySelectorAll('[data-release-asset]')];
    const status = document.getElementById('download-status');
    try {
        const response = await fetch('https://api.github.com/repos/xuiapps/sdk/releases?per_page=100');
        if (!response.ok) return;
        const releases = await response.json();
        releases.sort((a, b) => (b.published_at ?? "").localeCompare(a.published_at ?? ""));
        for (const release of releases) {
            if (release.draft || !release.tag_name.startsWith('demoapp-')) continue;
            const assets = new Set(release.assets.map(asset => asset.name));
            if (!links.every(link => assets.has(link.dataset.releaseAsset))) continue;
            const base = 'https://github.com/xuiapps/sdk/releases/download/' + encodeURIComponent(release.tag_name);
            for (const link of links) link.href = base + '/' + link.dataset.releaseAsset;
            status.textContent = release.name || release.tag_name;
            return;
        }
        status.textContent = 'Desktop downloads will appear here when the first build is published.';
    } catch {
        // The release listing remains accessible if the API is offline or rate-limited.
    }
}
resolveDesktopDownloads();
