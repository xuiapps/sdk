import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { readFile, mkdir, readdir } from 'node:fs/promises';
import { createRequire } from 'node:module';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const require = createRequire(path.join(root, 'Xui/Utils/Player/VSCode/package.json'));
const { chromium } = require('playwright');
const content = path.join(root, 'Xui/Utils/Player/VSCode/media');
const types = { '.js': 'text/javascript', '.html': 'text/html', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm', '.ttf': 'font/ttf' };
const referenceRequests = [];
const server = createServer(async (req, res) => {
    try {
        const url = new URL(req.url, 'http://localhost');
        if (url.pathname === '/favicon.ico') { res.writeHead(204); res.end(); return; }
        if (url.pathname.startsWith('/references/')) referenceRequests.push(url.pathname);
        const file = path.resolve(content, '.' + decodeURIComponent(url.pathname === '/' ? '/index.html' : url.pathname));
        if (!file.startsWith(content + path.sep)) throw new Error('Invalid path');
        const bytes = await readFile(file);
        res.writeHead(200, { 'Content-Type': types[path.extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-store' });
        res.end(bytes);
    } catch { res.writeHead(404); res.end(); }
});
await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
const url = `http://127.0.0.1:${server.address().port}/`;
// Playwright normally disables Chromium's throttling. Keep production behavior:
// the old hidden-frame compiler stalled after downloading its reference bundle.
const browser = await chromium.launch({ channel: 'chromium', headless: true, ignoreDefaultArgs: [
    '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'
] });
const page = await browser.newPage({ viewport: { width: 1100, height: 850 } });
const errors = [];
page.on('pageerror', error => { errors.push(String(error)); console.error('PAGE ERROR', error); });
page.on('console', message => { if (message.type() === 'error') { errors.push(message.text()); console.error('BROWSER', message.text()); } });
try {
    await page.goto(url);
    await page.waitForFunction(() => document.getElementById('status').textContent === 'Ready');
    // Test the same public Player protocol the extension uses, including opaque sandbox frames.
    await page.evaluate(async () => {
        const { XuiPlayer } = await import('./player.js');
        window.progressEvents = [];
        window.testPlayer = new XuiPlayer(new URL('./', location.href).href, document.getElementById('preview'), state => { if (state.progress) progressEvents.push(state.progress); });
        window.testProject = await (await fetch('example.json')).json();
        window.testProject.mode = 'desktop';
    });
    const coldStart = performance.now();
    let deadline;
    const first = await Promise.race([
        page.evaluate(() => testPlayer.run(testProject)),
        new Promise((_, reject) => { deadline = setTimeout(() => reject(new Error('Cold compiler stalled with normal Chromium throttling')), 60000); })
    ]).finally(() => clearTimeout(deadline));
    console.log(`Cold browser preview: ${((performance.now() - coldStart) / 1000).toFixed(2)} s`);
    assert.equal(first.status, 'running', JSON.stringify(first));
    assert.equal(page.workers().length, 1, 'Roslyn runs in a dedicated worker');
    assert.equal(first.progress, null);
    const progress = await page.evaluate(() => progressEvents);
    for (const stage of ['assets', 'runtime', 'reference-download', 'reference-unpack', 'references', 'parsing', 'emitting', 'initializing', 'rendering'])
        assert.ok(progress.some(p => p.stage === stage), `Missing real progress stage: ${stage}`);
    assert.ok(progress.some(p => p.stage === 'reference-download' && p.total > 0 && p.completed === p.total));
    assert.equal(referenceRequests.filter(p => p.endsWith('.bin')).length, 1, 'References use one archive request');
    assert.ok(referenceRequests.every(p => !p.endsWith('.dll')), 'Do not fetch individual compiler DLLs');
    assert.ok(progress.some(p => p.stage === 'references' && p.total > 0 && p.completed === p.total));
    assert.ok(progress.filter(p => p.stage === 'emitting').every(p => p.total === 0), 'Emit must not advertise a fabricated percent');
    const flatten = tree => [tree, ...(tree.children ?? []).flatMap(flatten)];
    const button = flatten(first.tree).find(view => view.id === 'Increment');
    assert.ok(button, 'Compiled DLL must create the actual Xui button');
    assert.equal(button.text, '0');
    const clicked = await page.evaluate(point => testPlayer.request('click', point), { x: button.frame.x + button.frame.width / 2, y: button.frame.y + button.frame.height / 2 });
    assert.equal(flatten(clicked).find(view => view.id === 'Increment').text, '1');
    const png = await page.evaluate(() => testPlayer.request('screenshot'));
    assert.ok(png.startsWith('data:image/png;base64,'));
    await mkdir(path.join(root, 'artifacts/player-tests'), { recursive: true });
    await page.screenshot({ path: path.join(root, 'artifacts/player-tests/desktop.png') });
    const broken = await page.evaluate(() => testPlayer.run({ ...testProject, files: [{ path: 'Broken.cs', text: 'public class Broken { public int Value => Missing; }' }] }));
    assert.equal(broken.status, 'compile-error');
    assert.ok(broken.diagnostics.some(d => d.id === 'CS0103' && d.path === 'Broken.cs'));
    await page.evaluate(() => { progressEvents = []; });
    const restarted = await page.evaluate(() => testPlayer.run(testProject));
    assert.ok(await page.evaluate(() => progressEvents.some(p => p.stage === 'emitting')), 'Warm compiler must still report progress');
    assert.equal(restarted.status, 'running');
    assert.equal(flatten(restarted.tree).find(view => view.id === 'Increment').text, '0', 'Restart must discard previous app state');
    const phone = await page.evaluate(() => testPlayer.run({ ...testProject, mode: 'phone' }));
    assert.equal(phone.status, 'running', JSON.stringify(phone));
    await page.screenshot({ path: path.join(root, 'artifacts/player-tests/phone.png') });
    // Exercise an existing multi-file Window, not just the purpose-built example.
    const blankApp = path.join(root, 'Xui/Apps/BlankApp');
    const files = await Promise.all((await readdir(blankApp)).filter(name => name.endsWith('.cs') && !['Program.cs', 'Platform.cs'].includes(name))
        .map(async name => ({ path: name, text: await readFile(path.join(blankApp, name), 'utf8') })));
    const starter = await page.evaluate(files => testPlayer.run({ files, entryType: 'Xui.Apps.BlankApp.MainWindow', mode: 'phone' }), files);
    assert.equal(starter.status, 'running');
    assert.ok(flatten(starter.tree).some(v => v.type === 'Xui.ToolKit.UI.Navigation.NavigationShell'));
    await page.screenshot({ path: path.join(root, 'artifacts/player-tests/blank-app.png') });
    assert.deepEqual(errors, [], 'Healthy previews must not emit browser/runtime errors');
    const failure = await page.evaluate(async () => {
        try {
            await testPlayer.run({ ...testProject, files: [{ path: 'Broken.cs', text: `
                public sealed class Broken : Xui.Core.UI.View {
                    protected override void RenderCore(Xui.Core.Canvas.IContext context) => throw new System.InvalidOperationException("Render failed deliberately");
                }` }], entryType: 'Broken' });
            return 'Unexpected success';
        } catch { return testPlayer.state.error; }
    });
    assert.match(failure, /Render failed deliberately/, 'A failed first frame must reject Run, rather than report success');
    const workerStopped = page.workers()[0].waitForEvent('close');
    await page.evaluate(() => testPlayer.stop());
    await workerStopped;
    assert.equal(await page.locator('#preview iframe').count(), 0);
    const resumed = await page.evaluate(() => testPlayer.run(testProject));
    assert.equal(resumed.status, 'running');
    assert.equal(referenceRequests.filter(p => p.endsWith('.bin')).length, 1, 'Stop/restart reuses the downloaded archive');
    await page.evaluate(() => testPlayer.stop());
    // A worker startup error must reject immediately, not leave Run waiting for
    // the two-minute watchdog behind an apparently complete progress bar.
    const failingPage = await browser.newPage();
    await failingPage.route('**/compiler-worker.js', route => route.fulfill({ contentType: 'text/javascript', body: 'throw new Error("Deliberate compiler startup failure");' }));
    await failingPage.goto(url);
    let failureDeadline;
    const workerFailure = await Promise.race([
        failingPage.evaluate(async () => {
            const { XuiPlayer } = await import('./player.js');
            const player = new XuiPlayer(new URL('./', location.href).href, document.getElementById('preview'));
            try { await player.run(await (await fetch('example.json')).json()); return 'Unexpected success'; }
            catch { return player.state.error; }
            finally { player.stop(); }
        }),
        new Promise((_, reject) => { failureDeadline = setTimeout(() => reject(new Error('Worker startup failure did not reject Run')), 10000); })
    ]).finally(() => clearTimeout(failureDeadline));
    assert.match(workerFailure, /compiler|worker/i);
    await failingPage.close();
    console.log('PASS: browser compilation, DLL execution, routed input, diagnostics, fresh runs, phone emulator, BlankApp, render failures, screenshot, stop');
} finally {
    await browser.close(); await new Promise(resolve => server.close(resolve));
}
