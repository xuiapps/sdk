// Development/test runner only. It is not included in the browser extension.
const path = require('node:path');
const { mkdirSync, copyFileSync, readFileSync } = require('node:fs');
const testing = process.argv.includes('--test');
// Seed only a new playground profile. Existing users retain their layout/order.
// This adapter supplies normal workbench creation options to the development
// host; it does not change VS Code sources or the extension user's preferences.
if (!testing) {
    const demos = new Set(JSON.parse(readFileSync(path.join(__dirname, '.playground/demos/index.json'), 'utf8')).map(demo => demo.id));
    const appModule = require('@vscode/test-web/out/server/app');
    const createApp = appModule.default;
    appModule.default = async config => {
        const app = await createApp(config);
        app.middleware.unshift(async (ctx, next) => {
            if (ctx.path === '/' && ctx.query.demo !== undefined && !demos.has(ctx.query.demo)) {
                ctx.status = 404; ctx.body = 'This Xui example is not available in the browser playground.'; return;
            }
            await next();
            if (ctx.path !== '/' || typeof ctx.body !== 'string') return;
            ctx.body = ctx.body.replace(/(<meta id="vscode-workbench-web-configuration" data-settings=")([^"]*)(")/, (_, start, encoded, end) => {
                const settings = JSON.parse(encoded.replaceAll('&quot;', '"'));
                const pinned = ['workbench.view.extension.xui', 'workbench.view.explorer', 'workbench.view.search',
                    'workbench.view.scm', 'workbench.view.debug', 'workbench.view.extensions']
                    .map((id, order) => ({ id, order, pinned: true, visible: true }));
                settings.configurationDefaults = { ...settings.configurationDefaults,
                    'xui.player.playground': true, 'workbench.startupEditor': 'none' };
                settings.defaultLayout = { views: [{ id: 'xui.projects' }] };
                settings.folderUri = { scheme: 'vscode-test-web', authority: 'mount',
                    path: ctx.query.demo ? `/demos/${ctx.query.demo}/` : '/Example/' };
                settings.profile = { name: 'Xui Playground', contents: JSON.stringify({
                    name: 'Xui Playground', globalState: JSON.stringify({ storage: {
                        'workbench.activity.pinnedViewlets2': JSON.stringify(pinned)
                    } })
                }) };
                return start + JSON.stringify(settings).replaceAll('"', '&quot;') + end;
            });
        });
        return app;
    };
}
const { runTests, open } = require('@vscode/test-web');
const options = {
    quality: 'stable', browserType: testing ? 'chromium' : 'none',
    extensionDevelopmentPath: __dirname,
    folderPath: testing ? path.resolve(__dirname, '../Example') : path.join(__dirname, '.playground'),
    port: testing ? 5096 : Number(process.env.XUI_PLAYGROUND_PORT ?? 5093),
    verbose: testing,
};
(async () => {
    if (testing) {
        mkdirSync(path.join(__dirname, '.test-web'), { recursive: true });
        copyFileSync(path.resolve(__dirname, '../../../Tests/Player/web-extension.cjs'), path.join(__dirname, '.test-web/test.js'));
        await runTests({ ...options, extensionTestsPath: path.join(__dirname, '.test-web/test.js'), headless: true });
    } else await open(options);
})().catch(error => { console.error(error); process.exitCode = 1; });
