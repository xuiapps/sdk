import { gzipSync } from 'node:zlib';
import { createHash } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { cp, mkdir, readFile, readdir, rm, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '../../../..');
const output = path.join(root, 'artifacts/player-host');
// Publish into a clean static directory so removed/renamed assets cannot survive.
await rm(path.join(output, 'wwwroot'), { recursive: true, force: true });
const result = spawnSync('dotnet', ['publish', path.join(here, '../Host/Xui.Player.Host.csproj'), '-c', 'Release', '-o', output, '--nologo'], { cwd: root, stdio: 'inherit' });
if (result.status !== 0) process.exit(result.status ?? 1);
const exampleText = await readFile(path.join(here, '../Example/Counter.cs'), 'utf8');
const example = { ...JSON.parse(await readFile(path.join(here, '../Example/xui.player.json'), 'utf8')), files: [{ path: 'Counter.cs', text: exampleText }] };
await writeFile(path.join(output, 'wwwroot/example.json'), JSON.stringify(example));
// One compressed transfer avoids hundreds of webview/filesystem round trips.
// Format after gzip: XUIREF01, uint32 count, then uint32 UTF-8 name length,
// name bytes, uint32 PE length, PE bytes (all integers little-endian).
const referenceDir = path.join(output, 'wwwroot/references');
const referenceNames = (await readFile(path.join(referenceDir, 'list.txt'), 'utf8')).trim().split(/\r?\n/).sort();
const uint32 = value => { const bytes = Buffer.alloc(4); bytes.writeUInt32LE(value); return bytes; };
const parts = [Buffer.from('XUIREF01'), uint32(referenceNames.length)];
for (const name of referenceNames) {
    const text = Buffer.from(name), bytes = await readFile(path.join(referenceDir, name));
    parts.push(uint32(text.length), text, uint32(bytes.length), bytes);
}
const raw = Buffer.concat(parts), compressed = gzipSync(raw, { level: 9 });
const hash = createHash('sha256').update(compressed).digest('hex').slice(0, 20);
const file = `references.${hash}.bin`;
await rm(referenceDir, { recursive: true, force: true });
await mkdir(referenceDir);
await writeFile(path.join(referenceDir, file), compressed);
await writeFile(path.join(referenceDir, 'manifest.json'), JSON.stringify({ file, count: referenceNames.length, compressedBytes: compressed.length, uncompressedBytes: raw.length }));
console.log(`References: ${referenceNames.length} DLLs, ${(raw.length / 1048576).toFixed(1)} MB -> ${(compressed.length / 1048576).toFixed(1)} MB in one request.`);

const assets = (await readdir(path.join(output, 'wwwroot'), { recursive: true }))
    .filter(name => /\.(js|ttf)$/.test(name) && !name.endsWith('blazor.webassembly.js')).map(name => name.replaceAll('\\', '/'));
await writeFile(path.join(output, 'wwwroot/player-assets.json'), JSON.stringify(assets));
await rm(path.join(here, 'media'), { recursive: true, force: true });
await mkdir(path.join(here, 'media'), { recursive: true });
// VSIX is already compressed. Omit alternate compressed copies so development
// servers cannot select an old .br/.gz after a JavaScript-only edit.
await cp(path.join(output, 'wwwroot'), path.join(here, 'media'), { recursive: true, filter: source => !/\.(br|gz)$/.test(source) });
await cp(path.join(root, 'Xui/Core/Fonts/Inter/LICENSE.txt'), path.join(here, 'media/fonts/LICENSE.txt'));
await cp(path.join(root, 'LICENSE.md'), path.join(here, 'LICENSE.md'));
await cp(path.join(here, '../THIRD-PARTY-NOTICES.txt'), path.join(here, 'THIRD-PARTY-NOTICES.txt'));
// Reuse the docs catalog and embedded DemoApp sources; never maintain a second
// hand-copied set of editor examples. These workspaces are served by the dev host.
if (!process.argv.includes('--skip-examples')) {
    const playground = path.join(here, '.playground');
    await rm(playground, { recursive: true, force: true });
    await cp(path.join(here, '../Example'), path.join(playground, 'Example'), { recursive: true });
    const examples = spawnSync('dotnet', ['run', '--project', path.join(root, 'Xui/Docs/Xui.Docs.csproj'), '-c', 'Release', '--', 'players', path.join(playground, 'demos')], { cwd: root, stdio: 'inherit' });
    if (examples.status !== 0) process.exit(examples.status ?? 1);
}
console.log('Bundled static Player in VSCode/media. No remote runtime downloads are needed.');
