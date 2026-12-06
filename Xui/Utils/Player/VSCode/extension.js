// Browser extension entry point. The only require is VS Code's browser shim.
const vscode = require('vscode');
const decoder = new TextDecoder();
const encoder = new TextEncoder();
const escape = text => String(text).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const builtInExcludes = ['**/obj/**', '**/bin/**', '**/node_modules/**', '**/.git/**'];

function validateConfig(config) {
    if (!config || typeof config.entryType !== 'string' || !config.entryType.trim()) throw new Error('xui.player.json needs entryType: a public Xui View or Window type.');
    for (const [key, required] of [['sources', true], ['exclude', false], ['defines', false]]) {
        const values = config[key];
        if (values === undefined && !required) continue;
        if (!Array.isArray(values) || values.length > 64 || (required && !values.length) || values.some(x => typeof x !== 'string' || !x))
            throw new Error(`Invalid ${key} in xui.player.json.`);
        if (key !== 'defines' && values.some(x => x.startsWith('/') || x.includes('..') || x.includes('\\') || x.includes(':')))
            throw new Error('Source globs must stay inside the project directory.');
    }
    if (config.mode !== undefined && !['phone', 'desktop'].includes(config.mode)) throw new Error('mode must be phone or desktop.');
    return config;
}

function activate(context) {
    const diagnostics = vscode.languages.createDiagnosticCollection('xui-player');
    const log = vscode.window.createOutputChannel('Xui Player');
    context.subscriptions.push(diagnostics, log);
    let panel, ready, rejectReady, channel, activeConfiguration, sequence = 0, rootUri, state = { status: 'idle', diagnostics: [] };
    const pending = new Map();
    let sourceUris = new Map();
    let reloadOnSave = true, followSaves = false, reloadPending = false, runInFlight = false;
    let reloadTimer, reloadEpoch = 0, lastInput;

    function stopFollowingSaves() {
        ++reloadEpoch; followSaves = false; reloadPending = false; clearTimeout(reloadTimer);
    }
    function scheduleReload() {
        if (!reloadOnSave || !followSaves || !panel) return;
        reloadPending = true;
        clearTimeout(reloadTimer);
        reloadTimer = setTimeout(() => {
            if (runInFlight) return; // The current run schedules the latest saved revision when it finishes.
            reloadPending = false;
            run(activeConfiguration, true).catch(error => log.appendLine(String(error)));
        }, 300);
    }
    function savedSource(uri) {
        if (!activeConfiguration || !rootUri) return;
        const path = uri.path.slice(rootUri.path.replace(/\/$/, '').length + 1);
        const inside = uri.scheme === rootUri.scheme && uri.authority === rootUri.authority
            && uri.path.startsWith(rootUri.path.replace(/\/$/, '') + '/');
        if (uri.toString() === activeConfiguration.toString()
            || (inside && path.endsWith('.cs') && !path.split('/').some(part => ['obj', 'bin', 'node_modules', '.git'].includes(part)))) scheduleReload();
    }
    const sourceWatcher = vscode.workspace.createFileSystemWatcher('**/*.cs');
    context.subscriptions.push(sourceWatcher,
        sourceWatcher.onDidCreate(savedSource), sourceWatcher.onDidChange(savedSource), sourceWatcher.onDidDelete(savedSource),
        vscode.workspace.onDidSaveTextDocument(document => savedSource(document.uri)),
        { dispose: stopFollowingSaves });

    const read = async uri => vscode.workspace.textDocuments.find(doc => doc.uri.toString() === uri.toString())?.getText()
        ?? decoder.decode(await vscode.workspace.fs.readFile(uri));
    const findConfigurations = () => vscode.workspace.findFiles('**/xui.player.json', '**/{obj,bin,node_modules,.git}/**');
    async function listProjects() {
        const uris = await findConfigurations();
        return Promise.all(uris.sort((a, b) => a.toString().localeCompare(b.toString())).map(async uri => {
            const location = vscode.workspace.asRelativePath(uri, true);
            try {
                const config = validateConfig(JSON.parse(await read(uri)));
                return { uri, label: config.entryType, location, mode: config.mode ?? 'phone' };
            } catch (error) { return { uri, label: 'Invalid player configuration', location, error: String(error) }; }
        }));
    }
    const projectChanges = new vscode.EventEmitter();
    let refreshTimer;
    function refreshProjects() { clearTimeout(refreshTimer); projectChanges.fire(); }
    function scheduleRefresh() { clearTimeout(refreshTimer); refreshTimer = setTimeout(refreshProjects, 150); }
    const projectsView = vscode.window.createTreeView('xui.projects', { treeDataProvider: {
        onDidChangeTreeData: projectChanges.event,
        getChildren: element => element ? [] : listProjects(),
        getTreeItem: project => {
            const item = new vscode.TreeItem(project.label, vscode.TreeItemCollapsibleState.None);
            item.id = project.uri.toString(); item.resourceUri = project.uri;
            item.description = project.location;
            item.tooltip = project.error ?? `${project.label} (${project.mode})\n${project.location}`;
            item.contextValue = project.error ? 'xuiPlayerInvalidProject' : 'xuiPlayerProject';
            item.iconPath = project.error ? new vscode.ThemeIcon('error') : vscode.Uri.joinPath(context.extensionUri, 'resources/xui.svg');
            item.command = { command: 'vscode.open', title: 'Open Player Settings', arguments: [project.uri] };
            return item;
        }
    }});
    const watcher = vscode.workspace.createFileSystemWatcher('**/xui.player.json');
    context.subscriptions.push(projectChanges, projectsView, watcher,
        watcher.onDidCreate(uri => { scheduleRefresh(); savedSource(uri); }),
        watcher.onDidChange(uri => { scheduleRefresh(); savedSource(uri); }),
        watcher.onDidDelete(uri => { scheduleRefresh(); savedSource(uri); }),
        vscode.workspace.onDidChangeWorkspaceFolders(scheduleRefresh),
        vscode.workspace.onDidChangeTextDocument(event => { if (event.document.uri.path.endsWith('/xui.player.json')) scheduleRefresh(); }),
        { dispose: () => clearTimeout(refreshTimer) });

    async function project(selection) {
        let uri = selection?.uri ?? selection;
        if (typeof uri === 'string') uri = vscode.Uri.parse(uri);
        if (!uri) {
            const configs = await findConfigurations();
            if (!configs.length) throw new Error('No xui.player.json found. Create an example from the Xui sidebar or add a Player configuration.');
            uri = configs[0];
            if (configs.length > 1) {
                const pick = await vscode.window.showQuickPick(configs.map(uri => ({ label: vscode.workspace.asRelativePath(uri), uri })), { placeHolder: 'Choose a Xui Player project' });
                if (!pick) throw new Error('Project selection cancelled.');
                uri = pick.uri;
            }
        }
        const config = validateConfig(JSON.parse(await read(uri)));
        rootUri = vscode.Uri.joinPath(uri, '..');
        const exclude = `{${[...builtInExcludes, ...(config.exclude ?? [])].join(',')}}`;
        const found = new Map();
        for (const glob of config.sources)
            for (const file of await vscode.workspace.findFiles(new vscode.RelativePattern(rootUri, glob), exclude, 257))
                if (file.path.endsWith('.cs')) found.set(file.toString(), file);
        if (!found.size || found.size > 256) throw new Error('The Player supports between 1 and 256 C# files. Narrow the sources globs.');
        const files = [];
        sourceUris = new Map();
        let size = 0;
        for (const file of [...found.values()].sort((a, b) => a.path.localeCompare(b.path))) {
            const path = file.path.slice(rootUri.path.replace(/\/$/, '').length + 1);
            const text = await read(file);
            size += text.length;
            if (size > 2_000_000) throw new Error('The Player supports up to 2 million source characters.');
            files.push({ path, text }); sourceUris.set(path, file);
        }
        activeConfiguration = uri;
        return { files, entryType: config.entryType, mode: config.mode ?? 'phone', defines: config.defines ?? [] };
    }

    function showDiagnostics(items) {
        diagnostics.clear();
        const grouped = new Map();
        for (const item of items ?? []) {
            const uri = sourceUris.get(item.path);
            if (!uri) continue;
            const diagnostic = new vscode.Diagnostic(new vscode.Range(item.line, item.column, item.endLine, item.endColumn), item.message,
                item.severity === 'error' ? vscode.DiagnosticSeverity.Error : vscode.DiagnosticSeverity.Warning);
            diagnostic.code = item.id; diagnostic.source = 'Xui Player';
            const key = uri.toString();
            if (!grouped.has(key)) grouped.set(key, { uri, items: [] });
            grouped.get(key).items.push(diagnostic);
        }
        for (const group of grouped.values()) diagnostics.set(group.uri, group.items);
    }

    function open(reveal = true) {
        if (panel) { if (reveal) panel.reveal(vscode.ViewColumn.Beside, true); return; }
        const media = vscode.Uri.joinPath(context.extensionUri, 'media');
        const resources = vscode.Uri.joinPath(context.extensionUri, 'resources');
        channel = crypto.randomUUID();
        panel = vscode.window.createWebviewPanel('xuiPlayer', 'Xui Preview', vscode.ViewColumn.Beside,
            { enableScripts: true, retainContextWhenHidden: true, localResourceRoots: [media, resources] });
        panel.iconPath = vscode.Uri.joinPath(resources, 'xui.svg');
        // The static Code OSS host supplies a trusted, same-site asset location.
        // Ordinary VS Code installations continue using private webview URIs.
        const hostedAssets = context.extension?.packageJSON?.xuiPlayerAssetBase;
        const hostedUrl = hostedAssets ? new URL(hostedAssets) : undefined;
        if (hostedUrl && !['https:', 'http:'].includes(hostedUrl.protocol)) throw new Error('Invalid hosted Player asset URL.');
        const logo = hostedUrl ? new URL('resources/xui.svg', hostedUrl).href : panel.webview.asWebviewUri(panel.iconPath).toString();
        let resolveReady;
        ready = new Promise((resolve, reject) => { resolveReady = resolve; rejectReady = reject; });
        // Opening a preview without running still observes readiness failures.
        ready.catch(() => {});
        const timer = setTimeout(() => rejectReady(new Error('Preview did not initialize. Check the Xui Player output.')), 30000);
        panel.webview.onDidReceiveMessage(message => {
            if (message?.type === 'ready') { clearTimeout(timer); resolveReady(); }
            else if (message?.type === 'state') {
                state = message.state; showDiagnostics(state.diagnostics);
                if (state.status === 'idle') stopFollowingSaves();
                if (state.error) log.appendLine(state.error);
            } else if (message?.type === 'run') run(activeConfiguration).catch(error => vscode.window.showErrorMessage(String(error)));
            else if (message?.type === 'reload-on-save') {
                reloadOnSave = message.enabled === true;
                if (!reloadOnSave) { clearTimeout(reloadTimer); reloadPending = false; }
            } else if (message?.type === 'response') {
                const request = pending.get(message.id);
                if (!request) return;
                pending.delete(message.id); clearTimeout(request.timer);
                message.error ? request.reject(new Error(message.error)) : request.resolve(message.result);
            }
        }, undefined, context.subscriptions);
        panel.onDidDispose(() => {
            stopFollowingSaves();
            clearTimeout(timer); rejectReady(new Error('Preview closed.'));
            for (const request of pending.values()) { clearTimeout(request.timer); request.reject(new Error('Preview closed.')); }
            pending.clear(); panel = undefined; state = { status: 'idle', diagnostics: [] }; diagnostics.clear();
        });
        const base = hostedUrl ? new URL('media/', hostedUrl).href : panel.webview.asWebviewUri(media).toString() + '/';
        const source = hostedUrl ? hostedUrl.origin : panel.webview.cspSource;
        const nonce = crypto.randomUUID();
        panel.webview.html = `<!doctype html><html><head><meta charset="utf-8"><base href="${escape(base)}">
          <meta name="xui-channel" content="${channel}"><meta name="xui-nonce" content="${nonce}">
          <meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src ${source} blob: 'nonce-${nonce}' 'wasm-unsafe-eval'; style-src ${source} 'unsafe-inline'; font-src ${source} blob:; img-src ${source} data: blob:; connect-src ${source}; frame-src 'self' blob:; worker-src ${source} blob:;">
          <meta name="viewport" content="width=device-width,initial-scale=1"><link rel="stylesheet" href="player.css"></head>
          <body class="extension"><header><img src="${escape(logo)}" width="24" height="24" alt=""><strong>Xui Player</strong><button id="run">Run</button><button id="stop">Stop</button><label><input id="reload-on-save" type="checkbox" ${reloadOnSave ? 'checked' : ''}> Reload on save</label><span id="status" role="status">Ready</span></header>
          <main><section id="preview" aria-label="Preview"></section></main><pre id="errors" role="log"></pre>
          <script type="module" src="extension-view.js"></script></body></html>`;
    }

    async function request(action, payload, reveal = true) {
        open(reveal); await ready;
        const id = String(++sequence);
        return new Promise((resolve, reject) => {
            const timer = setTimeout(() => { pending.delete(id); reject(new Error('Xui Player timed out.')); }, 610000);
            pending.set(id, { resolve, reject, timer });
            panel.webview.postMessage({ type: 'request', channel, id, action, payload });
        });
    }
    async function run(selection, automatic = false) {
        if (!vscode.workspace.isTrusted) throw new Error('Trust this workspace before running its code.');
        if (runInFlight) throw new Error('A preview update is already in progress.');
        clearTimeout(reloadTimer); reloadPending = false; runInFlight = true;
        const epoch = reloadEpoch;
        try {
            const input = await project(selection);
            if (epoch !== reloadEpoch) return state;
            const signature = JSON.stringify(input);
            if (automatic && signature === lastInput && state.status !== 'error') return state;
            lastInput = signature; followSaves = true;
            return await request('run', input, !automatic);
        } catch (error) {
            if (epoch !== reloadEpoch) return state;
            if (automatic && panel) await request('source-error', { error: String(error) }, false);
            throw error;
        } finally {
            runInFlight = false;
            if (reloadPending) scheduleReload();
        }
    }
    async function createExample() {
        const workspace = vscode.workspace.workspaceFolders?.[0];
        if (!workspace) throw new Error('Open a folder or repository first.');
        const target = vscode.Uri.joinPath(workspace.uri, 'XuiPreview');
        try { await vscode.workspace.fs.stat(target); throw new Error('XuiPreview already exists; existing files were preserved.'); }
        catch (error) { if (error.code !== 'FileNotFound') throw error; }
        const sample = JSON.parse(decoder.decode(await vscode.workspace.fs.readFile(vscode.Uri.joinPath(context.extensionUri, 'media/example.json'))));
        await vscode.workspace.fs.createDirectory(target);
        await vscode.workspace.fs.writeFile(vscode.Uri.joinPath(target, 'xui.player.json'), encoder.encode(JSON.stringify({ entryType: sample.entryType, sources: ['*.cs'], mode: 'phone' }, null, 2)));
        for (const file of sample.files) await vscode.workspace.fs.writeFile(vscode.Uri.joinPath(target, file.path), encoder.encode(file.text));
        refreshProjects();
        await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(vscode.Uri.joinPath(target, sample.files[0].path)));
    }
    const command = (name, callback) => context.subscriptions.push(vscode.commands.registerCommand(name, async (...args) => {
        try { return await callback(...args); } catch (error) { log.appendLine(String(error)); vscode.window.showErrorMessage(String(error)); throw error; }
    }));
    command('xui.preview', open);
    command('xui.preview.run', run);
    command('xui.preview.runProject', run);
    command('xui.preview.refreshProjects', refreshProjects);
    command('xui.preview.stop', () => { stopFollowingSaves(); return panel ? request('stop') : undefined; });
    command('xui.preview.createExample', createExample);
    // Public command API also works for extensions whose agents do not consume VS Code LM tools.
    command('xui.preview.inspect', () => request('inspect'));
    command('xui.preview.screenshot', () => request('screenshot'));
    command('xui.preview.click', point => request('click', point));
    if (vscode.lm?.registerTool) context.subscriptions.push(vscode.lm.registerTool('xui_player', {
        async invoke(options, token) {
            if (token.isCancellationRequested) throw new vscode.CancellationError();
            const { action, x, y } = options.input;
            const result = action === 'run' ? await run() : action === 'status' ? state : await request(action, { x, y });
            if (action === 'screenshot' && vscode.LanguageModelDataPart?.image) {
                const bytes = Uint8Array.from(atob(result.split(',')[1]), c => c.charCodeAt(0));
                return new vscode.LanguageModelToolResult([vscode.LanguageModelDataPart.image(bytes, 'image/png')]);
            }
            return new vscode.LanguageModelToolResult([new vscode.LanguageModelTextPart(JSON.stringify(result))]);
        }
    }));
    context.subscriptions.push({ dispose: () => panel?.dispose() });
    const playgroundReady = (async () => {
        if (!vscode.workspace.getConfiguration('xui.player').get('playground', false) || !vscode.workspace.isTrusted) return;
        const projects = await listProjects();
        const example = projects.find(project => !project.error);
        if (!example) return;
        const input = await project(example);
        await vscode.commands.executeCommand('xui.projects.focus');
        const firstFile = sourceUris.get(input.files[0].path);
        await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(firstFile), { viewColumn: vscode.ViewColumn.One, preview: false });
        await run(example);
    })();
    playgroundReady.catch(error => { log.appendLine(String(error)); vscode.window.showErrorMessage(`Xui playground: ${error}`); });
    return { playgroundReady, run, listProjects, status: () => state, inspect: () => request('inspect'), screenshot: () => request('screenshot'), click: point => request('click', point) };
}
exports.activate = activate;
exports.validateConfig = validateConfig;
