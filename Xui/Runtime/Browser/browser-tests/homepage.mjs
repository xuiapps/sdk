import assert from 'node:assert/strict';
import { readFile, mkdir } from 'node:fs/promises';
import { createServer } from 'node:http';
import { resolve, sep, extname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

// Accept the complete published site or a local preview URL.
const input = process.argv[2] ?? 'http://127.0.0.1:5086';
let server, base = input;
if (!/^https?:/.test(input)) {
    const root = resolve(input);
    const types = { '.html':'text/html', '.css':'text/css', '.js':'text/javascript', '.wasm':'application/wasm', '.json':'application/json', '.ttf':'font/ttf', '.svg':'image/svg+xml', '.png':'image/png' };
    server = createServer(async (request, response) => {
        try {
            const path = decodeURIComponent(new URL(request.url, 'http://localhost').pathname);
            const file = resolve(root, `.${path}${path.endsWith('/') ? 'index.html' : ''}`);
            assert.ok(file.startsWith(root + sep));
            response.setHeader('Content-Type', types[extname(file)] ?? 'application/octet-stream');
            response.end(await readFile(file));
        } catch { response.writeHead(404); response.end('Not found'); }
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    base = `http://127.0.0.1:${server.address().port}`;
}
const browser = await chromium.launch({ args: ['--enable-unsafe-swiftshader'] });
const artifacts = new URL('./artifacts/', import.meta.url);
await mkdir(artifacts, { recursive: true });
const page = await browser.newPage({ viewport: { width: 1440, height: 1100 }, deviceScaleFactor: 1 });
const errors = [], requests = [];
page.on('pageerror', error => errors.push(error.message));
page.on('request', request => requests.push(request.url()));
await page.addInitScript(() => {
    globalThis.galleryText = []; globalThis.galleryFrames = 0;
    const proto = CanvasRenderingContext2D.prototype, reset = proto.reset, fillText = proto.fillText;
    proto.reset = function (...args) {
        if (this.canvas.id === 'xui-canvas') { galleryText = []; galleryFrames++; }
        return reset.apply(this, args);
    };
    proto.fillText = function (text, x, y, ...args) {
        if (this.canvas.id === 'xui-canvas') {
            const m = this.measureText(text), t = this.getTransform();
            const point = t.transformPoint({ x: x + (m.actualBoundingBoxRight - m.actualBoundingBoxLeft) / 2, y: y + (m.actualBoundingBoxDescent - m.actualBoundingBoxAscent) / 2 });
            galleryText.push({ text, x: point.x / devicePixelRatio, y: point.y / devicePixelRatio });
        }
        return fillText.call(this, text, x, y, ...args);
    };
});
async function demoReady() {
    await page.locator('#demo-launch').waitFor({ state: 'hidden', timeout: 60000 });
    const frame = page.frames().find(frame => frame.url().includes('/wasm/'));
    assert.ok(frame, 'The live demo iframe exists');
    await frame.waitForFunction(() => galleryFrames > 0);
    return frame;
}
async function clickText(frame, text) {
    await frame.waitForFunction(text => galleryText.some(item => item.text === text), text);
    const point = await frame.evaluate(text => galleryText.find(item => item.text === text), text);
    await frame.locator('#xui-canvas').click({ position: { x: point.x, y: point.y } });
}
try {
    await page.goto(base);
    await page.locator('#demo-poster').evaluate(async image => { await image.decode(); });
    assert.equal(await page.locator('iframe').count(), 0, 'No runtime is loaded before the visitor starts the demo');
    assert.ok(!requests.some(url => url.includes('/_framework/')), 'Initial homepage must not download WebAssembly');
    await page.screenshot({ path: fileURLToPath(new URL('homepage-desktop.png', artifacts)), fullPage: true });
    await page.getByRole('button', { name: 'Start desktop demo' }).click();
    let frame = await demoReady();
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Built with Xui'));
    assert.equal(await frame.evaluate(() => galleryText.some(item => item.text === 'Mobile Emulator')), false,
        'The web desktop gallery omits the nested mobile emulator showcase');
    if (process.env.XUI_EXPECT_AOT) assert.match(await frame.locator('#runtime-mode').textContent(), /AOT/i);
    assert.equal(await frame.locator('.host-header').isVisible(), false, 'Embedded demo hides the standalone host controls');
    await clickText(frame, 'Canvas');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Primitive Shapes'));
    await page.locator('#demo-stage').screenshot({ path: fileURLToPath(new URL('homepage-live-desktop.png', artifacts)) });
    await clickText(frame, 'Text Input');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Name:'));
    const name = await frame.evaluate(() => galleryText.find(item => item.text === 'Name:'));
    await frame.locator('#xui-canvas').click({ position: { x: name.x + 70, y: name.y + 24 } });
    await page.keyboard.type('Hello from the web');
    await frame.waitForFunction(() => galleryText.some(item => item.text.includes('Hello from the web')));

    await page.getByRole('button', { name: 'Phone', exact: true }).click();
    frame = await demoReady();
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Xui SDK Examples'));
    assert.equal(await page.locator('iframe').count(), 1, 'Device switching keeps only one runtime alive');
    await clickText(frame, 'Canvas Drawing');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Fill Rect'));
    // Let the mobile navigation transition settle before the review screenshot.
    await page.waitForTimeout(600);
    await page.locator('#demo-stage').screenshot({ path: fileURLToPath(new URL('homepage-live-phone.png', artifacts)) });
    await page.locator('.site-footer').scrollIntoViewIfNeeded();
    // Let the intersection message arrive, then verify drawing remains paused.
    await page.waitForTimeout(250);
    const paused = await frame.evaluate(() => galleryFrames);
    await page.waitForTimeout(350);
    assert.equal(await frame.evaluate(() => galleryFrames), paused);
    await page.locator('#demo-stage').scrollIntoViewIfNeeded();
    await frame.waitForFunction(paused => galleryFrames > paused, paused);

    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(base);
    assert.equal(await page.getByRole('button', { name: 'Phone', exact: true }).getAttribute('aria-pressed'), 'true');
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Mobile homepage must not overflow horizontally');
    await page.screenshot({ path: fileURLToPath(new URL('homepage-phone.png', artifacts)), fullPage: true });
    await page.getByRole('button', { name: 'Start phone demo' }).click();
    frame = await demoReady();
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Xui SDK Examples'));
    await page.getByRole('button', { name: 'Desktop', exact: true }).click();
    frame = await demoReady();
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Built with Xui'));
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Desktop preview must fit a narrow page');
    await page.locator('#demo-stage').screenshot({ path: fileURLToPath(new URL('homepage-narrow-desktop.png', artifacts)) });
    assert.deepEqual(errors, []);

    // A failed runtime download offers an in-place retry, without a dead iframe.
    await page.route('**/_framework/dotnet.js', route => route.abort());
    await page.goto(base);
    await page.getByRole('button', { name: 'Start phone demo' }).click();
    await page.getByRole('button', { name: 'Try again', exact: true }).waitFor({ timeout: 20000 });
    await page.unroute('**/_framework/dotnet.js');
    await page.getByRole('button', { name: 'Try again', exact: true }).click();
    await demoReady();
    console.log('PASS: lazy startup, desktop navigation and typing, phone navigation, device switching, pause, responsive layouts, download failure and retry.');
} catch (error) {
    await page.screenshot({ path: fileURLToPath(new URL('homepage-failure.png', artifacts)), fullPage: true });
    console.error('Browser errors:', errors);
    throw error;
} finally {
    await browser.close();
    if (server) await new Promise(resolve => server.close(resolve));
}
