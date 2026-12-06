// This module runs in a disposable, sandboxed iframe, never in the extension host.
const protocol = 'xui-player/1';
const reply = (id, result, error) => parent.postMessage({ protocol, id, result, error }, '*');
let bridge, lastStage, lastProgressTime = 0;
function progress(stage, completed = 0, total = 0) {
    const now = performance.now();
    if (stage !== lastStage || now - lastProgressTime >= 80 || (total > 0 && completed === total)) {
        lastStage = stage; lastProgressTime = now;
        reply('progress', { stage, completed, total });
    }
}
globalThis.xuiPlayerProgress = progress;
try {
    const { dotnet } = await import('./_framework/dotnet.js');
    progress('runtime');
    await dotnet.withModuleConfig({ onDownloadResourceProgress: (completed, total) => progress('runtime', completed, total) }).create();
    bridge = (await globalThis.getDotnetRuntime(0).getAssemblyExports('Xui.Player.Host')).Xui.Player.Host.PlayerBridge;
    reply('ready', true);
} catch (error) {
    reply('ready', null, String(error));
}
let busy = false;
async function rendered() {
    await new Promise((resolve, reject) => {
        const timer = setTimeout(() => { observer.disconnect(); reject(new Error('The app did not render its first frame.')); }, 15000);
        const check = () => {
            const loading = document.getElementById('loading');
            if (loading && loading.getAttribute('role') !== 'alert') return;
            clearTimeout(timer); observer.disconnect();
            loading ? reject(new Error(loading.textContent)) : resolve();
        };
        const observer = new MutationObserver(check);
        observer.observe(document.body, { childList: true, subtree: true, attributes: true });
        check();
    });
}
new MutationObserver(() => {
    const loading = document.getElementById('loading');
    if (loading?.getAttribute('role') === 'alert') reply('runtime-error', null, loading.textContent);
}).observe(document.body, { childList: true, subtree: true, attributes: true });
addEventListener('message', async event => {
    if (event.source !== parent || event.data?.protocol !== protocol || !bridge) return;
    const { id, action, payload } = event.data;
    if (action === 'asset-response' || action === 'boot') return;
    if (busy) { reply(id, null, 'Player is busy.'); return; }
    busy = true;
    try {
        let result;
        switch (action) {
            case 'run':
                progress('initializing');
                await bridge.Run(payload.assembly, payload.entryType, payload.mode);
                progress('rendering');
                await rendered();
                result = JSON.parse(bridge.Inspect());
                break;
            case 'inspect': result = JSON.parse(bridge.Inspect()); break;
            case 'screenshot': result = document.getElementById('xui-canvas').toDataURL('image/png'); break;
            case 'click': {
                const canvas = document.getElementById('xui-canvas');
                const { x, y } = payload;
                if (!Number.isFinite(x) || !Number.isFinite(y) || x < 0 || y < 0 || x > canvas.clientWidth || y > canvas.clientHeight)
                    throw new Error('Click coordinates must be inside the preview canvas, in CSS pixels.');
                const api = (await globalThis.getDotnetRuntime(0).getAssemblyExports('Xui.Runtime.Browser')).Xui.Runtime.Browser.Actual.BrowserWindow;
                api.OnPointer(0, 1, false, 0, x, y);
                api.OnPointer(2, 1, false, 0, x, y);
                await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
                result = JSON.parse(bridge.Inspect());
                break;
            }
            default: throw new Error('Unknown Player action.');
        }
        reply(id, result);
    } catch (error) { reply(id, null, String(error)); }
    finally { busy = false; }
});
addEventListener('error', event => reply('runtime-error', null, event.message));
addEventListener('unhandledrejection', event => reply('runtime-error', null, String(event.reason)));
