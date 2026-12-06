const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const extensionPath = path.resolve(__dirname, '../../Utils/Player/VSCode');
const source = fs.readFileSync(path.join(extensionPath, 'extension.js'), 'utf8');
const sandbox = { exports: {}, TextEncoder, TextDecoder, require: name => {
    assert.equal(name, 'vscode', 'Browser extension must not import Node modules'); return {};
} };
vm.runInNewContext(source, sandbox);

test('ships only a browser entry point with no C# extension dependency', () => {
    const manifest = JSON.parse(fs.readFileSync(path.join(extensionPath, 'package.json'), 'utf8'));
    assert.equal(manifest.browser, './extension.js');
    assert.equal(manifest.main, undefined);
    assert.equal(manifest.extensionDependencies, undefined);
    assert.equal(manifest.capabilities.virtualWorkspaces, true);
});

test('validates the bounded preview profile', () => {
    const validate = sandbox.exports.validateConfig;
    assert.equal(validate({ entryType: 'App.Counter', sources: ['Views/*.cs'] }).entryType, 'App.Counter');
    for (const invalid of [null, {}, { entryType: 'A', sources: [] }, { entryType: 'A', sources: ['../secret.cs'] },
        { entryType: 'A', sources: ['/outside.cs'] }, { entryType: 'A', sources: ['*.cs'], mode: 'ios' }])
        assert.throws(() => validate(invalid));
});
