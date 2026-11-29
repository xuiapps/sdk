const stage = document.getElementById('demo-stage');
const mount = document.getElementById('demo-mount');
const launch = document.getElementById('demo-launch');
const launchButton = document.getElementById('launch-demo');
const launchLabel = document.getElementById('launch-label');
const status = document.getElementById('demo-status');
const poster = document.getElementById('demo-poster');
const art = document.getElementById('preview-art');
const fullSize = document.getElementById('open-demo');
const switches = [...document.querySelectorAll('[data-device][aria-pressed]')];
let device = matchMedia('(max-width: 700px)').matches ? 'phone' : 'desktop';
let frame = null, timeout = null, running = false, inView = true;
function fit() {
    if (!frame || device !== 'desktop') return;
    const scale = Math.min(1, stage.clientWidth / 960);
    frame.style.width = `${stage.clientWidth / scale}px`;
    frame.style.height = `${stage.clientHeight / scale}px`;
    frame.style.transform = `scale(${scale})`;
}
function visibility() {
    frame?.contentWindow?.postMessage({ type: 'xui-demo-visibility', visible: inView && !document.hidden }, location.origin);
}
function select(next, restart = false) {
    device = next;
    stage.dataset.device = device;
    switches.forEach(button => button.setAttribute('aria-pressed', String(button.dataset.device === device)));
    fullSize.href = `/wasm/?device=${device}`;
    poster.src = `/demo-${device}.png`;
    poster.alt = device === 'desktop' ? 'The Xui desktop gallery with demo navigation and examples' : 'The Xui mobile gallery inside the phone emulator';
    poster.width = device === 'desktop' ? 1120 : 430;
    poster.height = device === 'desktop' ? 700 : 660;
    clearTimeout(timeout);
    frame?.remove(); frame = null;
    art.hidden = false; launch.hidden = false;
    launchButton.disabled = false;
    launchLabel.textContent = `Start ${device} demo`;
    status.textContent = 'Interactive preview · No installation';
    if (restart) start();
}
function fail() {
    clearTimeout(timeout);
    running = false;
    launch.hidden = false;
    launchButton.disabled = false;
    launchLabel.textContent = 'Try again';
    status.textContent = 'The demo could not start. Retry here or open it full size.';
}
function start() {
    clearTimeout(timeout);
    running = true;
    frame?.remove();
    launch.hidden = false; launchButton.disabled = true;
    launchLabel.textContent = 'Starting the gallery…';
    status.textContent = 'Loading the app. The first visit takes a moment.';
    frame = document.createElement('iframe');
    frame.title = `Xui interactive ${device} demo`;
    frame.src = `/wasm/?device=${device}&embed=1`;
    frame.allow = 'fullscreen';
    frame.addEventListener('load', visibility);
    mount.replaceChildren(frame);
    fit();
    timeout = setTimeout(fail, 60000);
}
window.addEventListener('message', event => {
    if (event.origin !== location.origin || event.source !== frame?.contentWindow) return;
    if (event.data?.type === 'xui-demo-ready') {
        clearTimeout(timeout);
        launch.hidden = true; art.hidden = true;
        launchButton.disabled = false;
        visibility();
    } else if (event.data?.type === 'xui-demo-error') fail();
});
switches.forEach(button => button.addEventListener('click', () => {
    if (device !== button.dataset.device) select(button.dataset.device, running);
}));
launchButton.addEventListener('click', start);
document.querySelector('[data-start-demo]').addEventListener('click', () => { if (!running) start(); });
new ResizeObserver(fit).observe(stage);
new IntersectionObserver(([entry]) => { inView = entry.isIntersecting; visibility(); }, { rootMargin: '100px' }).observe(stage);
document.addEventListener('visibilitychange', visibility);
select(device);
