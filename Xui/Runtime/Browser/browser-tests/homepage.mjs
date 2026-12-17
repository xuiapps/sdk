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
    const proto = CanvasRenderingContext2D.prototype, reset = proto.reset, fillText = proto.fillText, fillRect = proto.fillRect;
    proto.reset = function (...args) {
        if (this.canvas.id === 'xui-canvas') { galleryText = []; galleryFrames++; globalThis.desktopMenuWidth = null; }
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
    proto.fillRect = function (x, y, width, height) {
        if (this.canvas.id === 'xui-canvas' && this.fillStyle === '#f6f7f9' && x === 0 && y === 0 && width <= 224 && height > 200)
            globalThis.desktopMenuWidth = width;
        return fillRect.call(this, x, y, width, height);
    };
});
async function demoReady() {
    await page.locator('#demo-stage[data-state="running"]').waitFor({ timeout: 60000 });
    const frame = page.frames().find(frame => frame.url().includes('/wasm/'));
    assert.ok(frame, 'The live demo iframe exists');
    await frame.waitForFunction(() => galleryFrames > 0);
    for (const surface of [page.locator('#demo-stage'), page.locator('#demo-mount iframe'), frame.locator('#xui-canvas')]) {
        assert.equal(await surface.evaluate(el => getComputedStyle(el).userSelect), 'none',
            'Holding a demo control must not select the gallery surface');
    }
    return frame;
}
async function clickText(frame, text) {
    await frame.waitForFunction(text => galleryText.some(item => item.text === text), text);
    // The overlay keeps the page painted underneath; prefer the leftmost menu
    // label when a card or heading has the same text.
    const point = await frame.evaluate(text => galleryText.filter(item => item.text === text).sort((a, b) => a.x - b.x)[0], text);
    await clickCanvas(frame, point.x, point.y);
}
async function scrollSidebarToText(frame, text) {
    // Anchor the wheel to a visible label in the 224px expanded rail. Retained
    // frames need not repaint its background, so desktopMenuWidth can be null.
    const sidebar = await frame.evaluate(() => ({
        x: galleryText.find(item => item.x > 10 && item.x < 224 && item.y > 40 && item.y < innerHeight)?.x,
        y: innerHeight / 2
    }));
    assert.ok(sidebar.x > 0, 'The desktop sidebar has a visible label');
    const point = await canvasPoint(frame, sidebar.x, sidebar.y);
    await page.mouse.move(point.x, point.y);
    for (let step = 0; step < 30; step++) {
        if (await frame.evaluate(text => galleryText.some(item => item.text === text &&
            item.x < 224 && item.y > 10 && item.y < innerHeight - 10), text)) return;
        const before = await frame.evaluate(() => galleryFrames);
        await page.mouse.wheel(0, 300);
        await frame.waitForFunction(before => galleryFrames > before, before);
    }
    assert.fail(`Sidebar item '${text}' did not become visible after scrolling`);
}
async function clickCanvas(frame, x, y) {
    const point = await canvasPoint(frame, x, y);
    await page.mouse.click(point.x, point.y);
}
async function canvasPoint(frame, x, y) {
    const canvas = frame.locator('#xui-canvas');
    const bounds = await canvas.boundingBox();
    const width = await canvas.evaluate(element => element.clientWidth);
    const scale = bounds.width / width;
    return { x: bounds.x + x * scale, y: bounds.y + y * scale };
}
async function assertExpanded() {
    await page.locator('#demo-dialog').waitFor({ state: 'visible' });
    await page.locator('#demo-transition').waitFor({ state: 'hidden' });
    assert.equal(await page.locator('dialog:modal').count(), 1, 'Only the demo is interactive while expanded');
    assert.equal(await page.locator('.hero').isVisible(), false, 'The rest of the homepage is hidden');
    const bounds = await page.locator('#demo-dialog').boundingBox();
    assert.deepEqual(bounds, { x: 0, y: 0, ...page.viewportSize() }, 'Demo fills the viewport');
    await assertToggleCentered();
    assert.equal(await page.getByRole('button', { name: 'Close', exact: true }).isVisible(), true);
    assert.equal(await page.evaluate(() => getComputedStyle(document.documentElement).overflow), 'hidden');
    const scroll = await page.evaluate(() => scrollY);
    await page.mouse.move(5, 5);
    await page.mouse.wheel(0, 500);
    await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
    assert.equal(await page.evaluate(() => scrollY), scroll, 'The page cannot scroll behind the demo');
}
async function assertToggleCentered() {
    const toolbar = await page.locator('.demo-toolbar').boundingBox();
    const toggle = await page.locator('.device-switch').boundingBox();
    assert.ok(Math.abs(toggle.x + toggle.width / 2 - toolbar.x - toolbar.width / 2) < 1,
        'The device toggle stays centered independently of the title and Close button');
}
async function assertClosed(device) {
    await page.locator('#demo-dialog').waitFor({ state: 'hidden' });
    assert.equal(await page.locator('iframe').count(), 0, 'Closing unloads the WASM app');
    assert.equal(await page.locator('#demo-poster').isVisible(), true);
    assert.equal(await page.getByRole('button', { name: `Start ${device} demo` }).isVisible(), true);
    assert.equal(await page.getByRole('button', { name: 'Close', exact: true }).isVisible(), false);
    assert.notEqual(await page.evaluate(() => getComputedStyle(document.documentElement).overflow), 'hidden');
    assert.equal(await page.locator('main #demo').count(), 1, 'Gallery returns to the homepage');
    assert.equal(await page.locator('.hero').isVisible(), true);
}
try {
    await page.goto(base);
    await page.locator('#demo-poster').evaluate(async image => { await image.decode(); });
    assert.equal(await page.locator('iframe').count(), 0, 'No runtime is loaded before the visitor starts the demo');
    assert.ok(!requests.some(url => url.includes('/_framework/')), 'Initial homepage must not download WebAssembly');
    assert.equal(await page.getByRole('link', { name: 'Open full size' }).count(), 0);
    assert.equal(await page.getByRole('button', { name: 'Close', exact: true }).isVisible(), false);
    assert.equal(await page.getByRole('button', { name: 'Phone', exact: true }).getAttribute('aria-pressed'), 'true');
    await assertToggleCentered();
    // Static previews fade before changing the source or layout, then reveal a
    // decoded image. Resizing keeps one desktop asset fitted in its entirety.
    await page.getByRole('button', { name: 'Desktop', exact: true }).click();
    await page.waitForFunction(() => {
        const opacity = +getComputedStyle(document.getElementById('demo-stage')).opacity;
        return opacity > 0 && opacity < 1;
    });
    assert.ok((await page.locator('#demo-poster').getAttribute('src')).endsWith('demo-phone.png'));
    await page.waitForFunction(() => document.getElementById('demo-stage').dataset.device === 'desktop' &&
        !document.getElementById('launch-demo').disabled && getComputedStyle(document.getElementById('demo-stage')).opacity === '1');
    const desktopSource = await page.locator('#demo-poster').evaluate(image => image.currentSrc);
    for (const width of [700, 390, 1440]) {
        await page.setViewportSize({ width, height: 1100 });
        assert.equal(await page.locator('#demo-poster').evaluate(image => image.currentSrc), desktopSource);
        assert.equal(await page.locator('#demo-poster').evaluate(image => getComputedStyle(image).objectFit), 'contain');
    }
    // Latest selection wins even when earlier fades are still in flight.
    await page.getByRole('button', { name: 'Phone', exact: true }).click();
    await page.getByRole('button', { name: 'Desktop', exact: true }).click();
    await page.getByRole('button', { name: 'Phone', exact: true }).click();
    await page.waitForFunction(() => document.getElementById('demo-stage').dataset.device === 'phone' &&
        !document.getElementById('launch-demo').disabled && getComputedStyle(document.getElementById('demo-stage')).opacity === '1');
    await page.screenshot({ path: fileURLToPath(new URL('homepage-desktop.png', artifacts)), fullPage: true });
    await page.getByRole('button', { name: 'Start phone demo' }).scrollIntoViewIfNeeded();
    const initialScroll = await page.evaluate(() => scrollY);
    // Keep an actual startup resource pending so we can inspect genuine progress.
    let releaseDownload;
    const downloadGate = new Promise(resolve => { releaseDownload = resolve; });
    await page.route('**/_framework/Xui.Core.*.wasm', async route => {
        await downloadGate;
        await route.continue();
    });
    await page.evaluate(() => {
        globalThis.demoTimings = {};
        document.getElementById('launch-demo').addEventListener('click', () => { demoTimings.start = performance.now(); }, { once: true });
        const observer = new MutationObserver(() => {
            if (document.documentElement.classList.contains('demo-active')) {
                demoTimings.expanded = performance.now();
                observer.disconnect();
            }
        });
        observer.observe(document.documentElement, { attributes: true, attributeFilter: ['class'] });
    });
    await page.getByRole('button', { name: 'Start phone demo' }).click();
    await assertExpanded();
    assert.ok(await page.evaluate(() => demoTimings.expanded - demoTimings.start >= 280),
        'The page fades to white before the layout moves');
    await page.waitForFunction(() => {
        const value = document.getElementById('demo-progress').value;
        return value > 0 && value < 100;
    });
    assert.equal(await page.locator('#launch-demo').isDisabled(), true);
    assert.equal(await page.locator('#launch-label').textContent(), 'Starting demo…');
    const loadingWidth = (await page.locator('#launch-demo').boundingBox()).width;
    const labels = await page.evaluate(() => {
        globalThis.loadingLabels = [document.getElementById('launch-label').textContent];
        globalThis.labelObserver = new MutationObserver(() => loadingLabels.push(document.getElementById('launch-label').textContent));
        labelObserver.observe(document.getElementById('launch-label'), { childList: true, subtree: true, characterData: true });
        return loadingLabels;
    });
    assert.deepEqual(labels, ['Starting demo…']);
    assert.equal(await page.locator('#demo-mount iframe').evaluate(element => getComputedStyle(element).opacity), '0',
        'The runtime cannot flash through the loader');
    await page.locator('#demo-dialog').screenshot({ path: fileURLToPath(new URL('homepage-loading.png', artifacts)) });
    releaseDownload();
    let frame = await demoReady();
    assert.deepEqual(await page.evaluate(() => { labelObserver.disconnect(); return [...new Set(loadingLabels)]; }), ['Starting demo…'],
        'The pill label stays fixed through download completion and reveal');
    assert.equal(await page.locator('#launch-demo').evaluate(element => parseFloat(getComputedStyle(element).width)), loadingWidth,
        'The pill width does not change when loading completes');
    await page.unroute('**/_framework/Xui.Core.*.wasm');
    assert.ok(await page.evaluate(() => performance.now() - demoTimings.start >= 1700),
        'Fast startup still completes the fades and readable loader interval');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Xui SDK Examples'));
    await page.getByRole('button', { name: 'Desktop', exact: true }).click();
    frame = await demoReady();
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Built with Xui'));
    assert.equal(await frame.evaluate(() => galleryText.some(item => item.text === 'Mobile Emulator')), false,
        'The web desktop gallery omits the nested mobile emulator showcase');
    if (process.env.XUI_EXPECT_AOT) assert.match(await frame.locator('#runtime-mode').textContent(), /AOT/i);
    assert.equal(await frame.locator('.host-header').isVisible(), false, 'Embedded demo hides the standalone host controls');
    await clickText(frame, 'Canvas');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Primitive Shapes'));
    await page.locator('#demo-dialog').screenshot({ path: fileURLToPath(new URL('homepage-live-desktop.png', artifacts)) });
    await clickText(frame, 'Text Input');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Name:'));
    const name = await frame.evaluate(() => galleryText.find(item => item.text === 'Name:'));
    await frame.locator('#xui-canvas').click({ position: { x: name.x + 70, y: name.y + 24 } });
    await page.keyboard.type('Hello from the web');
    await frame.waitForFunction(() => galleryText.some(item => item.text.includes('Hello from the web')));

    await clickText(frame, 'Settings');
    await clickText(frame, 'Developer & preview');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'DOCS & DEMOS'));
    assert.equal(await frame.evaluate(() => galleryText.some(item => item.text === 'Clock')), false,
        'The separate native clock window is not offered in the browser');
    await scrollSidebarToText(frame, 'Framework Guide');
    await clickText(frame, 'Framework Guide');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Middleware'));
    await page.locator('#demo-dialog').screenshot({ path: fileURLToPath(new URL('homepage-framework-guide.png', artifacts)) });
    await scrollSidebarToText(frame, 'TESTING');
    await scrollSidebarToText(frame, 'Scroll Rows');
    await clickText(frame, 'Scroll Rows');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Item 1'));
    await page.locator('#demo-dialog').screenshot({ path: fileURLToPath(new URL('homepage-scroll-rows.png', artifacts)) });

    await page.getByRole('button', { name: 'Phone', exact: true }).click();
    frame = await demoReady();
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Xui SDK Examples'));
    assert.equal(await page.locator('iframe').count(), 1, 'Device switching keeps only one runtime alive');
    await clickText(frame, 'Canvas Drawing');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Fill Rect'));
    // Let the mobile navigation transition settle before the review screenshot.
    await page.waitForTimeout(600);
    await page.locator('#demo-dialog').screenshot({ path: fileURLToPath(new URL('homepage-live-phone.png', artifacts)) });
    await page.getByRole('button', { name: 'Close', exact: true }).click();
    await assertClosed('phone');
    assert.equal(await page.evaluate(() => scrollY), initialScroll, 'Closing restores the previous page position');
    await page.getByRole('button', { name: 'Start phone demo' }).click();
    await demoReady();
    await page.getByRole('button', { name: 'Close', exact: true }).focus();
    await page.keyboard.press('Escape');
    await assertClosed('phone');

    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(base);
    assert.equal(await page.getByRole('button', { name: 'Phone', exact: true }).getAttribute('aria-pressed'), 'true');
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Mobile homepage must not overflow horizontally');
    await page.screenshot({ path: fileURLToPath(new URL('homepage-phone.png', artifacts)), fullPage: true });
    await page.getByRole('button', { name: 'Start phone demo' }).click();
    await assertExpanded();
    frame = await demoReady();
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Xui SDK Examples'));
    await page.getByRole('button', { name: 'Desktop', exact: true }).click();
    frame = await demoReady();
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Built with Xui'));
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Desktop preview must fit a narrow page');
    assert.equal(await frame.evaluate(() => innerWidth), 600, 'Desktop wraps down to 600px before scaling');
    assert.equal(await frame.evaluate(() => galleryText.some(item => item.text === 'Overview')), false,
        'The compact rail has icons without labels');
    await page.locator('#demo-dialog').screenshot({ path: fileURLToPath(new URL('homepage-narrow-desktop.png', artifacts)) });
    const rail = await canvasPoint(frame, 28, 80);
    const homeTitle = await frame.evaluate(() => galleryText.find(item => item.text === 'Built with Xui'));
    await page.mouse.move(rail.x, rail.y); // Mouse hover opens without selecting or moving the page.
    await frame.waitForFunction(() => desktopMenuWidth > 65 && desktopMenuWidth < 223);
    assert.deepEqual(await frame.evaluate(() => galleryText.find(item => item.text === 'Built with Xui')), homeTitle);
    await frame.waitForFunction(() => desktopMenuWidth === 224);
    await page.locator('#demo-dialog').screenshot({ path: fileURLToPath(new URL('homepage-narrow-menu.png', artifacts)) });
    await clickText(frame, 'Canvas');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Primitive Shapes'));
    assert.ok(await frame.evaluate(() => galleryText.some(item => item.text === 'Overview')), 'Selection keeps the hovered fly-out open');
    const content = await canvasPoint(frame, 560, 300);
    await page.mouse.move(content.x, content.y);
    await frame.waitForFunction(() => desktopMenuWidth === 64);
    assert.ok(await frame.evaluate(() => galleryText.some(item => item.text === 'Primitive Shapes')));
    await page.mouse.move(rail.x, rail.y);
    await frame.waitForFunction(() => desktopMenuWidth === 224);
    await clickText(frame, 'Floorplan GPU');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Reception') && xuiBrowserStats.gpu.draws > 0);
    assert.equal(await frame.evaluate(() => desktopMenuWidth), 224,
        'The floorplan finishes loading while the modal menu is still open');
    await page.mouse.move(content.x, content.y);
    await frame.waitForFunction(() => desktopMenuWidth === 64);
    await page.locator('#demo-dialog').screenshot({ path: fileURLToPath(new URL('homepage-narrow-floorplan.png', artifacts)) });
    await page.mouse.move(rail.x, rail.y);
    await frame.waitForFunction(() => desktopMenuWidth === 224);
    await page.setViewportSize({ width: 700, height: 844 });
    const stageWidth = await page.locator('#demo-stage').evaluate(element => element.clientWidth);
    await frame.waitForFunction(width => innerWidth === width && galleryText.some(item => item.text === 'Overview'), stageWidth);
    assert.equal(await page.locator('iframe').evaluate(element => new DOMMatrix(getComputedStyle(element).transform).a), 1,
        'Intermediate widths wrap without scaling');
    await clickText(frame, 'Overview');
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Built with Xui'));
    await page.locator('#demo-dialog').screenshot({ path: fileURLToPath(new URL('homepage-wrapped-desktop.png', artifacts)) });
    await clickText(frame, 'Text Input'); // Wide navigation selects on the first click.
    await frame.waitForFunction(() => galleryText.some(item => item.text === 'Name:'));
    await page.setViewportSize({ width: 320, height: 640 });
    await frame.waitForFunction(() => innerWidth === 600 && !galleryText.some(item => item.text === 'Overview'));
    assert.ok(await frame.evaluate(() => galleryText.some(item => item.text === 'Name:')), 'Resizing preserves the active page');
    await assertExpanded();
    assert.ok(await page.locator('#demo-dialog').evaluate(element => element.scrollWidth <= element.clientWidth),
        'Device controls and Close fit on a small phone');
    await page.getByRole('button', { name: 'Close', exact: true }).click();
    await assertClosed('desktop');
    assert.deepEqual(errors, []);

    // A failed runtime download offers an in-place retry, without a dead iframe.
    await page.route('**/_framework/dotnet.js', route => route.abort());
    await page.goto(base);
    await page.getByRole('button', { name: 'Start phone demo' }).click();
    await page.getByRole('button', { name: 'Try again', exact: true }).waitFor({ timeout: 20000 });
    await page.getByRole('button', { name: 'Close', exact: true }).click();
    await assertClosed('phone');
    await page.getByRole('button', { name: 'Start phone demo' }).click();
    await page.getByRole('button', { name: 'Try again', exact: true }).waitFor({ timeout: 20000 });
    await page.unroute('**/_framework/dotnet.js');
    await page.getByRole('button', { name: 'Try again', exact: true }).click();
    await demoReady();
    await page.getByRole('button', { name: 'Close', exact: true }).click();
    await assertClosed('phone');
    // Closing also works during loading and returns focus to the start button.
    await page.locator('#launch-demo').click();
    await assertExpanded();
    await page.getByRole('button', { name: 'Close', exact: true }).click();
    await assertClosed('phone');
    assert.equal(await page.locator('#launch-demo').evaluate(element => element === document.activeElement), true,
        'Closing restores focus to the launcher');
    // A previous run's delayed reveal must not revive the app after Close.
    await page.waitForTimeout(1000);
    await assertClosed('phone');
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await page.locator('#launch-demo').click();
    await assertExpanded();
    assert.equal(await page.locator('#demo-transition').evaluate(element => element.getAnimations().length), 0,
        'Reduced motion skips the white fades');
    await demoReady();
    await page.getByRole('button', { name: 'Close', exact: true }).click();
    await assertClosed('phone');
    console.log('PASS: lazy startup, full-page demo, scroll locking/restoration, close/reopen/Escape, desktop typing, phone navigation, device switching, responsive layouts, download failure and retry.');
} catch (error) {
    await page.screenshot({ path: fileURLToPath(new URL('homepage-failure.png', artifacts)), fullPage: true });
    console.error('Browser errors:', errors);
    throw error;
} finally {
    await browser.close();
    if (server) await new Promise(resolve => server.close(resolve));
}
