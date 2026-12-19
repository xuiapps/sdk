const protocol = 'xui-player/1';
const escape = text => String(text).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

const bundles = new Map();
const referenceCache = new Map();
async function bundle(baseUrl, report = () => {}) {
    if (!bundles.has(baseUrl)) bundles.set(baseUrl, (async () => {
        const response = await fetch(new URL('player-assets.json', baseUrl));
        if (!response.ok) throw new Error('Cannot load bundled Player assets.');
        const names = await response.json();
        let completed = 0;
        report({ stage: 'assets', completed, total: names.length });
        const files = await Promise.all(names.map(async path => {
            const response = await fetch(new URL(path, baseUrl));
            if (!response.ok) throw new Error(`Cannot load ${path}: ${response.status}`);
            const bytes = await response.arrayBuffer();
            report({ stage: 'assets', completed: ++completed, total: names.length });
            return { path, bytes };
        }));
        return files;
    })().catch(error => { bundles.delete(baseUrl); throw error; }));
    return bundles.get(baseUrl);
}

function createRuntime(baseUrl, container, hidden, onError, onProgress) {
    // A normal URI also avoids .NET rejecting VS Code's file+ resource authority.
    const runtimeBase = 'https://xui-player.invalid/';
    const iframe = document.createElement('iframe');
    iframe.title = hidden ? 'Xui compiler' : 'Xui app preview';
    // User code cannot reach the editor, extension bridge, or compiler iframe.
    iframe.setAttribute('sandbox', 'allow-scripts');
    if (hidden) iframe.style.display = 'none';
    else { iframe.style.width = '100%'; iframe.style.height = '100%'; iframe.style.border = '0'; }
    const pending = new Map();
    let sequence = 0;
    function wait(id, timeout = 120000) {
        return new Promise((resolve, reject) => {
            const started = performance.now();
            const item = { resolve, reject, timer: null, touch: () => {
                clearTimeout(item.timer);
                const remaining = Math.min(timeout, 600000 - (performance.now() - started));
                item.timer = setTimeout(() => { pending.delete(id); reject(new Error('Player stopped making progress. Restart the preview.')); }, Math.max(0, remaining));
            }};
            item.touch(); pending.set(id, item);
        });
    }
    const ready = wait('ready');
    const nonce = document.querySelector('meta[name="xui-nonce"]')?.content ?? crypto.randomUUID();
    let disposed = false;
    const totals = new Map();
    const report = progress => {
        if (disposed) return;
        if (progress.total > 0) totals.set(progress.stage, progress.total);
        for (const item of pending.values()) item.touch();
        onProgress({ ...progress, total: progress.total || totals.get(progress.stage) || 0, role: hidden ? 'compiler' : 'preview' });
    };
    const listener = async event => {
        if (event.source !== iframe.contentWindow || event.data?.protocol !== protocol) return;
        if (event.data.action === 'boot-ready') {
            try {
                const files = await bundle(baseUrl);
                if (!disposed) iframe.contentWindow.postMessage({ protocol, action: 'boot', files, nonce, mode: hidden ? 'compiler' : 'preview' }, '*');
            } catch (error) {
                const request = pending.get('ready');
                if (request) { clearTimeout(request.timer); pending.delete('ready'); request.reject(error); }
            }
            return;
        }
        if (event.data.action === 'asset') {
            const message = { protocol, action: 'asset-response', id: event.data.id };
            try {
                const url = new URL(event.data.url);
                if (!url.href.startsWith(runtimeBase)) throw new Error('Only bundled Player assets can use the relay.');
                const asset = new URL(url.href.slice(runtimeBase.length), baseUrl);
                if (!asset.href.startsWith(baseUrl)) throw new Error('Asset path escaped bundled media.');
                const isReferences = /\/references\.[a-f0-9]+\.bin$/.test(asset.pathname);
                const cached = isReferences && referenceCache.get(asset.href);
                if (cached) {
                    report({ stage: 'reference-download', completed: cached.byteLength, total: cached.byteLength });
                    Object.assign(message, { bytes: cached.slice(0), status: 200, headers: [['content-type', 'application/octet-stream']] });
                } else {
                    const response = await fetch(asset, isReferences ? { cache: 'force-cache' } : undefined);
                    let bytes;
                    if (isReferences && response.ok && response.body) {
                        const reader = response.body.getReader(), chunks = [];
                        const total = Number(response.headers.get('content-length')) || 0;
                        let completed = 0, lastReport = 0;
                        while (true) {
                            const { done, value } = await reader.read();
                            if (done) break;
                            chunks.push(value); completed += value.byteLength;
                            if (performance.now() - lastReport >= 100) {
                                report({ stage: 'reference-download', completed, total }); lastReport = performance.now();
                            }
                        }
                        const buffer = new Uint8Array(completed); let offset = 0;
                        for (const chunk of chunks) { buffer.set(chunk, offset); offset += chunk.byteLength; }
                        bytes = buffer.buffer;
                        report({ stage: 'reference-download', completed, total: completed });
                        referenceCache.set(asset.href, bytes.slice(0));
                    } else bytes = await response.arrayBuffer();
                    Object.assign(message, { bytes, status: response.status, headers: [...response.headers] });
                }
            } catch (error) { message.error = String(error); }
            if (!disposed) {
                if (message.bytes && /\/references\.[a-f0-9]+\.bin$/.test(event.data.url))
                    report({ stage: 'reference-unpack' });
                iframe.contentWindow.postMessage(message, '*', message.bytes ? [message.bytes] : []);
            }
            return;
        }
        if (event.data.id === 'progress') { report(event.data.result); return; }
        if (event.data.id === 'runtime-error') {
            onError(event.data.error);
            for (const request of pending.values()) { clearTimeout(request.timer); request.reject(new Error(event.data.error)); }
            pending.clear();
            return;
        }
        const request = pending.get(event.data.id);
        if (!request) return;
        pending.delete(event.data.id); clearTimeout(request.timer);
        event.data.error ? request.reject(new Error(event.data.error)) : request.resolve(event.data.result);
    };
    addEventListener('message', listener);
    bundle(baseUrl, report).then(files => {
        if (disposed) return;
        const bootstrap = new TextDecoder().decode(files.find(file => file.path === 'bootstrap.js').bytes);
        iframe.srcdoc = `<!doctype html><html><head><base href="${escape(runtimeBase)}"><meta charset="utf-8">
      <meta name="viewport" content="width=device-width, initial-scale=1"><style>
      html,body { margin:0; width:100%; height:100%; overflow:hidden; background:#fff; }
      body { display:flex; flex-direction:column; } #xui-canvas { width:100%; flex:1; min-height:0; touch-action:none; outline:none; }
      #loading { position:absolute; inset:45% 0 auto; text-align:center; font:14px system-ui; color:#7040a0; }
      </style></head><body><canvas id="xui-canvas" tabindex="0" aria-label="Xui preview"></canvas>
      <div id="loading">Starting Xui…</div><script nonce="${escape(nonce)}">${bootstrap.replaceAll('</script', '<\\/script')}</script></body></html>`;
    }).catch(error => { const request = pending.get('ready'); if (request) { clearTimeout(request.timer); pending.delete('ready'); request.reject(error); } });
    container.append(iframe);
    return {
        iframe,
        async request(action, payload) {
            await ready;
            const id = String(++sequence), response = wait(id);
            iframe.contentWindow.postMessage({ protocol, id, action, payload }, '*');
            return response;
        },
        dispose() {
            disposed = true; removeEventListener('message', listener); iframe.remove();
            for (const request of pending.values()) { clearTimeout(request.timer); request.reject(new Error('Player stopped.')); }
            pending.clear();
        }
    };
}

/** Host-independent Player: the website and VS Code use this same protocol. */
export class XuiPlayer {
    constructor(baseUrl, container, report = () => {}) {
        this.baseUrl = baseUrl; this.container = container; this.report = report;
        this.container.style.position ||= 'relative';
        this.compiler = null; this.preview = null; this.staging = null; this.running = false; this.generation = 0;
        this.state = { status: 'idle', diagnostics: [], progress: null };
    }
    update(state) {
        this.state = { ...this.state, ...state };
        if (!['compiling', 'starting'].includes(this.state.status)) this.state.progress = null;
        this.report(this.state);
    }
    run(project) {
        return this.start(project, async generation => {
            this.update({ status: 'compiling', diagnostics: [], error: null, progress: { stage: 'preparing' } });
            this.compiler ??= createRuntime(this.baseUrl, this.container, true,
                error => this.update({ status: 'error', error }),
                progress => { if (this.running && this.state.status === 'compiling') this.update({ progress }); });
            const compiled = await this.compiler.request('compile', { files: project.files, defines: project.defines });
            if (generation !== this.generation) throw new Error('Run cancelled.');
            this.update({ diagnostics: compiled.diagnostics });
            if (!compiled.success) this.update({ status: 'compile-error' });
            return compiled.assembly;
        });
    }
    runAssembly(project, assembly) {
        return this.start(project, () => assembly);
    }
    async start(project, getAssembly) {
        if (this.running) throw new Error('A preview is already starting.');
        this.running = true;
        const generation = ++this.generation;
        try {
            const assembly = await getAssembly(generation);
            if (generation !== this.generation) throw new Error('Run cancelled.');
            if (!assembly) return this.state;
            const next = createRuntime(this.baseUrl, this.container, false,
                error => this.update({ status: 'error', error }),
                progress => { if (generation === this.generation && this.state.status === 'starting') this.update({ progress }); });
            this.staging = next;
            // Keep the frame laid out and eligible for requestAnimationFrame.
            // Chromium can suspend visibility:hidden frames before their first
            // render. Alpha hides the replacement while the last good app stays.
            Object.assign(next.iframe.style, { position: 'absolute', inset: '0', opacity: '0', pointerEvents: 'none' });
            next.iframe.setAttribute('aria-hidden', 'true');
            this.update({ status: 'starting', progress: { stage: 'runtime', role: 'preview' } });
            const tree = await next.request('run', { assembly, entryType: project.entryType, mode: project.mode ?? 'phone' });
            if (generation !== this.generation) throw new Error('Run cancelled.');
            this.preview?.dispose(); this.preview = next; this.staging = null;
            next.iframe.style.opacity = '1'; next.iframe.style.pointerEvents = ''; next.iframe.removeAttribute('aria-hidden');
            this.update({ status: 'running', tree });
            return this.state;
        } catch (error) {
            this.staging?.dispose(); this.staging = null;
            if (generation === this.generation) this.update({ status: 'error', error: String(error) });
            throw error;
        } finally { this.running = false; }
    }
    async request(action, payload) {
        if (!this.preview) throw new Error('Run a valid preview first.');
        return this.preview.request(action, payload);
    }
    stop() {
        ++this.generation;
        this.staging?.dispose(); this.staging = null;
        this.preview?.dispose(); this.preview = null;
        this.compiler?.dispose(); this.compiler = null;
        this.update({ status: 'idle', tree: null, error: null });
    }
}
