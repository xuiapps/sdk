import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { chromium } from 'playwright';
import { fileURLToPath } from 'node:url';

// Run against the browser host produced by tools/test-template.ps1.
const url = process.argv[2] ?? 'http://localhost:5081';
const title = process.argv[3] ?? 'Hello, Xui!';
const browser = await chromium.launch({ args: ['--enable-unsafe-swiftshader'] });
const page = await browser.newPage({ viewport: { width: 1000, height: 1000 } });
const errors = [];
page.on('pageerror', error => errors.push(error.message));
page.on('console', message => { if (message.type() === 'error') errors.push(message.text()); });
await mkdir(new URL('./artifacts/', import.meta.url), { recursive: true });
await page.addInitScript(() => {
    globalThis.drawnText = [];
    const proto = CanvasRenderingContext2D.prototype;
    const reset = proto.reset, fillText = proto.fillText;
    proto.reset = function (...args) {
        if (this.canvas.id === 'xui-canvas') globalThis.drawnText = [];
        return reset.apply(this, args);
    };
    proto.fillText = function (text, x, y, ...args) {
        if (this.canvas.id === 'xui-canvas') {
            const m = this.measureText(text);
            const p = this.getTransform().transformPoint({ x: x + (m.actualBoundingBoxRight - m.actualBoundingBoxLeft) / 2,
                y: y + (m.actualBoundingBoxDescent - m.actualBoundingBoxAscent) / 2 });
            const r = this.canvas.getBoundingClientRect();
            drawnText.push({ text, x: r.left + p.x / devicePixelRatio, y: r.top + p.y / devicePixelRatio });
        }
        return fillText.call(this, text, x, y, ...args);
    };
});
async function clickText(text) {
    await page.waitForFunction(text => {
        const p = drawnText.find(item => item.text === text), last = globalThis.clickPosition;
        const frames = p && last?.text === text && last.x === p.x && last.y === p.y ? last.frames + 1 : 0;
        globalThis.clickPosition = p ? { ...p, frames } : null;
        return frames > 10;
    }, text);
    const point = await page.evaluate(text => drawnText.find(item => item.text === text), text);
    await page.mouse.click(point.x, point.y, { delay: 50 });
}
async function screenshot(name) {
    await page.screenshot({ path: fileURLToPath(new URL(`./artifacts/starter-${name}.png`, import.meta.url)) });
}
try {
    await page.goto(url);
    await page.waitForFunction(title => drawnText.some(x => x.text === title), title, { timeout: 60000 });
    await screenshot('home');
    for (const [label, expected] of [['Hello, Xui!', 'Your first page is a tree of C# views.'], ['Counter', '0'], ['About', 'Built with Xui']]) {
        await clickText(label);
        await page.waitForFunction(text => drawnText.some(x => x.text === text), expected);
        await page.waitForTimeout(500);
        if (label === 'Counter') {
            await clickText('0');
            await page.waitForFunction(() => drawnText.some(x => x.text === '1'));
        }
        await screenshot(label.toLowerCase());
        await clickText('‹ Back');
        await page.waitForFunction(title => drawnText.some(x => x.text === title), title);
    }
    assert.deepEqual(errors, []);
    console.log('PASS: generated mobile starter, all pages, counter input, and Back navigation.');
} finally { await browser.close(); }
