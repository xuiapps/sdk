import { build } from 'vite';
import { cp, mkdir, readdir, readFile, rm, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const extension = path.join(here, '../VSCode');
const output = path.resolve(process.argv[2] ?? path.join(here, '../../../../artifacts/playground'));
await build({ root: here, base: './', build: { outDir: output, emptyOutDir: true, target: 'esnext', sourcemap: false }, worker: { format: 'es' } });
const extOutput = path.join(output, 'extensions/xui-player');
await mkdir(extOutput, { recursive: true });
for (const name of ['package.json', 'extension.js', 'player.schema.json', 'resources', 'media', 'README.md', 'LICENSE.md', 'THIRD-PARTY-NOTICES.txt'])
    await cp(path.join(extension, name), path.join(extOutput, name), { recursive: true });
const files = (await readdir(extOutput, { recursive: true, withFileTypes: true }))
    .filter(entry => entry.isFile()).map(entry => path.relative(extOutput, path.join(entry.parentPath, entry.name)).replaceAll('\\', '/'));
await writeFile(path.join(output, 'extension-files.json'), JSON.stringify(files));
await cp(path.join(extension, '.playground'), path.join(output, 'examples'), { recursive: true });
// Every workspace gets a static manifest; no stat/readdir HTTP endpoints exist.
for (const folder of ['Example', ...JSON.parse(await readFile(path.join(output, 'examples/demos/index.json'), 'utf8')).map(demo => 'demos/' + demo.id)]) {
    const dir = path.join(output, 'examples', folder);
    const entries = (await readdir(dir, { recursive: true, withFileTypes: true })).filter(entry => entry.isFile())
        .map(entry => path.relative(dir, path.join(entry.parentPath, entry.name)).replaceAll('\\', '/'));
    await writeFile(path.join(dir, 'files.json'), JSON.stringify(entries));
}
const notices = ['Xui Playground uses the MIT-licensed Code OSS packages from https://github.com/CodinGame/monaco-vscode-api and https://github.com/microsoft/vscode.',
    'It is not the Microsoft Visual Studio Code distribution. Bundled component license texts follow in licenses/.',
    'Xui Player notices: extensions/xui-player/THIRD-PARTY-NOTICES.txt. Xui license: extensions/xui-player/LICENSE.md.'];
const modules = path.join(here, 'node_modules');
for (const scope of await readdir(modules)) {
    if (scope.startsWith('.')) continue;
    const packages = scope.startsWith('@') ? (await readdir(path.join(modules, scope))).map(name => `${scope}/${name}`) : [scope];
    for (const name of packages) {
        const dir = path.join(modules, name);
        for (const file of await readdir(dir)) {
            if (!/^(licen[cs]e|copying|thirdpartynotices|notice)(\.|$)/i.test(file)) continue;
            const target = path.join(output, 'licenses', name, file);
            await mkdir(path.dirname(target), { recursive: true });
            await cp(path.join(dir, file), target, { recursive: true });
            notices.push(`licenses/${name}/${file}`);
        }
    }
}
await writeFile(path.join(output, 'THIRD-PARTY-NOTICES.txt'), notices.join('\n') + '\n');
await writeFile(path.join(output, '.nojekyll'), '');
console.log(`Built static playground: ${output}`);
