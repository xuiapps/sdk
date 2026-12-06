import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { mkdir, readFile } from 'node:fs/promises';
import path from 'node:path';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const extension = path.join(root, 'Xui/Utils/Player/VSCode');
const { chromium } = createRequire(path.join(extension, 'package.json'))('playwright');
const server = spawn(process.execPath, ['web-dev.cjs'], {
    cwd: extension, env: { ...process.env, XUI_PLAYGROUND_PORT: '5097' }, stdio: ['ignore', 'pipe', 'pipe']
});
let serverLog = '';
server.stdout.on('data', chunk => { serverLog += chunk; });
server.stderr.on('data', chunk => { serverLog += chunk; });
const base = 'http://localhost:5097/';
let browser;
try {
    const deadline = Date.now() + 60000;
    while (true) {
        try { if ((await fetch(base)).ok) break; } catch { /* Wait for the local host. */ }
        if (Date.now() > deadline || server.exitCode !== null) throw new Error('Playground host failed to start:\n' + serverLog);
        await new Promise(resolve => setTimeout(resolve, 100));
    }
    assert.equal((await fetch(base + '?demo=missing')).status, 404);
    assert.equal((await fetch(base + '?demo=../../Example')).status, 404);
    browser = await chromium.launch({ channel: 'chromium', headless: true, ignoreDefaultArgs: [
        '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'
    ] });
    await mkdir(path.join(root, 'artifacts/player-tests'), { recursive: true });
    for (const [demo, file, entry] of [
        ['canvas/fundamentals/example1', 'Example1.cs', 'Xui.Apps.DemoApp.Docs.Canvas.Fundamentals.Example1'],
        ['text-input/name-form', 'NameForm.cs', 'Xui.Apps.DemoApp.Docs.TextInput.NameForm']
    ]) {
        const page = await browser.newPage({ viewport: { width: 1600, height: 1000 } });
        const configPath = path.join(extension, '.playground/demos', demo, 'xui.player.json');
        const config = JSON.parse(await readFile(configPath, 'utf8'));
        const originalPath = path.join(path.dirname(configPath), config.sources[0]);
        const original = await readFile(originalPath, 'utf8');
        await page.goto(base + '?demo=' + demo);
        await page.locator('.tab').filter({ hasText: file }).first().waitFor({ timeout: 60000 });
        const webview = page.frames().find(frame => frame.url().includes('fake.html')) ??
            await page.waitForEvent('framenavigated', { predicate: frame => frame.url().includes('fake.html'), timeout: 60000 });
        await webview.waitForFunction(() => ['running', 'error', 'compile-error'].includes(document.getElementById('status')?.textContent), null, { timeout: 60000 });
        assert.equal(await webview.locator('#status').textContent(), 'running', await webview.locator('#errors').textContent());
        let tree;
        for (const frame of webview.childFrames()) {
            if (await frame.evaluate(() => typeof globalThis.getDotnetRuntime === 'function')) {
                tree = await frame.evaluate(async () => JSON.parse((await getDotnetRuntime(0).getAssemblyExports('Xui.Player.Host')).Xui.Player.Host.PlayerBridge.Inspect()));
            }
        }
        const flatten = node => [node, ...(node.children ?? []).flatMap(flatten)];
        assert.ok(tree && flatten(tree).some(node => node.type === entry), `The preview must run ${entry}`);
        await webview.evaluate(() => {
            globalThis.states = [];
            new MutationObserver(() => states.push(document.getElementById('status').textContent))
                .observe(document.getElementById('status'), { childList: true });
        });
        await page.locator('.monaco-editor .view-lines').first().click();
        await page.keyboard.press('ControlOrMeta+a');
        await page.keyboard.insertText('// Edited in the browser playground\n' + original);
        await page.keyboard.press('ControlOrMeta+s');
        try {
            await webview.waitForFunction(() => states.includes('compiling') && ['running', 'error', 'compile-error'].includes(states.at(-1)), null, { timeout: 30000 });
            assert.equal(await webview.locator('#status').textContent(), 'running', await webview.locator('#errors').textContent());
        } catch (error) {
            console.error('Reload states', await webview.evaluate(() => states));
            console.error('Preview errors', await webview.locator('#errors').textContent());
            console.error('Editor', (await page.locator('body').innerText()).slice(0, 1800));
            await page.screenshot({ path: path.join(root, 'artifacts/player-tests/playground-save-failure.png') });
            throw error;
        }
        assert.equal(await readFile(originalPath, 'utf8'), original, 'Browser edits must not modify the source workspace on disk');
        await page.screenshot({ path: path.join(root, 'artifacts/player-tests', 'playground-' + file + '.png') });
        await page.close();
    }
    console.log('PASS: demo deep links open the matching source and entry, edits reload, original files remain intact, invalid IDs reject');
} finally {
    await browser?.close();
    server.kill('SIGTERM');
}
