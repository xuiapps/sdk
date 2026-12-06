import { initialize } from '@codingame/monaco-vscode-api';
import { registerServiceInitializeParticipant } from '@codingame/monaco-vscode-api/lifecycle';
import { ISearchService } from '@codingame/monaco-vscode-api/vscode/vs/workbench/services/search/common/search.service';
import { SearchProviderType } from '@codingame/monaco-vscode-api/vscode/vs/workbench/services/search/common/search';
import { match } from '@codingame/monaco-vscode-api/vscode/vs/base/common/glob';
import { URI } from '@codingame/monaco-vscode-api/vscode/vs/base/common/uri';
import { registerExtension, ExtensionHostKind } from '@codingame/monaco-vscode-api/extensions';
import getWorkbench from '@codingame/monaco-vscode-workbench-service-override';
import getExtensions from '@codingame/monaco-vscode-extensions-service-override';
import getConfiguration from '@codingame/monaco-vscode-configuration-service-override';
import getSearch from '@codingame/monaco-vscode-search-service-override';
import getTextmate from '@codingame/monaco-vscode-textmate-service-override';
import getTheme from '@codingame/monaco-vscode-theme-service-override';
import getLanguages from '@codingame/monaco-vscode-languages-service-override';
import getModel from '@codingame/monaco-vscode-model-service-override';
import getNotifications from '@codingame/monaco-vscode-notifications-service-override';
import getDialogs from '@codingame/monaco-vscode-dialogs-service-override';
import getExplorer from '@codingame/monaco-vscode-explorer-service-override';
import getOutput from '@codingame/monaco-vscode-output-service-override';
import getPreferences from '@codingame/monaco-vscode-preferences-service-override';
import getStorage from '@codingame/monaco-vscode-storage-service-override';
import { RegisteredFileSystemProvider, RegisteredMemoryFile, registerFileSystemOverlay } from '@codingame/monaco-vscode-files-service-override';
import editorWorker from 'monaco-editor/esm/vs/editor/editor.worker.js?worker&url';
import extensionWorker from '@codingame/monaco-vscode-api/workers/extensionHost.worker?worker&url';
import textmateWorker from '@codingame/monaco-vscode-textmate-service-override/worker?worker&url';
import searchWorker from '@codingame/monaco-vscode-search-service-override/worker?worker&url';
import outputWorker from '@codingame/monaco-vscode-output-service-override/worker?worker&url';
import '@codingame/monaco-vscode-csharp-default-extension';
import '@codingame/monaco-vscode-json-default-extension';
import '@codingame/monaco-vscode-theme-defaults-default-extension';
import '@codingame/monaco-vscode-theme-seti-default-extension';

const base = new URL('./', location.href);
const favicon = document.createElement('link');
favicon.rel = 'icon';
favicon.href = new URL('extensions/xui-player/resources/xui.svg', base).href;
document.head.append(favicon);
const workers = { editorWorkerService: editorWorker, extensionHostWorkerMain: extensionWorker,
    TextMateWorker: textmateWorker, LocalFileSearchWorker: searchWorker, OutputLinkDetectionWorker: outputWorker };
globalThis.MonacoEnvironment = {
    getWorkerUrl: (_, label) => workers[label] ?? editorWorker,
    getWorkerOptions: () => ({ type: 'module' }),
    getWorker: (_, label) => new Worker(workers[label] ?? editorWorker, { type: 'module' })
};
async function json(relative) {
    const response = await fetch(new URL(relative, base));
    if (!response.ok) throw new Error(`Could not load ${relative} (${response.status}).`);
    return response.json();
}
try {
    const demo = new URL(location.href).searchParams.get('demo');
    const demos = await json('examples/demos/index.json');
    if (demo && !demos.some(item => item.id === demo)) throw new Error('This example is not available in the browser playground.');
    const example = demo ? `demos/${demo}` : 'Example';
    const folder = URI.file('/' + example);
    const provider = new RegisteredFileSystemProvider(false);
    for (const name of await json(`examples/${example}/files.json`)) {
        const response = await fetch(new URL(`examples/${example}/${name}`, base));
        if (!response.ok) throw new Error(`Could not load ${name}.`);
        const original = await response.text();
        const key = `xui.playground.v1:${base.pathname}:${example}:${name}`;
        let saved;
        try { saved = localStorage.getItem(key); } catch { /* Storage can be disabled. */ }
        const file = new RegisteredMemoryFile(URI.joinPath(folder, name), saved ?? original);
        file.onDidChange(async () => {
            try { localStorage.setItem(key, new TextDecoder().decode(await file.read())); }
            catch { /* The editor remains usable when browser storage is full. */ }
        });
        provider.registerFile(file);
    }
    registerFileSystemOverlay(1, provider);
    // The upstream in-memory search provider ignores includePattern. Supply a
    // bounded file search that honors the VS Code API's include/exclude globs.
    registerServiceInitializeParticipant(async accessor => {
        accessor.get(ISearchService).registerSearchResultProvider('file', SearchProviderType.file, {
            async fileSearch(query, token) {
                const results = [];
                async function visit(directory, scope) {
                    for (const [name, type] of await provider.readdir(directory)) {
                        if (token?.isCancellationRequested) return;
                        const resource = URI.joinPath(directory, name);
                        if (type === 2) { await visit(resource, scope); continue; }
                        const relative = resource.path.slice(scope.folder.path.length + 1);
                        if (query.includePattern && !match(query.includePattern, relative)) continue;
                        if (scope.includePattern && !match(scope.includePattern, relative)) continue;
                        if (query.excludePattern && match(query.excludePattern, relative)) continue;
                        if (scope.excludePattern?.some(item => match(item.pattern, relative))) continue;
                        if (query.filePattern && !relative.toLowerCase().includes(query.filePattern.toLowerCase())) continue;
                        results.push({ resource });
                    }
                }
                for (const scope of query.folderQueries ?? []) {
                    if (scope.folder.path === folder.path || scope.folder.path.startsWith(folder.path + '/')) await visit(scope.folder, scope);
                }
                return { results: results.slice(0, query.maxResults ?? results.length), limitHit: results.length > (query.maxResults ?? Infinity), messages: [] };
            },
            async clearCache() {}
        });
    });
    const manifest = await json('extensions/xui-player/package.json');
    // Let our own extension use same-site files directly. Safari cannot reliably
    // intercept VS Code's synthetic cross-origin resource URLs in module imports.
    // This is host-supplied manifest metadata, never a workspace setting.
    manifest.xuiPlayerAssetBase = new URL('extensions/xui-player/', base).href;
    const extension = registerExtension(manifest, ExtensionHostKind.LocalWebWorker);
    for (const file of await json('extension-files.json'))
        extension.registerFileUrl(file, new URL('extensions/xui-player/' + file, base).href);
    const pinned = ['workbench.view.extension.xui', 'workbench.view.explorer', 'workbench.view.search']
        .map((id, order) => ({ id, order, visible: true, pinned: true }));
    await initialize({
        ...getWorkbench(), ...getExtensions({ enableWorkerExtensionHost: true }),
        ...getConfiguration(), ...getSearch(), ...getTextmate(), ...getTheme(), ...getLanguages(),
        ...getModel(), ...getNotifications(), ...getDialogs(), ...getExplorer(), ...getOutput(), ...getPreferences(),
        ...getStorage({ fallbackOverride: { 'workbench.activity.pinnedViewlets2': JSON.stringify(pinned) } })
    }, document.getElementById('workbench'), {
        workspaceProvider: { workspace: { folderUri: folder }, trusted: true, async open() { return false; } },
        defaultLayout: { views: [{ id: 'xui.projects' }] },
        configurationDefaults: {
            'xui.player.playground': true, 'workbench.startupEditor': 'none',
            'workbench.colorTheme': 'Light Modern', 'window.title': 'Xui Playground${separator}${activeEditorShort}',
            'telemetry.telemetryLevel': 'off'
        },
        productConfiguration: { nameShort: 'Xui Playground', nameLong: 'Xui Playground', applicationName: 'xui-playground',
            licenseUrl: new URL('THIRD-PARTY-NOTICES.txt', base).href },
        enableWorkspaceTrust: false
    });
    document.getElementById('loading').hidden = true;
} catch (error) {
    console.error(error);
    document.getElementById('loading').textContent = `Could not open Xui Playground: ${error.message}`;
}
