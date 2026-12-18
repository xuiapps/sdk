import assert from 'node:assert/strict';
import { chromium } from 'playwright';

// A canvas may occupy the viewport and still contain a simulated iPhone.
async function assertFrameless(page) {
    await page.waitForFunction(() => window.xuiBrowserStats?.renderFps > 0);
    assert.equal(await page.locator('.host-header').isVisible(), false);
    const canvas = page.locator('#xui-canvas');
    assert.deepEqual(await canvas.boundingBox(), { x: 0, y: 0, ...page.viewportSize() });
    assert.equal(await canvas.evaluate(surface => surface.getContext('2d').getContextAttributes().alpha), false);
    assert.equal(await page.locator('meta[name="theme-color"]').count(), 0);
    assert.ok(await page.evaluate(() => [document.documentElement, document.body, document.querySelector('#app-surface'), document.querySelector('#xui-canvas')]
        .every(el => getComputedStyle(el).backgroundColor === 'rgba(0, 0, 0, 0)')));
    assert.equal(await page.locator('meta[name="apple-mobile-web-app-status-bar-style"]').getAttribute('content'), 'black-translucent');
    const darkPixels = await canvas.evaluate(surface => {
        const pixels = surface.getContext('2d').getImageData(surface.width / 2, 0, 1, 60).data;
        return pixels.filter((value, i) => i % 4 === 0 && value < 60 && pixels[i + 3] > 200).length;
    });
    assert.equal(darkPixels, 0, 'unexpected bezel or Dynamic Island above the Xui logo');
}

// Install into a temporary profile. Incognito contexts cannot install apps.
const url = new URL(process.argv[2] ?? 'http://127.0.0.1:5083/');
const context = await chromium.launchPersistentContext('', {
    executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH,
    viewport: { width: 390, height: 844 }
});
try {
    const page = context.pages()[0];
    const client = await context.newCDPSession(page);
    await client.send('Page.enable');
    await page.goto(url.href);
    await page.waitForFunction(async () => !!(await navigator.serviceWorker.getRegistration())?.active);
    const manifest = await client.send('Page.getAppManifest');
    assert.deepEqual(manifest.errors, []);
    assert.deepEqual((await client.send('Page.getInstallabilityErrors')).installabilityErrors, []);

    const browser = await context.browser().newBrowserCDPSession();
    const settings = JSON.parse(manifest.data);
    assert.equal(settings.display, 'fullscreen');
    assert.equal(settings.theme_color, undefined);
    assert.equal(settings.background_color, undefined);
    const manifestId = new URL(settings.id, url.origin).href;
    await browser.send('PWA.install', { manifestId, installUrlOrBundleUrl: url.href });
    const pending = context.waitForEvent('page');
    await browser.send('PWA.launch', { manifestId });
    const app = await pending;
    await app.waitForFunction(() => window.xuiBrowserStats?.renderFps > 0);
    assert.equal(new URL(app.url()).searchParams.get('device'), 'phone');
    await assertFrameless(app);
    assert.ok(await app.evaluate(() => !!navigator.serviceWorker.controller));
    // With dev.cs, remove one assembly and check that reload repairs the
    // missing entry while serving the other app files from the local pack.
    const removed = await app.evaluate(async () => {
        if (!document.querySelector('meta[name="xui-asset-pack"]')) return null;
        const cache = await caches.open('xui-assets-v1:' + document.baseURI);
        const files = await cache.keys();
        const file = files.find(item => new URL(item.url).pathname.endsWith('.wasm'));
        if (!file || !await cache.delete(file)) throw Error('Missing initial asset pack');
        return file.url;
    });
    const boot = app.waitForResponse(response =>
        new URL(response.url()).pathname.endsWith('/_framework/dotnet.js'));
    const navigation = await app.reload();
    assert.equal(navigation.fromServiceWorker(), false, "Sign-in redirects must stay browser navigations");
    assert.ok((await boot).fromServiceWorker());
    assert.equal(new URL((await boot).url()).searchParams.get('v'),
        await app.locator('meta[name="xui-build"]').getAttribute('content'));
    await app.waitForFunction(() => window.xuiBrowserStats?.renderFps > 0);
    if (removed) {
        assert.ok(await app.evaluate(async key => {
            const cache = await caches.open('xui-assets-v1:' + document.baseURI);
            return !!await cache.match(key);
        }, removed), 'Missing assembly was not restored');
    }
    // Measure Xui's rendered logo, not just the DOM canvas. Navigation must
    // move by the top inset while the drawing surface stays at the origin.
    const logoTop = () => page.locator('#xui-canvas').evaluate(canvas => {
        const pixels = canvas.getContext('2d').getImageData(canvas.width / 2, 0, 1, 200).data;
        for (let y = 0; y < 200; y++) {
            if (pixels[4 * y + 2] - pixels[4 * y + 1] > 70) return y;
        }
        return -1;
    });
    await page.addInitScript(() => Object.defineProperty(navigator, 'standalone', { value: true }));
    await page.bringToFront();
    await page.goto(new URL('?device=phone&embed=1', url).href);
    await assertFrameless(page);
    const baseline = await logoTop();
    assert.ok(baseline > 0);
    await client.send('Emulation.setSafeAreaInsetsOverride', { insets: { top: 54, bottom: 34 } });
    await page.reload();
    await assertFrameless(page);
    assert.equal(await logoTop(), baseline + 54);
    assert.equal((await page.locator('#app-surface').boundingBox()).y, 0);
    assert.equal(await page.locator('#xui-canvas').evaluate(el => getComputedStyle(el).transform), 'none');
    for (const top of [12, 0, 54]) {
        await client.send('Emulation.setSafeAreaInsetsOverride', { insets: { top, bottom: 34 } });
        await page.evaluate(() => window.dispatchEvent(new Event('resize')));
        await assertEventually(top);
    }
    async function assertEventually(top) {
        for (let i = 0; i < 50; i++) {
            if (await logoTop() === baseline + top) return;
            await page.waitForTimeout(50);
        }
        assert.equal(await logoTop(), baseline + top);
    }
    assert.equal(await page.evaluate(() => document.elementFromPoint(10, 5)?.id), 'xui-canvas');
    await page.evaluate(() => window.scrollTo(0, 100));
    assert.equal(await page.evaluate(() => window.scrollY), 0);
    // Simulate standalone WebKit reporting a layout viewport that excludes
    // the home indicator while its screen dimensions remain unchanged.
    async function resizeWindow(width, height, screenWidth, screenHeight) {
        await client.send('Emulation.setDeviceMetricsOverride', {
            width, height, screenWidth, screenHeight, deviceScaleFactor: 1, mobile: true
        });
    }
    const waitForCanvas = (width, height) => page.waitForFunction(([w, h]) => {
        const canvas = document.getElementById('xui-canvas');
        return canvas.clientWidth === w && canvas.clientHeight === h &&
            canvas.width === w && canvas.height === h;
    }, [width, height], { timeout: 5000 });
    await resizeWindow(390, 810, 390, 844);
    await waitForCanvas(390, 844);
    await page.reload();
    await assertFrameless(page);
    assert.equal(await logoTop(), baseline + 54);
    await resizeWindow(390, 510, 390, 844);
    await waitForCanvas(390, 510);
    await resizeWindow(340, 810, 390, 844);
    await waitForCanvas(340, 810);
    await resizeWindow(390, 844, 390, 844);
    await waitForCanvas(390, 844);
    assert.match(await page.locator('meta[name="viewport"]').getAttribute('content'), /viewport-fit=cover/);
    for (const name of ['mobile-web-app-capable', 'apple-mobile-web-app-capable'])
        assert.equal(await page.locator(`meta[name="${name}"]`).getAttribute('content'), 'yes');
    assert.equal(await page.locator('meta[name="theme-color"]').count(), 0);

    const build = await page.locator('meta[name="xui-build"]').getAttribute('content');
    assert.match(build, /^[a-f0-9]{32}$/);
    assert.equal(await page.locator('#reload').isVisible(), false);

    // Keep the worker independent of Blazor, even if the runtime cannot boot.
    const fault = await context.browser().newContext({ serviceWorkers: 'block' });
    try {
        // Hold one font so startup stays observable even on fast machines.
        let release;
        const gate = new Promise(resolve => { release = resolve; });
        await fault.route('**/fonts/Inter-Regular.ttf', async route => {
            await gate;
            await route.continue();
        }, { times: 1 });
        const loading = await fault.newPage();
        await loading.goto(new URL('?app=1', url).href, { waitUntil: 'domcontentloaded' });
        try {
            await loading.locator('#loading .active').filter({ hasText: '5 / 6' }).waitFor();
            assert.deepEqual(await loading.locator('#loading progress').evaluateAll(
                bars => bars.map(bar => bar.value)), [1, 1, 1, 5 / 6, 0]);
            assert.match(await loading.locator('#activity').textContent(), /Regular/);
        } finally { release(); }
        await assertFrameless(loading);
        assert.equal(await loading.locator('#loading').count(), 0);
        await loading.close();

        // A stale launch document must detect a newer build on its very first check.
        await fault.route('**/?app=1', async route => {
            const response = await route.fetch();
            const stale = (await response.text()).replace(/name="xui-build" content="[a-f0-9]{32}"/,
                'name="xui-build" content="' + 'a'.repeat(32) + '"');
            await route.fulfill({ response, body: stale });
        }, { times: 1 });
        const stalePage = await fault.newPage();
        await stalePage.goto(new URL('?app=1', url).href);
        await stalePage.waitForFunction(() => window.xuiBrowserStats?.renderFps > 0);
        await stalePage.locator('#reload').waitFor({ timeout: 5000 });
        await stalePage.close();

        // A current build must also offer recovery if the loader is unavailable.
        await fault.route('**/blazor.webassembly.js?*', route => route.abort(), { times: 1 });
        const failed = await fault.newPage();
        const stamp = fault.waitForEvent('response', r => r.url().endsWith('/build.txt'));
        await failed.goto(new URL('?app=1', url).href);
        await (await stamp).finished();
        const alert = failed.locator('[role="alert"]');
        await alert.waitFor();
        assert.match(await alert.textContent(), /Blazor/);
        assert.ok((await alert.textContent()).includes(build.slice(0, 8)));
        const reload = failed.locator('#reload');
        await Promise.all([
            failed.waitForURL(u => u.searchParams.has('refresh')),
            reload.click({ timeout: 5000 })
        ]);
        await failed.waitForFunction(() => window.xuiBrowserStats?.renderFps > 0);
        assert.equal(await reload.isVisible(), false);
    } finally {
        await fault.close();
    }
    console.log('PASS: frameless PWA, edge-to-edge layout, startup progress, boot revalidation and recovery after a failed launch.');
} finally {
    await context.close();
}
