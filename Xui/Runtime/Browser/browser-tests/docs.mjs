import assert from 'node:assert/strict';
import { readFile, mkdir } from 'node:fs/promises';
import { createServer } from 'node:http';
import { resolve, sep, extname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';
import { expect } from 'playwright/test';
import { testArticleDemos } from './article-demos.mjs';

// Accept the complete published site or a local preview URL.
const input = process.argv[2] ?? 'http://localhost:5080';
let server, base = input;
if (!/^https?:/.test(input)) {
    const root = resolve(input);
    const types = { '.cs':'text/plain', '.md':'text/markdown', '.html':'text/html', '.css':'text/css', '.js':'text/javascript', '.wasm':'application/wasm', '.json':'application/json', '.ttf':'font/ttf', '.svg':'image/svg+xml', '.png':'image/png' };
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
const browser = await chromium.launch({ executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH, args: ['--enable-unsafe-swiftshader'] });
const artifacts = new URL('./artifacts/', import.meta.url);
await mkdir(artifacts, { recursive: true });
const page = await browser.newPage({ viewport: { width: 1440, height: 1100 }, javaScriptEnabled: false });
const navigation = JSON.parse(await readFile(new URL('../../../Docs/Content/docs/navigation.json', import.meta.url), 'utf8'));
const registeredDocs = navigation.flatMap(section => section.pages);
const overviewTitles = [...navigation[0].pages.map(article => article.title), ...navigation.slice(1).map(group => group.title)];
async function checkDocsTree(article) {
    const activeGroup = navigation.slice(1).find(group => group.pages.some(item => item.file === article.file));
    assert.deepEqual(await page.locator('.docs-sidebar .api-overview, .docs-tree > summary').allTextContents(), overviewTitles);
    assert.equal(await page.locator('.docs-tree[open]').count(), activeGroup ? 1 : 0);
    if (!activeGroup) return;
    assert.deepEqual(await page.locator('.docs-tree[open] .api-namespace > summary').allTextContents(),
        activeGroup.pages.filter(item => item.file !== activeGroup.file).map(item => item.title));
    const isArticle = article.file !== activeGroup.file;
    assert.equal(await page.locator('.docs-tree .api-namespace[open]').count(), isArticle ? 1 : 0);
    const headingTargets = await page.locator('.docs-headings a').evaluateAll(links => links.map(link => link.getAttribute('href').slice(1)));
    const headings = await page.locator('article :is(h2,h3,h4,h5,h6)[id]').evaluateAll(nodes => nodes.map(node => node.id));
    assert.deepEqual(headingTargets, isArticle ? headings : []);
}
const articleDemos = new Map();
const resources = new Map();
async function readResource(url) {
    const target = new URL(url);
    target.hash = '';
    if (!resources.has(target.href)) resources.set(target.href, (async () => {
        const response = await page.request.get(target.href);
        assert.equal(response.status(), 200, `Published resource exists: ${target.href}`);
        // Windows checkouts/published source use CRLF; the HTML parser exposes LF.
        // Compare content consistently without imposing a checkout newline policy.
        return { body: (await response.text()).replace(/\r\n/g, '\n'), type: response.headers()['content-type'] ?? '' };
    })());
    return resources.get(target.href);
}
async function checkLocalLink(href, from) {
    const target = new URL(href, from);
    if (target.origin !== new URL(base).origin || !/^https?:$/.test(target.protocol)) return;
    const resource = await readResource(target);
    if (target.hash && (resource.type.includes('text/html') || target.pathname.endsWith('.md'))) {
        const document = target.pathname.endsWith('.md')
            ? await readResource(new URL(target.pathname.replace(/index\.md$/, ''), base)) : resource;
        const anchor = decodeURIComponent(target.hash.slice(1));
        const ids = [...document.body.matchAll(/\bid="([^"]+)"/g)].map(match => match[1]);
        assert.ok(ids.includes(anchor), `Local anchor resolves: ${from} -> ${target.href}`);
    }
}
async function checkAllArticles() {
    const llms = await readResource(`${base}/llms.txt`);
    assert.match(llms.body, /^[\x00-\x7F]*$/, 'The root LLM map stays ASCII');
    const failures = [];
    for (const article of registeredDocs) {
        try {
            const url = new URL(`docs/${article.file.replace(/index\.md$/, '')}`, `${base}/`).href;
            const markdownUrl = new URL('index.md', url).href;
            const response = await page.goto(url);
            assert.equal(response.status(), 200, url);
            assert.equal(await page.locator('article h1').innerText(), article.title, url);
            assert.equal(await page.locator('.docs-sidebar [aria-current="page"]').innerText(), article.title, url);
            await checkDocsTree(article);
            const html = await page.content();
            assert.ok(!html.includes('{{header}}') && !html.includes('{{footer}}'), `Shared chrome expands: ${url}`);
            const ids = await page.locator('[id]').evaluateAll(nodes => nodes.map(node => node.id));
            assert.equal(ids.length, new Set(ids).size, `Unique article anchors: ${url}`);
            const raw = await readResource(markdownUrl);
            assert.match(raw.type, /text\/markdown/);
            assert.ok(raw.body.startsWith(`# ${article.title}\n`), `Raw Markdown has the article title: ${url}`);
            assert.ok(llms.body.includes(`docs/${article.file}`), `LLM map includes ${article.file}`);
            assert.ok(!/<!--\s*xui-demo:|Apps\/DemoApp\/Docs\/[^)\s]+\.cs#/.test(raw.body), `Source includes expand for AI readers: ${url}`);
            const snippets = [...raw.body.matchAll(/^```(?:csharp|cs|c#)\s*\n([\s\S]*?)^```/gm)].map(match => match[1].trim());
            const rendered = await page.locator('article pre.csharp-code code').allTextContents();
            assert.deepEqual(rendered.map(code => code.trim()), snippets, `HTML and raw Markdown expose the same C# snippets: ${url}`);
            for (const href of await page.locator('article a[href]').evaluateAll(links => links.map(link => link.href))) await checkLocalLink(href, url);
            const prose = raw.body.replace(/^```[^\n]*\n[\s\S]*?^```/gm, '');
            for (const match of prose.matchAll(/!?\[[^\]\n]*\]\(([^\s)]+)(?:\s+"[^"]*")?\)/g)) await checkLocalLink(match[1], markdownUrl);
            const images = page.locator('article img');
            for (let index = 0; index < await images.count(); index++) {
                const image = images.nth(index);
                await expect(image).toHaveJSProperty('complete', true);
                assert.ok(await image.evaluate(image => image.naturalWidth > 0), `Image loads: ${url}`);
                const imageUrl = await image.getAttribute('src');
                if (imageUrl && !imageUrl.startsWith('data:')) await checkLocalLink(imageUrl, url);
            }
            const figures = page.locator('.docs-demo');
            for (let index = 0; index < await figures.count(); index++) {
                const figure = figures.nth(index);
                const demoUrl = new URL(await figure.getAttribute('data-demo-url'), url);
                const id = demoUrl.searchParams.get('demo');
                assert.ok(id && !demoUrl.href.includes('%2F'), `Readable stable demo ID: ${url}`);
                const svgUrl = new URL(await figure.locator('img').getAttribute('src'), url);
                const svg = await readResource(svgUrl);
                assert.match(svg.type, /image\/svg\+xml/);
                const svgStats = await page.evaluate(source => {
                    const document = new DOMParser().parseFromString(source, 'image/svg+xml');
                    const root = document.documentElement;
                    const dimensions = ['width', 'height'].map(name => Number.parseFloat(root.getAttribute(name)));
                    return { errors: document.querySelectorAll('parsererror').length, name: root.localName,
                        dimensions, primitives: root.querySelectorAll('path,rect,circle,ellipse,line,polyline,polygon,text,image').length };
                }, svg.body);
                assert.equal(svgStats.errors, 0, `Valid SVG: ${svgUrl}`);
                assert.equal(svgStats.name, 'svg');
                assert.deepEqual(svgStats.dimensions, [400, 600], `Stable preview viewport: ${svgUrl}`);
                assert.ok(svgStats.primitives > 0, `Preview contains drawing: ${svgUrl}`);
                // Caption icons are decorative; use the whitespace-normalized
                // accessible name rather than the anchor's raw text nodes.
                const sourceUrl = await figure.getByRole('link', { name: 'C# source', exact: true }).getAttribute('href');
                const source = await readResource(new URL(sourceUrl, url));
                assert.match(source.type, /text\/plain/);
                const snippet = await figure.locator('xpath=preceding-sibling::pre[1]').innerText();
                assert.equal(source.body.trim(), snippet.trim(), `Download matches displayed code: ${url}`);
                assert.equal(await figure.locator('iframe').count(), 0, `No-JS article keeps a static preview: ${url}`);
                if (!articleDemos.has(id)) articleDemos.set(id, { id, articleUrl: url, index, demoUrl: demoUrl.href });
            }
            for (const width of [1920, 375]) {
                await page.setViewportSize({ width, height: 1100 });
                assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), `No article overflow at ${width}px: ${url}`);
                assert.ok(await page.locator('article pre').evaluateAll(blocks => blocks.every(block => block.getBoundingClientRect().width <= 641)), `Code stays in its reading column: ${url}`);
                const text = page.locator('.docs-article > p').first();
                if (await text.count()) assert.ok((await text.boundingBox()).width <= 641, `Prose stays readable: ${url}`);
                for (let index = 0; index < await figures.count(); index++) {
                    const preview = await figures.nth(index).locator('.docs-demo-stage').boundingBox();
                    const code = await figures.nth(index).locator('xpath=preceding-sibling::pre[1]').boundingBox();
                    assert.ok(preview.width > 0 && preview.width <= 401, `Preview remains bounded: ${url}`);
                    if (width === 375) assert.ok(preview.y >= code.y + code.height, `Narrow preview follows code: ${url}`);
                    else assert.ok(preview.x >= code.x + code.width, `Wide preview uses right-side space: ${url}`);
                }
            }
            console.log(`DOC ${article.file}`);
        } catch (error) {
            failures.push(`${article.file}: ${error.message}`);
            console.error(`DOC FAIL ${article.file}: ${error.message}`);
        }
    }
    assert.deepEqual(failures, [], 'Every registered article passes publication and layout checks');
    await page.setViewportSize({ width: 1440, height: 1100 });
}

try {
    await page.goto(`${base}/docs/`);
    await page.waitForURL('**/docs/getting-started/');
    await checkDocsTree(registeredDocs[0]);
    assert.deepEqual(overviewTitles.slice(0, 2), ['Getting Started', 'Reference'], 'Getting Started and Reference lead navigation');
    await page.locator('article a', { hasText: 'Reference' }).click();
    await page.waitForURL('**/docs/reference/');
    assert.equal(await page.locator('h1').innerText(), 'Reference');
    assert.equal(await page.locator('.docs-sidebar [aria-current="page"]').innerText(), 'Reference');
    assert.ok((await page.locator('article').innerText()).includes('Pages and navigation'));
    for (const href of await page.locator('article a[href^="#"]').evaluateAll(links => links.map(a => a.getAttribute('href')))) {
        assert.equal(await page.locator(href).count(), 1, `Contents target exists: ${href}`);
    }
    const contents = await page.request.get(`${base}/docs/reference/index.md`);
    assert.equal(contents.status(), 200);
    assert.ok((await contents.text()).startsWith('# Reference'));
    await page.setViewportSize({ width: 375, height: 812 });
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Contents fit a narrow screen');
    await page.setViewportSize({ width: 1440, height: 1100 });
    await page.locator('.docs-sidebar a', { hasText: 'Getting Started' }).click();
    await page.waitForURL('**/docs/getting-started/');
    assert.equal(await page.locator('h1').innerText(), 'Getting Started');
    assert.equal(await page.locator('.docs-sidebar [aria-current="page"]').innerText(), 'Getting Started');
    assert.ok((await page.locator('article').innerText()).includes('dotnet run --project MyApp.Emulator.csproj'));
    await page.locator('a[href="https://dotnet.microsoft.com/en-us/download/dotnet/10.0"]').waitFor();
    const source = await page.request.get(`${base}/docs/getting-started/index.md`);
    assert.equal(source.status(), 200);
    assert.match(source.headers()['content-type'], /text\/markdown/);
    assert.ok((await source.text()).startsWith('# Getting Started'));
    const map = await page.request.get(`${base}/llms.txt`);
    assert.ok((await map.text()).includes('docs/reference/index.md'));
    assert.ok((await map.text()).includes('docs/getting-started/index.md'));
    const nav = await page.locator('.site-header nav a').evaluateAll(links => links.map(a => [a.textContent.trim(), a.href]));
    assert.deepEqual(nav, await page.locator('.site-footer nav a').evaluateAll(links => links.map(a => [a.textContent.trim(), a.href])));
    await page.screenshot({ path: fileURLToPath(new URL('docs-desktop.png', artifacts)), fullPage: true });
    await page.setViewportSize({ width: 375, height: 812 });
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'No horizontal page overflow');
    await page.screenshot({ path: fileURLToPath(new URL('docs-mobile.png', artifacts)), fullPage: true });
    await page.goto(`${base}/docs/getting-started.html`);
    await page.waitForURL('**/docs/getting-started/');
    await page.goto(base);
    await page.setViewportSize({ width: 1920, height: 1100 });
    const header = await page.locator('.site-header').boundingBox();
    const hero = await page.locator('.hero.wrap').boundingBox();
    assert.equal(header.x, 40, 'Shared header uses the left gutter');
    assert.equal(header.width, 1840, 'Shared header spans the viewport');
    assert.equal(hero.width, 1200, 'Homepage body keeps its centered width');
    assert.equal(hero.x + hero.width / 2, 960);
    assert.equal(await page.locator('.site-header').count(), 1);
    assert.equal(await page.locator('.site-footer').count(), 1);
    assert.ok(!(await page.locator('body').innerText()).includes('{{header}}'));
    await page.locator('.site-header nav a', { hasText: 'Docs' }).click();
    await page.waitForURL('**/docs/getting-started/');
    assert.equal(await page.locator('h1').innerText(), 'Getting Started');
    await page.goto(`${base}/api/`);
    assert.equal(await page.locator('h1').innerText(), 'API reference');
    const apiMain = await page.locator('.docs-main').boundingBox();
    const apiSidebar = await page.locator('.docs-sidebar').boundingBox();
    assert.equal(apiSidebar.x, header.x, 'API sidebar aligns with the logo');
    assert.ok(apiMain.width >= 1500, 'API uses the available page width');
    const apiArticle = await page.locator('.docs-article').boundingBox();
    assert.equal(apiArticle.width, 790, 'API main column is 790px');
    const apiText = await page.locator('.docs-article > p').first().boundingBox();
    assert.equal(apiText.width, 640, 'API text is limited to 640px');
    assert.equal(apiText.x, apiArticle.x, 'API text starts at the main column left edge');
    assert.ok(Math.abs(apiArticle.x + apiArticle.width / 2 - 960) < 1, 'API reading column is centered');

    assert.equal(await page.locator('.api-overview').count(), 1);
    assert.equal(await page.locator('.api-overview[aria-current="page"]').innerText(), 'API Reference');
    assert.equal(await page.locator('.api-page .docs-label').count(), 0);
    assert.deepEqual(await page.locator('.api-nav-group > h2').allTextContents(), ['Core', 'Middleware', 'Runtime', 'Tests', 'ToolKit']);
    const groups = await page.locator('.api-nav-group').evaluateAll(groups => Object.fromEntries(groups.map(group => [
        group.querySelector('h2').textContent,
        [...group.querySelectorAll('.api-assembly > summary')].map(row => row.textContent)
    ])));
    assert.deepEqual(groups.Core, ['Xui.Core', 'Xui.Core.DI']);
    assert.deepEqual(groups.Tests, ['Xui.Runtime.Test', 'Xui.Runtime.E2E']);
    for (const [width, height, file] of [[1440, 1100, 'api-overview-desktop.png'], [375, 812, 'api-overview-mobile.png']]) {
        await page.setViewportSize({ width, height });
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
        assert.ok(await page.locator('.api-assembly > summary').evaluateAll(rows => rows.every(row => row.getBoundingClientRect().height <= 32)), 'Collapsed assembly rows stay compact');
        await page.screenshot({ path: fileURLToPath(new URL(file, artifacts)) });
    }
    const assemblies = await page.locator('.api-assembly > summary').allTextContents();
    for (const name of ['Xui.Core', 'Xui.Core.DI', 'Xui.ToolKit.UI', 'Xui.Middleware.Emulator',
        'Xui.Runtime.Software', 'Xui.Runtime.Test', 'Xui.Runtime.E2E', 'Xui.Runtime.Browser',
        'Xui.Runtime.Windows', 'Xui.Runtime.MacOS', 'Xui.Runtime.IOS', 'Xui.Runtime.Android', 'Xui.Runtime.Android.Host']) {
        assert.ok(assemblies.includes(name), `API includes ${name}`);
    }
    assert.equal(await page.locator('.site-header [aria-current]').innerText(), 'API');
    assert.ok((await map.text()).includes('api/xui-core/index.cs'));
    const apiPages = await page.locator('.docs-sidebar a').evaluateAll(links => [...new Set(links.map(a => a.href).filter(href => !new URL(href).hash))]);
    const queued = new Set(apiPages);
    const documents = new Map();
    for (const url of apiPages) {
        const response = await page.request.get(url);
        assert.equal(response.status(), 200, url);
        const html = await response.text();
        assert.ok(!html.includes('{{'), `No unresolved tokens: ${url}`);
        const ids = [...html.matchAll(/\bid="([^"]+)"/g)].map(m => m[1]);
        assert.equal(ids.length, new Set(ids).size, `Unique anchors: ${url}`);
        const links = [...html.matchAll(/\bhref="([^"]+)"/g)].map(m => new URL(m[1].replaceAll('&amp;', '&'), url));
        documents.set(url, { ids: new Set(ids), links });
        // Assembly and namespace pages expose their own branches. Follow those
        // links to cover the complete reference without bloating every sidebar.
        for (const link of links) {
            if (link.origin === new URL(base).origin && link.pathname.startsWith('/api/') && link.pathname.endsWith('/') && !link.hash && !queued.has(link.href)) {
                queued.add(link.href);
                apiPages.push(link.href);
            }
        }
        for (const extension of ['md', ...(html.includes('href="index.cs"') ? ['cs'] : [])]) {
            const raw = await page.request.get(new URL(`index.${extension}`, url).href);
            assert.equal(raw.status(), 200);
            assert.match(raw.headers()['content-type'], extension === 'cs' ? /text\/plain/ : /text\/markdown/);
        }
    }
    for (const [url, document] of documents) {
        for (const link of document.links) {
            if (!link.pathname.startsWith('/api/') || !link.hash) continue;
            const anchor = decodeURIComponent(link.hash.slice(1));
            link.hash = '';
            assert.ok(documents.get(link.href)?.ids.has(anchor), `API reference resolves: ${url} -> ${link.href}#${anchor}`);
        }
    }
    await page.goto(`${base}/api/xui-middleware-emulator/xui-middleware-emulator/`);
    const emulatorOutline = page.locator('article pre.csharp-code').filter({ hasText: 'public sealed class WindowEmulatorPlatform' });
    const runLoop = emulatorOutline.locator('a.cs-link', { hasText: /^IRunLoop$/ });
    const runLoopHref = await runLoop.getAttribute('href');
    assert.match(runLoopHref, /^\.\.\/\.\.\/xui-core\/xui-core-actual\/#api-/);
    await runLoop.click();
    await page.waitForURL('**/api/xui-core/xui-core-actual/#api-*');
    assert.equal(await page.locator('h1').innerText(), 'Xui.Core.Actual');
    const runLoopAnchor = runLoopHref.slice(runLoopHref.indexOf('#'));
    assert.equal(await page.locator(runLoopAnchor).locator('xpath=following::h2[1]').innerText(), 'interface IRunLoop');
    await page.goto(`${base}/api/xui-core/xui-core-abstract/`);
    assert.equal(await page.locator('h1').innerText(), 'Xui.Core.Abstract');
    assert.ok((await page.locator('article').innerText()).includes('public abstract class Application'));
    assert.equal(await page.locator('.api-overview[aria-current]').count(), 0);
    await page.locator('.api-overview').click();
    await page.waitForURL('**/api/');
    await page.goto(`${base}/api/xui-core/xui-core-abstract/`);
    await page.setViewportSize({ width: 1440, height: 1100 });
    const applicationOutline = page.locator('article pre.csharp-code').first();
    assert.ok(await applicationOutline.locator('.cs-keyword').count());
    assert.ok(await applicationOutline.locator('.cs-type').count());
    assert.equal(await applicationOutline.locator('.cs-modifier').first().evaluate(e => getComputedStyle(e).fontStyle), 'italic');
    const quit = applicationOutline.locator('a.cs-link', { hasText: /^Quit$/ });
    const quitAnchor = await quit.getAttribute('href');
    assert.equal(await quit.evaluate(e => getComputedStyle(e).textDecorationLine), 'underline');
    await applicationOutline.screenshot({ path: fileURLToPath(new URL('api-code.png', artifacts)) });
    await quit.click();
    await page.waitForURL(`**/xui-core-abstract/${quitAnchor}`);
    const quitTitle = page.locator('article h3 a', { hasText: 'void Application.Quit()' });
    assert.equal(await quitTitle.getAttribute('href'), quitAnchor);
    assert.equal(await quitTitle.locator('xpath=../following-sibling::pre[1]').innerText(), 'public virtual void Quit();');
    await expect.poll(() => quitTitle.evaluate(e => {
        const top = e.getBoundingClientRect().top;
        return top >= 0 && top < 120;
    })).toBe(true);
    await page.screenshot({ path: fileURLToPath(new URL('api-member.png', artifacts)) });
    await page.goto(`${base}/api/xui-core/xui-core-abstract/`);
    const assembly = page.locator('.api-assembly').filter({ has: page.locator('summary', { hasText: /^Xui\.Core$/ }) });
    assert.ok(await assembly.evaluate(e => e.open), 'Current assembly starts expanded');
    await assembly.locator(':scope > summary > a').click({ position: { x: 10, y: 12 } });
    await page.waitForURL('**/api/xui-core/');
    assert.ok(await assembly.evaluate(e => e.open), 'Clicking an unselected assembly chevron selects and expands it');
    assert.equal(await assembly.locator(':scope > summary').getAttribute('aria-current'), 'page');
    await assembly.locator(':scope > summary').focus();
    await page.keyboard.press('Enter');
    assert.equal(await assembly.evaluate(e => e.open), false, 'Assembly collapses using keyboard');
    await page.keyboard.press('Enter');
    assert.equal(await assembly.evaluate(e => e.open), true, 'Assembly expands using keyboard');
    await assembly.locator(':scope > summary > span').click();
    assert.equal(await assembly.evaluate(e => e.open), false, 'Selected assembly label collapses the branch');
    await assembly.locator(':scope > summary').click({ position: { x: 10, y: 12 } });
    assert.equal(await assembly.evaluate(e => e.open), true, 'Selected assembly chevron expands the branch');
    await page.locator('.api-namespace > summary a', { hasText: /^Xui\.Core\.Abstract$/ }).click({ position: { x: 10, y: 12 } });
    await page.waitForURL('**/api/xui-core/xui-core-abstract/');
    const currentNamespace = page.locator('.api-namespace').filter({ has: page.locator('summary[aria-current]') });
    assert.ok(await currentNamespace.evaluate(e => e.open), 'Current namespace starts expanded');
    await currentNamespace.locator(':scope > summary > span').click();
    assert.equal(await currentNamespace.evaluate(e => e.open), false, 'Selected namespace label collapses');
    await currentNamespace.locator(':scope > summary').click({ position: { x: 10, y: 12 } });
    assert.equal(await currentNamespace.evaluate(e => e.open), true, 'Selected namespace chevron expands');
    await page.locator('.api-namespace > summary a', { hasText: /^Xui\.Core\.Canvas\.Composition$/ }).click();
    await page.waitForURL('**/api/xui-core/xui-core-canvas-composition/');
    const typeLink = page.locator('.api-namespace[open] .api-types a', { hasText: 'ref struct Node.Enumerator' });
    assert.match(await typeLink.getAttribute('href'), /^#api-/);
    await typeLink.click();
    await page.waitForURL('**/api/xui-core/xui-core-canvas-composition/#api-*');
    // The shared site CSS scrolls smoothly; wait until the target is on screen.
    await expect.poll(() => page.evaluate(() => {
        const target = document.getElementById(location.hash.slice(1));
        return !!target && scrollY > 0 && target.getBoundingClientRect().top < innerHeight;
    })).toBe(true);
    const otherNamespace = page.locator('.api-namespace').filter({ has: page.locator('summary', { hasText: /^Xui\.Core\.Canvas$/ }) });
    const namespaceLink = otherNamespace.locator(':scope > summary > a');
    await namespaceLink.evaluate(link => link.scrollIntoView({ block: 'center', behavior: 'instant' }));
    await namespaceLink.click({ position: { x: 10, y: 12 } });
    await page.waitForURL('**/api/xui-core/xui-core-canvas/');
    assert.ok(await otherNamespace.evaluate(e => e.open), 'Unselected namespace chevron navigates and expands');
    await otherNamespace.locator('.api-types a', { hasText: /^interface IContext$/ }).click();
    await page.waitForURL('**/api/xui-core/xui-core-canvas/#api-*');
    assert.ok(await page.locator('.api-namespace').filter({ has: page.locator('summary[aria-current]') }).evaluate(e => e.open), 'Destination namespace remains expanded on type navigation');
    await page.goto(`${base}/api/xui-core/xui-core-abstract/`);
    for (const [width, height, file] of [[1440, 1100, 'api-desktop.png'], [375, 812, 'api-mobile.png']]) {
        await page.setViewportSize({ width, height });
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'No API horizontal page overflow');
        await page.screenshot({ path: fileURLToPath(new URL(file, artifacts)) });
    }
    await checkAllArticles();
    await testArticleDemos(browser, base, artifacts, [...articleDemos.values()]);
    console.log(`PASS: ${registeredDocs.length} docs pages, ${articleDemos.size} live demo IDs, and ${apiPages.length} API pages, C#/Markdown URLs, XML cross-references, root llms.txt, shared chrome, and mobile layout with JavaScript disabled.`);
} finally { await browser.close(); if (server) await new Promise(resolve => server.close(resolve)); }
