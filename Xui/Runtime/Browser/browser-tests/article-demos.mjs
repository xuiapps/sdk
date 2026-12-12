import assert from 'node:assert/strict';
import { expect } from 'playwright/test';
import { fileURLToPath } from 'node:url';

// Called by the published-site docs test, against the actual WASM bundle.
export async function testArticleDemos(browser, base, artifacts, articleDemos = []) {
    const context = await browser.newContext({ viewport: { width: 2400, height: 1100 } });
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    try {
        await page.goto(`${base}/docs/canvas/fundamentals/`);
        const demo = page.locator('.docs-demo');
        const stage = demo.locator('.docs-demo-stage');
        const start = demo.locator('.docs-demo-start');
        const close = demo.locator('.docs-demo-close');
        const pill = demo.locator('.docs-demo-pill');
        await expect(start).toBeVisible();
        assert.equal(await demo.locator('iframe').count(), 0, 'WASM is opt-in');
        assert.equal(await page.locator('.docs-demo-layout > pre code .cs-keyword').count() > 0, true, 'Extracted code uses Roslyn highlighting');
        assert.ok(await stage.locator('img').evaluate(image => image.complete && image.naturalWidth > 0), 'SVG loads');
        const source = await page.request.get(`${base}/docs/canvas/fundamentals/index.md`);
        assert.match(await source.text(), /public sealed class Example1/);
        assert.ok(!(await source.text()).includes('Example1.cs#CanvasFundamentals'), 'Published Markdown expands the source link');
        for (const link of await page.locator('article a').evaluateAll(links => links.map(a => a.href))) {
            if (new URL(link).origin === new URL(base).origin)
                assert.equal((await page.request.get(link)).status(), 200, link);
        }
        const previewBox = await stage.boundingBox();
        const codeBox = await page.locator('.docs-demo-layout > pre').boundingBox();
        assert.ok(previewBox.x > codeBox.x + codeBox.width, 'Code and preview sit side by side');
        assert.equal((await page.locator('.docs-sidebar').boundingBox()).x, 40, 'Docs menu uses the left gutter');
        assert.ok((await page.locator('.docs-main').boundingBox()).width > 1500, 'Docs use the available width');

        const articleBox = await page.locator('.docs-article > p').nth(1).boundingBox();
        assert.ok(Math.abs(codeBox.width - articleBox.width) < 1, 'Wide code uses the full text column');
        assert.ok(previewBox.x >= articleBox.x + articleBox.width, 'Wide demo occupies the whitespace to the right of the text');
        for (const width of [2400, 2100, 2000, 1920, 1600, 1440, 1428, 1427, 1280, 1000, 700, 375]) {
            await page.setViewportSize({ width, height: 1100 });
            const code = await page.locator('.docs-demo-layout > pre').boundingBox();
            const preview = await stage.boundingBox();
            const available = (await page.locator('.docs-main').boundingBox()).width;
            const main = await page.locator('.docs-main').boundingBox();
            const column = await page.locator('.docs-article').boundingBox();
            const text = await page.locator('.docs-article > p').nth(1).boundingBox();
            assert.ok(text.width <= 640, `Text width is limited at ${width}px`);
            assert.ok(column.width <= 790, `Main column is limited at ${width}px`);
            assert.ok(Math.abs(column.x - Math.max(main.x, (width - column.width) / 2)) < 1, `790px column is centered at ${width}px`);
            assert.equal(text.x, column.x, `640px text is left aligned inside the main column at ${width}px`);
            assert.ok(Math.abs(code.width - text.width) < 1, `Code matches the reading column at ${width}px`);
            if (available < 1060) assert.ok(preview.y >= code.y + code.height, `Demo stacks below code at ${width}px`);
            else assert.ok(preview.x > code.x + code.width, `Demo stays beside code at ${width}px`);
            assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), `No horizontal overflow at ${width}px`);
        }
        await page.setViewportSize({ width: 1280, height: 1100 });
        await page.screenshot({ path: fileURLToPath(new URL('canvas-article-stacked.png', artifacts)), fullPage: true });
        await page.setViewportSize({ width: 2400, height: 1100 });
        await page.screenshot({ path: fileURLToPath(new URL('canvas-article-desktop.png', artifacts)), fullPage: true });
        await stage.scrollIntoViewIfNeeded();
        await page.mouse.move(0, 0);
        await expect(start).toHaveCSS('opacity', '0');
        await stage.hover();
        await expect(start).toHaveCSS('opacity', '1');
        await expect(start).toHaveCSS('cursor', 'pointer');
        const bounds = await stage.boundingBox();
        const initialPill = await pill.boundingBox();
        assert.ok(Math.abs(initialPill.x + initialPill.width / 2 - bounds.x - bounds.width / 2) < 1);
        assert.ok(Math.abs(initialPill.y + initialPill.height / 2 - bounds.y - bounds.height / 2) < 1);
        await stage.screenshot({ path: fileURLToPath(new URL('canvas-article-hover.png', artifacts)) });
        // Hold the first launch in loading state to inspect the overlay and cancellation.
        await page.route('**/wasm/**', route => route.fulfill({ contentType: 'text/html', body: '<!doctype html><title>Loading</title>' }));
        await stage.click({ position: { x: 24, y: 24 } });
        assert.deepEqual(await pill.boundingBox(), initialPill, 'Progress pill stays centered without resizing');
        await expect(start).toHaveCSS('opacity', '1');
        await page.evaluate(() => window.dispatchEvent(new MessageEvent('message', {
            origin: location.origin, source: document.querySelector('.docs-demo iframe').contentWindow,
            data: { type: 'xui-demo-progress', percentage: 55 }
        })));
        assert.ok(await pill.evaluate(pill => getComputedStyle(pill).backgroundImage.includes('55%')), 'Progress fills the centered pill');
        await stage.screenshot({ path: fileURLToPath(new URL('canvas-article-loading.png', artifacts)) });
        // A message from the outer window cannot impersonate the demo.
        await page.evaluate(() => window.postMessage({ type: 'xui-demo-ready' }, location.origin));
        await expect(demo).not.toHaveClass(/is-live/);
        await close.click();
        assert.equal(await demo.locator('iframe').count(), 0, 'Closing during startup cancels the instance');
        await page.unroute('**/wasm/**');
        await start.click();
        await expect(demo).toHaveClass(/is-live/, { timeout: 90000 });
        await expect(start).toHaveCSS('opacity', '0');
        await expect(start).toHaveCSS('visibility', 'hidden');
        const canvas = demo.frameLocator('iframe').locator('#xui-canvas');
        await expect(canvas).toBeVisible();
        assert.equal(await demo.frameLocator('iframe').locator('#loading').count(), 0);
        const before = await canvas.evaluate(canvas => canvas.toDataURL());
        await canvas.click({ position: { x: 180, y: 250 } });
        await expect.poll(() => canvas.evaluate(canvas => canvas.toDataURL())).not.toBe(before);
        await page.screenshot({ path: fileURLToPath(new URL('canvas-article-live.png', artifacts)), fullPage: true });
        await close.click();
        await expect(start).toBeEnabled();
        assert.equal(await demo.locator('iframe').count(), 0);
        assert.deepEqual(errors, []);
    } finally { await context.close(); }

    const mobileContext = await browser.newContext({ viewport: { width: 375, height: 812 }, hasTouch: true, isMobile: true });
    try {
        const page = await mobileContext.newPage();
        await page.goto(`${base}/docs/canvas/fundamentals/`);
        const demo = page.locator('.docs-demo');
        const start = demo.locator('.docs-demo-start');
        await expect(start).toHaveCSS('opacity', '1');
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Article fits mobile');
        await start.tap();
        await expect(demo).toHaveClass(/is-live/, { timeout: 90000 });
        await expect(start).toHaveCSS('visibility', 'hidden');
        const canvas = demo.frameLocator('iframe').locator('#xui-canvas');
        const before = await canvas.evaluate(canvas => canvas.toDataURL());
        await canvas.tap({ position: { x: 150, y: 220 } });
        await expect.poll(() => canvas.evaluate(canvas => canvas.toDataURL())).not.toBe(before);
        await demo.locator('.docs-demo-close').tap();
        await expect(start).toHaveCSS('opacity', '1');
        await expect(demo.locator('img')).toHaveCSS('opacity', '1');
        await page.screenshot({ path: fileURLToPath(new URL('canvas-article-mobile.png', artifacts)), fullPage: true });
    } finally { await mobileContext.close(); }

    await testPublishedDemos(browser, articleDemos, artifacts);

    const failureContext = await browser.newContext();
    try {
        const page = await failureContext.newPage();
        await page.route('**/wasm/**', route => route.fulfill({ contentType: 'text/html', body:
            "<script>parent.postMessage({type:'xui-demo-error'},location.origin)</script>" }));
        await page.goto(`${base}/docs/canvas/fundamentals/`);
        await page.locator('.docs-demo-start').click();
        await expect(page.locator('.docs-demo-status')).toContainText('Could not start');
        await expect(page.locator('.docs-demo-start')).toBeEnabled();
        assert.equal(await page.locator('.docs-demo iframe').count(), 0);
    } finally { await failureContext.close(); }
}


// Exercise each unique app entry point, even when several articles reuse its snippet.
// Capture rendered text coordinates for interaction so tests follow actual layout.
async function testPublishedDemos(browser, articleDemos, artifacts) {
    const context = await browser.newContext({ viewport: { width: 1440, height: 1100 } });
    await context.addInitScript(() => {
        globalThis.docsDrawnText = [];
        const prototype = CanvasRenderingContext2D.prototype;
        const reset = prototype.reset, fillText = prototype.fillText;
        prototype.reset = function (...args) {
            if (this.canvas.id === 'xui-canvas') globalThis.docsDrawnText = [];
            return reset.apply(this, args);
        };
        prototype.fillText = function (text, x, y, ...args) {
            if (this.canvas.id === 'xui-canvas') {
                const metrics = this.measureText(text);
                const point = this.getTransform().transformPoint({
                    x: x + (metrics.actualBoundingBoxRight - metrics.actualBoundingBoxLeft) / 2,
                    y: y + (metrics.actualBoundingBoxDescent - metrics.actualBoundingBoxAscent) / 2
                });
                docsDrawnText.push({ text, x: point.x / devicePixelRatio, y: point.y / devicePixelRatio });
            }
            return fillText.call(this, text, x, y, ...args);
        };
    });
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    const failures = [];
    try {
        for (const entry of articleDemos) {
            // Canvas fundamentals already has desktop and touch launch/interaction/close coverage above.
            if (entry.id === 'canvas/fundamentals/example1') continue;
            errors.length = 0;
            try {
                console.log(`DEMO START ${entry.id}`);
                await page.goto(entry.articleUrl);
                const figure = page.locator('.docs-demo').nth(entry.index);
                const start = figure.locator('.docs-demo-start');
                const stage = figure.locator('.docs-demo-stage');
                assert.equal(await figure.locator('iframe').count(), 0, `Opt-in instance: ${entry.id}`);
                await start.click();
                await expect.poll(async () => {
                    if ((await figure.getAttribute('class')).includes('is-live')) return 'live';
                    if ((await figure.locator('.docs-demo-status').innerText()).includes('Could not start')) return 'failed';
                    return 'loading';
                }, { timeout: 90000, message: `Demo finishes startup: ${entry.id}` }).not.toBe('loading');
                assert.ok((await figure.getAttribute('class')).includes('is-live'), `Demo failed to start: ${entry.id}; ${await figure.locator('.docs-demo-status').innerText()}`);
                await expect(start).toHaveCSS('visibility', 'hidden');
                const handle = await figure.locator('iframe').elementHandle();
                const frame = await handle.contentFrame();
                assert.equal(new URL(frame.url()).searchParams.get('demo'), entry.id, 'Iframe opens the documented demo');
                const canvas = frame.locator('#xui-canvas');
                await expect(canvas).toBeVisible();
                await canvas.scrollIntoViewIfNeeded();
                assert.ok(await canvas.evaluate(canvas => canvas.width > 0 && canvas.height > 0), `Canvas has a viewport: ${entry.id}`);
                assert.equal(await frame.locator('#loading').count(), 0, `First frame rendered: ${entry.id}`);
                assert.equal(await frame.locator('[role="alert"]').count(), 0, `No app failure: ${entry.id}`);
                assert.ok(await frame.evaluate(() => docsDrawnText.every(item => !item.text.includes('\0'))), `Canvas text contains no corrupted NUL characters: ${entry.id}`);
                await exerciseDemo(entry.id, page, frame, canvas);
                assert.deepEqual(errors, [], `No runtime errors: ${entry.id}`);
                await stage.screenshot({ path: fileURLToPath(new URL(`demo-${entry.id.replaceAll('/', '-')}.png`, artifacts)) });
                await figure.locator('.docs-demo-close').click();
                await expect(start).toBeEnabled();
                await expect(figure.locator('img')).toHaveCSS('opacity', '1');
                assert.equal(await figure.locator('iframe').count(), 0, `Close releases the app instance: ${entry.id}`);
                console.log(`DEMO ${entry.id}`);
            } catch (error) {
                failures.push(`${entry.id}: ${error.message}`);
                console.error(`DEMO FAIL ${entry.id}: ${error.message}`);
                await page.screenshot({ path: fileURLToPath(new URL(`demo-failed-${entry.id.replaceAll('/', '-')}.png`, artifacts)) });
            }
        }
        assert.deepEqual(failures, [], 'Every embedded demo loads, behaves correctly, and closes');
    } finally { await context.close(); }
}

async function exerciseDemo(id, page, frame, canvas) {
    const hasText = text => frame.evaluate(text => docsDrawnText.some(item => item.text === text), text);
    async function expectText(text) {
        await expect.poll(() => hasText(text), { message: `Rendered text '${text}' in ${id}` }).toBe(true);
    }
    async function stableText(text) {
        await expectText(text);
        await frame.waitForFunction(text => {
            const item = docsDrawnText.find(item => item.text === text);
            const previous = globalThis.docsClickPosition;
            const stable = item && previous?.text === text && previous.x === item.x && previous.y === item.y;
            globalThis.docsClickPosition = item ? { ...item, samples: stable ? previous.samples + 1 : 0 } : null;
            return docsClickPosition?.samples >= 5;
        }, text);
    }
    async function clickText(text) {
        await stableText(text);
        const target = await frame.evaluate(text => docsDrawnText.find(item => item.text === text), text);
        assert.ok(target, `Cannot find '${text}' while exercising ${id}`);
        await canvas.click({ position: { x: target.x, y: target.y }, delay: 50 });
    }
    switch (id) {
        case 'state/gift-box':
            await clickText('Letterbox · 4');
            await expectText('Glass match jar · Too tall for Letterbox');
            await clickText('Swap for slim matches');
            await expectText('Slim matches');
            break;
        case 'first-app/first-page':
            await clickText('Count a click');
            await expectText('You clicked 1 times.');
            await clickText('Count a click');
            await expectText('You clicked 2 times.');
            break;
        case 'navigation/pages':
            await clickText('Notebook');
            await clickText('Add a note');
            await expectText('Notes: 1');
            await clickText('‹ Back');
            await clickText('Notebook');
            await stableText('No notes yet.');
            break;
        case 'navigation/overlay':
            await clickText('Show a note');
            await expectText('Click outside to close.');
            {
                const bounds = await canvas.boundingBox();
                await canvas.click({ position: { x: bounds.width / 2, y: bounds.height * 0.9 } });
                await expect.poll(() => hasText('Click outside to close.')).toBe(false);
            }
            break;
        case 'controls/lists':
            await clickText('Pine ridge');
            await expect.poll(() => frame.evaluate(() => docsDrawnText.filter(item => item.text === 'Pine ridge').length)).toBe(2);
            break;
        case 'layout/scrolling':
            {
                await expectText('Field note 1');
                const before = await frame.evaluate(() => docsDrawnText.find(item => item.text === 'Field note 1').y);
                await canvas.hover();
                await page.mouse.wheel(0, 360);
                await expect.poll(() => frame.evaluate(before => {
                    const first = docsDrawnText.find(item => item.text === 'Field note 1');
                    return !first || first.y < before - 100;
                }, before), { message: 'Wheel scroll moves the note list' }).toBe(true);
            }
            break;
        case 'input/pointer-pad':
            await expectText('Active contacts: 0');
            await canvas.hover();
            await page.mouse.down();
            try { await expectText('Active contacts: 1'); }
            finally { await page.mouse.up(); }
            await expectText('Active contacts: 0');
            break;
        case 'input/zoom-pad':
            await expectText('Scale: 100%');
            await canvas.click();
            await expectText('Scale: 125%');
            break;
        case 'input/drag-pad':
            {
                const bounds = await canvas.boundingBox();
                await page.mouse.move(bounds.x + bounds.width / 2, bounds.y + bounds.height / 2);
                await page.mouse.down();
                await page.mouse.move(bounds.x + bounds.width * 0.85, bounds.y + bounds.height / 2, { steps: 8 });
                await page.mouse.up();
                await expect.poll(() => frame.evaluate(() => {
                    const percent = docsDrawnText.find(item => /^\d+%$/.test(item.text));
                    return !!percent && Number.parseInt(percent.text) > 70;
                }), { message: 'Dragging updates the captured slider value' }).toBe(true);
            }
            break;
        case 'text-input/keyboard-pad':
            await canvas.click();
            await page.keyboard.press('ArrowRight');
            await expectText('1');
            await page.keyboard.press('ArrowLeft');
            await expectText('0');
            await page.keyboard.press('Escape');
            await expectText('Click here or press Tab to focus');
            break;
        case 'text-input/name-form':
            await clickText('Gigi');
            // Browser currently forwards navigation keys and Shift, not command modifiers.
            await page.keyboard.press('Home');
            await page.keyboard.press('Shift+End');
            await page.keyboard.type('River');
            await expectText('Hello, River!');
            await expectText('5 UTF-16 code units');
            break;
        case 'gpu/triangle':
            await expect.poll(() => frame.evaluate(() => globalThis.xuiBrowserStats?.gpu?.draws > 0), {
                timeout: 30000, message: 'Triangle submits actual GPU draws'
            }).toBe(true);
            await expect.poll(() => canvas.evaluate(canvas => {
                const context = canvas.getContext('2d');
                const width = canvas.width, height = canvas.height;
                const data = context.getImageData(Math.floor(width / 2), Math.floor(height / 2), 1, 1).data;
                // The fallback is almost-white lavender. The triangle's interpolated
                // center has saturated purple/pink/blue color with a much darker green.
                return data[3] > 240 && data[0] > 70 && data[1] < 180 && data[2] > 120;
            }), { message: 'GPU triangle paints its colored interior, not the fallback' }).toBe(true);
            assert.equal(await hasText('GPU surface unavailable in this renderer'), false);
            break;
    }
}
