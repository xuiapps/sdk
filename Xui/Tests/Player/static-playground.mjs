import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { createRequire } from 'node:module';
import { mkdir, readFile, stat } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const output = path.resolve(process.argv[2] ?? path.join(root, 'artifacts/playground'));
const { chromium, webkit } = createRequire(path.join(root, 'Xui/Utils/Player/VSCode/package.json'))('playwright');
const browserName = process.env.XUI_PLAYER_BROWSER ?? 'chromium';
assert.ok(['chromium', 'webkit'].includes(browserName));
const types = { '.js': 'text/javascript', '.html': 'text/html', '.css': 'text/css', '.json': 'application/json',
    '.wasm': 'application/wasm', '.svg': 'image/svg+xml', '.ttf': 'font/ttf' };
// Deliberately ordinary static serving: no build endpoint, resource proxy,
// extension host server, cross-origin isolation, or custom response headers.
const server = createServer(async (request, response) => {
    try {
        const url = new URL(request.url, 'http://localhost');
        if (url.pathname === '/favicon.ico') { response.writeHead(204).end(); return; }
        const prefix = ['/sdk/playground/', '/playground/'].find(value => url.pathname.startsWith(value));
        if (!prefix) { response.writeHead(404).end(); return; }
        let file = path.resolve(output, decodeURIComponent(url.pathname.slice(prefix.length)));
        if (file !== output && !file.startsWith(output + path.sep)) { response.writeHead(403).end(); return; }
        if ((await stat(file)).isDirectory()) file = path.join(file, 'index.html');
        const bytes = await readFile(file);
        response.writeHead(200, { 'Content-Type': types[path.extname(file)] ?? 'application/octet-stream' }).end(bytes);
    } catch { response.writeHead(404).end(); }
});
await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
const origin = `http://127.0.0.1:${server.address().port}`;
const browser = browserName === 'webkit' ? await webkit.launch({ headless: true }) : await chromium.launch({ channel: 'chromium', headless: true, ignoreDefaultArgs: [
    '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'
] });
const artifacts = path.join(root, 'artifacts/player-tests');
await mkdir(artifacts, { recursive: true });
async function newPage() {
    const page = await browser.newPage({ viewport: { width: 1600, height: 1000 } });
    if (browserName === 'webkit') {
        // Windows WebKit has no OffscreenCanvas. Exercise that capability set
        // on every host, including macOS where the API would otherwise exist.
        await page.context().addInitScript(() => {
            Object.defineProperty(globalThis, 'OffscreenCanvas', { value: undefined, configurable: true });
        });
    }
    return page;
}
async function preview(page, source = 'Example1.cs') {
    await page.locator('.tab').filter({ hasText: source }).first().waitFor({ timeout: 60000 });
    const isWebview = frame => /\/fake[^/]*\.html/.test(frame.url());
    const view = page.frames().find(isWebview) ?? await page.waitForEvent('framenavigated', { predicate: isWebview, timeout: 60000 });
    await view.waitForFunction(() => ['running', 'error', 'compile-error'].includes(document.getElementById('status')?.textContent), null, { timeout: 90000 });
    assert.equal(await view.locator('#status').textContent(), 'running', await view.locator('#errors').textContent());
    assert.equal(await page.locator('.pane-body .monaco-list-row').filter({ hasText: 'xui.player.json' }).count(), 1,
        'The player sidebar must discover only its configuration, not every workspace file');
    assert.ok(!(await page.locator('body').innerText()).includes('Invalid player'));
    return view;
}
async function command(page, label) {
    // Use the explicit Save command instead of the browser's save shortcut.
    await page.keyboard.press('F1');
    const input = page.locator('.quick-input-widget input');
    await input.waitFor({ state: 'visible' });
    await input.fill('>' + label);
    const item = page.locator('.quick-input-list a').filter({ hasText: new RegExp('^' + label + '$') });
    await item.waitFor({ state: 'visible' });
    const targetIndex = await item.evaluate(element => Number(element.closest('.monaco-list-row').dataset.index));
    const selectedIndex = await page.locator('.quick-input-list .monaco-list-row.focused').evaluate(element => Number(element.dataset.index));
    for (let step = 0; step < Math.abs(targetIndex - selectedIndex); step++)
        await page.keyboard.press(targetIndex > selectedIndex ? 'ArrowDown' : 'ArrowUp');
    assert.equal(await page.locator('.quick-input-list .monaco-list-row.focused a.label-name').textContent(), label);
    await page.keyboard.press('Enter');
    await input.waitFor({ state: 'hidden' });
}
try {
    for (const prefix of ['/playground/', '/sdk/playground/']) {
        const page = await newPage();
        const networkErrors = [];
        const pageErrors = [];
        page.on('pageerror', error => pageErrors.push(error.stack ?? error.message));
        page.on('response', response => { if (response.status() >= 400) networkErrors.push(`${response.status()} ${response.url()}`); });
        // Block public HTTP hosts: runtime/editor assets must all be bundled.
        await page.context().route('**/*', route => {
            const url = new URL(route.request().url());
            if (['http:', 'https:'].includes(url.protocol) && url.origin !== origin) {
                networkErrors.push('External request: ' + url.href);
                return route.abort();
            }
            return route.continue();
        });
        try {
            await page.goto(origin + prefix + '?demo=canvas/fundamentals/example1');
            let view = await preview(page);
            let tree;
            for (const frame of view.childFrames())
                if (await frame.evaluate(() => typeof globalThis.getDotnetRuntime === 'function')) {
                    if (browserName === 'webkit') assert.equal(await frame.evaluate(() => typeof OffscreenCanvas), 'undefined');
                    tree = await frame.evaluate(async () => JSON.parse((await getDotnetRuntime(0).getAssemblyExports('Xui.Player.Host')).Xui.Player.Host.PlayerBridge.Inspect()));
                }
            const flatten = node => [node, ...(node.children ?? []).flatMap(flatten)];
            assert.ok(tree && flatten(tree).some(node => node.type === 'Xui.Apps.DemoApp.Docs.Canvas.Fundamentals.Example1'));
            const config = JSON.parse(await readFile(path.join(output, 'examples/demos/canvas/fundamentals/example1/xui.player.json'), 'utf8'));
            const source = path.join(output, 'examples/demos/canvas/fundamentals/example1', config.sources[0]);
            const original = await readFile(source, 'utf8');
            const edited = original.replace('Hello, Canvas!', 'Hello from Pages!');
            await view.evaluate(() => {
                globalThis.states = [];
                new MutationObserver(() => states.push(document.getElementById('status').textContent))
                    .observe(document.getElementById('status'), { childList: true });
            });
            // Focus the editor's accessible input without scrolling its virtual
            // line layer (which extends outside the visible viewport).
            await page.locator('.monaco-editor [role="textbox"]').first().focus();
            // Code OSS chooses keybindings from the browser's user agent.
            // Windows WebKit reports Macintosh, whereas ControlOrMeta uses
            // the Playwright host OS and sends the wrong modifier in CI.
            const modifier = await page.evaluate(() => navigator.userAgent.includes('Macintosh') ? 'Meta' : 'Control');
            await page.keyboard.press(modifier + '+f');
            const findInput = page.locator('.find-widget textarea[aria-label="Find"]');
            await findInput.waitFor({ state: 'visible' });
            await findInput.fill('Hello, Canvas!');
            await page.waitForFunction(() => document.querySelector('.find-widget .matchesCount')?.textContent === '1 of 1');
            await page.keyboard.press('Escape');
            assert.ok(await page.locator('.monaco-editor [role="textbox"]').first().evaluate(element => element === document.activeElement),
                'Closing Find must return focus to the source editor before replacing the selected match');
            await page.keyboard.insertText('Hello from Pages!');
            await command(page, 'File: Save');
            await view.waitForFunction(() => states.includes('compiling') && ['running', 'error', 'compile-error'].includes(states.at(-1)), null, { timeout: 30000 });
            assert.equal(await view.locator('#status').textContent(), 'running', await view.locator('#errors').textContent());
            const key = `xui.playground.v1:${prefix}:demos/canvas/fundamentals/example1:${config.sources[0]}`;
            assert.equal(await page.evaluate(key => localStorage.getItem(key), key), edited);
            await page.reload();
            view = await preview(page);
            // Monaco renders only visible lines; the saved text may be
            // outside the restored viewport. Inspect the persisted file as well.
            assert.equal(await page.evaluate(key => localStorage.getItem(key), key), edited);
            assert.equal(await readFile(source, 'utf8'), original);
            assert.deepEqual(networkErrors, []);
            assert.deepEqual(pageErrors, []);
            await page.screenshot({ path: path.join(artifacts, browserName + (prefix.includes('sdk') ? '-static-project-pages.png' : '-static-playground.png')) });
            await page.goto(origin + prefix + '?demo=../../Example');
            await page.getByText('This example is not available in the browser playground.', { exact: false }).waitFor();
        } catch (error) {
            for (const frame of page.frames())
                if (/\/fake[^/]*\.html/.test(frame.url())) console.error('Preview state', await frame.evaluate(() => ({
                    status: document.getElementById('status')?.textContent,
                    error: document.getElementById('errors')?.textContent, states: globalThis.states
                })));
            console.error('Saved edit', await page.evaluate(() => Object.entries(localStorage).filter(([key]) => key.startsWith('xui.playground.')).map(([key, text]) => [key, text.includes('Hello from Pages!')])));
            console.error('Page:', (await page.locator('body').innerText()).slice(0, 4000));
            console.error({ pageErrors, networkErrors });
            await page.screenshot({ path: path.join(artifacts, browserName + '-static-playground-failure.png') });
            throw error;
        } finally { await page.close(); }
    }
    const counter = await newPage();
    await counter.goto(origin + '/playground/');
    await preview(counter, 'Counter.cs');
    await counter.screenshot({ path: path.join(artifacts, 'static-counter.png') });
    await counter.close();
    console.log(`PASS (${browserName}): static Pages playground, project subpath, source selection, preview, save reload, browser persistence, local assets, invalid IDs`);
} finally {
    await browser.close();
    await new Promise(resolve => server.close(resolve));
}
