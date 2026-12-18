// Revalidate launcher scripts and .NET boot configuration on each load. dotnet.js
// selects the fingerprinted assemblies for the current build.
// Keep authentication on the network. Never replay a cached page on failure.
const scope = self.registration.scope;
const launchFiles = new Set([
    'update-worker.js', 'xui-browser.js', 'canvas-player.js', 'canvas-surface.js',
    'webgl.js', '_framework/blazor.webassembly.js', '_framework/dotnet.js'
]);

// Replace older workers that intercepted portal sign-in navigations.
self.addEventListener('install', event => event.waitUntil(self.skipWaiting()));
self.addEventListener('activate', event => event.waitUntil(self.clients.claim()));

self.addEventListener('fetch', event => {
    const request = event.request;
    // The preview portal redirects document navigations to sign-in. A worker fetch can get a 401 instead.
    if (request.mode === 'navigate') return;
    if (request.method !== 'GET' || !request.url.startsWith(scope)) return;
    const path = request.url.slice(scope.length).split('?')[0];
    const pack = packs.get(event.clientId);
    // dotnet.js appends the launcher's version query to its hashed modules.
    const key = pack?.keys.get(request.url.split('?')[0]);
    if (key) {
        event.respondWith(pack.cache.match(key).catch(() => null).then(hit => hit || fetch(request)));
        return;
    }
    if (launchFiles.has(path)) event.respondWith(fetch(request, { cache: 'reload' }));
});

// A client opts in only after checking the manifest for its exact build.
// Never use the pack for a navigation, authentication or boot metadata.
const packs = new Map();
const cacheName = 'xui-assets-v1:' + scope;
self.addEventListener('message', event => {
    if (event.data?.type !== 'prepare-assets' || !event.ports[0]) return;
    const port = event.ports[0];
    const send = data => port.postMessage(data);
    event.waitUntil(prepare(event.source.id, event.data.build, send)
        .then(() => send({ done: true }))
        .catch(error => send({ error: error.message })));
});

async function prepare(clientId, build, send) {
    send({ action: 'Checking cached files', completed: 0, total: 1 });
    const response = await fetch('app-assets.json', { cache: 'no-store', redirect: 'error' });
    if (!response.ok) throw Error('Asset manifest unavailable');
    const manifest = await response.json();
    if (manifest.build !== build) throw Error('Build changed during startup');
    const cache = await caches.open(cacheName);
    const existing = new Set((await cache.keys()).map(request => request.url));
    const keys = new Map();
    const missing = [];
    for (const entry of manifest.entries) {
        const url = new URL(entry.path, scope);
        const path = url.href;
        url.searchParams.set('sha256', entry.hash);
        keys.set(path, url.href);
        if (!existing.has(url.href)) missing.push(entry);
    }
    const total = keys.size;
    let completed = total - missing.length;
    const cold = completed === 0;
    let archive;
    if (cold) {
        // The manifest supplies ZIP entry offsets and hashes from the same build.
        new DecompressionStream('deflate-raw');
        const zip = await fetch('app-assets.zip', { cache: 'no-store', redirect: 'error' });
        if (!zip.ok) throw Error('ZIP unavailable');
        const reader = zip.body.getReader();
        archive = new Uint8Array(manifest.size);
        let received = 0, percent = -1;
        for (;;) {
            const { done, value } = await reader.read();
            if (done) break;
            archive.set(value, received);
            received += value.length;
            const next = Math.floor(received * 100 / manifest.size);
            if (next !== percent) {
                percent = next;
                send({ action: 'Downloading app ZIP', completed: received, total: manifest.size });
            }
        }
        if (received !== manifest.size) throw Error('Incomplete ZIP');
    }
    async function save() {
        while (missing.length) {
            const entry = missing.pop();
            const url = new URL(entry.path, scope).href;
            let data;
            if (cold) {
                const compressed = archive.subarray(entry.offset, entry.offset + entry.length);
                const stream = new Blob([compressed]).stream().pipeThrough(new DecompressionStream('deflate-raw'));
                data = await new Response(stream).arrayBuffer();
            } else {
                const file = await fetch(url, { redirect: 'error' });
                if (!file.ok) throw Error('Asset unavailable');
                data = await file.arrayBuffer();
            }
            const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', data));
            if (data.byteLength !== entry.size || btoa(String.fromCharCode(...digest)) !== entry.hash)
                throw Error('Asset changed during startup');
            await cache.put(keys.get(url), new Response(data, { headers: { 'Content-Type': entry.mime } }));
            send({ action: cold ? 'Unpacking app files' : 'Updating app files', completed: ++completed, total });
        }
    }
    await Promise.all(Array.from({ length: 4 }, save));
    packs.set(clientId, { keys, cache });
    const live = new Set((await self.clients.matchAll()).map(client => client.id));
    const retained = new Set(keys.values());
    for (const [id, pack] of packs) {
        if (!live.has(id) && id !== clientId) packs.delete(id);
        else for (const key of pack.keys.values()) retained.add(key);
    }
    for (const key of existing) if (!retained.has(key)) await cache.delete(key);
}
