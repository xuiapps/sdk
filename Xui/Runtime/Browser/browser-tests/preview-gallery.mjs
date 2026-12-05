// Refresh homepage posters from the running app, never from a hand-drawn mockup.
import { chromium } from 'playwright';
import { fileURLToPath } from 'node:url';
const base = process.argv[2] ?? 'http://127.0.0.1:5086';
const browser = await chromium.launch({ args: ['--enable-unsafe-swiftshader'] });
try {
    for (const [device, width, height] of [['desktop', 1120, 700], ['phone', 430, 660]]) {
        const page = await browser.newPage({ viewport: { width, height }, deviceScaleFactor: 2 });
        page.on('pageerror', e => console.error(device, e));
        page.on('console', m => { if (m.type() === 'error') console.error(device, m.text()); });
        await page.goto(`${base}/wasm/?device=${device}&embed=1`);
        await page.waitForFunction(() => globalThis.xuiBrowserStats?.renderFps > 0 || document.querySelector('[role="alert"]'), null, { timeout: 60000 });
        if (await page.locator('[role="alert"]').count()) throw new Error(await page.locator('[role="alert"]').innerText());
        await page.locator('#xui-canvas').screenshot({ path: fileURLToPath(new URL(`../../../../Xui/Docs/Assets/demo-${device}.png`, import.meta.url)) });
        console.log('Captured', device);
        await page.close();
    }
} finally { await browser.close(); }
