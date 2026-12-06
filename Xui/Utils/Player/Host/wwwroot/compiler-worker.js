// This module executes inside a dedicated worker owned by the opaque compiler
// frame. It has no editor capability, workspace access, or application entry point.
const protocol = 'xui-player/1';
const baseUrl = 'https://xui-player.invalid/';
const reply = (id, result, error) => postMessage({ protocol, id, result, error });
const pending = new Map();
let sequence = 0, bridge, busy = false, lastStage, lastProgressTime = 0;

globalThis.xuiPlayerProgress = (stage, completed = 0, total = 0) => {
    const now = performance.now();
    if (stage !== lastStage || now - lastProgressTime >= 80 || (total > 0 && completed === total)) {
        lastStage = stage; lastProgressTime = now;
        reply('progress', { stage, completed, total });
    }
};

// Every fetch still passes through the parent's bounded bundled-asset relay.
globalThis.fetch = input => new Promise((resolve, reject) => {
    const url = new URL(input instanceof Request ? input.url : input, baseUrl);
    if (!url.href.startsWith(baseUrl)) { reject(new Error('Only bundled Player assets are available to the compiler.')); return; }
    const id = String(++sequence); pending.set(id, { resolve, reject });
    postMessage({ protocol, action: 'asset', id, url: url.href });
});

addEventListener('message', async event => {
    if (event.data?.protocol !== protocol) return;
    const message = event.data;
    if (message.action === 'asset-response') {
        const request = pending.get(message.id);
        if (!request) return;
        pending.delete(message.id);
        message.error ? request.reject(new Error(message.error))
            : request.resolve(new Response(message.bytes, { status: message.status, headers: message.headers }));
        return;
    }
    if (message.action === 'boot') {
        try {
            const modules = new Map();
            for (const file of message.files.filter(file => file.path.startsWith('_framework/') && file.path.endsWith('.js'))) {
                const url = new URL(file.path, baseUrl).href;
                const source = new TextDecoder().decode(file.bytes).replaceAll('import.meta.url', JSON.stringify(url));
                modules.set(url, URL.createObjectURL(new Blob([source], { type: 'text/javascript' })));
            }
            const { dotnet } = await import(modules.get(new URL('_framework/dotnet.js', baseUrl).href));
            globalThis.xuiPlayerProgress('runtime');
            // Workers have no import maps. The .NET loader supplies all module
            // locations through this supported hook; other assets use the relay.
            await dotnet.withResourceLoader((type, name, url) => modules.get(new URL(url, baseUrl).href))
                .withModuleConfig({ onDownloadResourceProgress: (completed, total) => globalThis.xuiPlayerProgress('runtime', completed, total) })
                .create();
            bridge = (await globalThis.getDotnetRuntime(0).getAssemblyExports('Xui.Player.Host')).Xui.Player.Host.PlayerBridge;
            reply('ready', true);
        } catch (error) { reply('ready', null, String(error)); }
        return;
    }
    if (message.action !== 'compile' || !bridge) { reply(message.id, null, 'Compiler is not ready or the action is unsupported.'); return; }
    if (busy) { reply(message.id, null, 'Compiler is busy.'); return; }
    busy = true;
    try { reply(message.id, JSON.parse(await bridge.Compile(JSON.stringify(message.payload), baseUrl))); }
    catch (error) { reply(message.id, null, String(error)); }
    finally { busy = false; }
});
addEventListener('error', event => reply('runtime-error', null, event.message));
addEventListener('unhandledrejection', event => reply('runtime-error', null, String(event.reason)));
