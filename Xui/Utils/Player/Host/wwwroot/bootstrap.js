// Runs inside the opaque runtime frame. The parent only relays bundled assets;
// it never forwards editor commands or workspace files through this channel.
(() => {
    const protocol = 'xui-player/1';
    const nativeFetch = globalThis.fetch.bind(globalThis);
    const pending = new Map();
    let sequence = 0;
    let compilerWorker;
    addEventListener('message', async event => {
        if (event.source !== parent || event.data?.protocol !== protocol) return;
        const message = event.data;
        if (compilerWorker) {
            compilerWorker.postMessage(message, message.bytes ? [message.bytes] : []);
            return;
        }
        if (message.action === 'asset-response') {
            const item = pending.get(message.id);
            if (!item) return;
            pending.delete(message.id);
            message.error ? item.reject(new Error(message.error)) : item.resolve(new Response(message.bytes, { status: message.status, headers: message.headers }));
        } else if (message.action === 'boot') {
            try {
                if (message.mode === 'compiler') {
                    // The opaque frame retains the security boundary, but CPU work
                    // lives in a worker. Hidden-frame timers can stall .NET's task
                    // continuations in Chromium even while the editor is visible.
                    const source = message.files.find(file => file.path === 'compiler-worker.js');
                    const url = URL.createObjectURL(new Blob([source.bytes], { type: 'text/javascript' }));
                    // A classic entry worker can be created from an opaque origin
                    // in Chromium; it loads .NET's ES modules with dynamic import.
                    compilerWorker = new Worker(url, { name: 'Xui compiler' });
                    compilerWorker.onmessage = event => {
                        if (event.data?.id === 'ready') URL.revokeObjectURL(url);
                        parent.postMessage(event.data, '*');
                    };
                    compilerWorker.onerror = event => parent.postMessage({ protocol, id: 'runtime-error', error: event.message || 'Compiler worker failed.' }, '*');
                    compilerWorker.postMessage({ protocol, action: 'boot', files: message.files });
                    return;
                }
                const imports = {}, assets = {};
                for (const file of message.files) {
                    const url = new URL(file.path, document.baseURI).href;
                    if (file.path.endsWith('.js')) {
                        // Blob modules retain their original resolution base. This also
                        // keeps the .NET loader's locateFile URLs inside bundled media.
                        let source = new TextDecoder().decode(file.bytes).replaceAll('import.meta.url', JSON.stringify(url));
                        source = source.replace(/(\bfrom\s*|\bimport\s*\(\s*)(['"])(\.\.?\/[^'"]+)\2/g,
                            (_, prefix, quote, relative) => prefix + quote + new URL(relative, url).href + quote);
                        imports[url] = URL.createObjectURL(new Blob([source], { type: 'text/javascript' }));
                    } else assets[url] = URL.createObjectURL(new Blob([file.bytes]));
                }
                const NativeFontFace = globalThis.FontFace;
                globalThis.FontFace = class extends NativeFontFace {
                    constructor(family, source, descriptors) {
                        if (typeof source === 'string') source = source.replace(/url\(([^)]+)\)/g, (_, url) => `url(${assets[new URL(url.replace(/^['"]|['"]$/g, ''), document.baseURI).href] ?? url})`);
                        super(family, source, descriptors);
                    }
                };
                const map = document.createElement('script');
                map.type = 'importmap'; map.nonce = message.nonce;
                map.textContent = JSON.stringify({ imports }); document.head.append(map);
                await import(new URL('frame.js', document.baseURI).href);
            } catch (error) { parent.postMessage({ protocol, id: 'ready', error: String(error) }, '*'); }
        }
    });
    globalThis.fetch = (input, options) => {
        const url = new URL(input instanceof Request ? input.url : input, document.baseURI);
        if (!url.href.startsWith(document.baseURI)) return nativeFetch(input, options);
        return new Promise((resolve, reject) => {
            const id = String(++sequence); pending.set(id, { resolve, reject });
            parent.postMessage({ protocol, action: 'asset', id, url: url.href }, '*');
        });
    };
    parent.postMessage({ protocol, action: 'boot-ready' }, '*');
})();
