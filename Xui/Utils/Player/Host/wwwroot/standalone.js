import { XuiPlayer } from './player.js';
import { createProgressUI } from './progress-ui.js';
const showProgress = createProgressUI();
const source = document.getElementById('source');
const example = await (await fetch('example.json')).json();
source.value = example.files[0].text;
const run = document.getElementById('run');
const player = new XuiPlayer(new URL('./', location.href).href, document.getElementById('preview'), state => {
    showProgress(state);
    document.getElementById('status').textContent = state.status;
    document.getElementById('errors').textContent = state.error ?? state.diagnostics.map(d => `${d.path}:${d.line + 1} ${d.id}: ${d.message}`).join('\n');
    run.disabled = ['compiling', 'starting'].includes(state.status);
});
document.getElementById('status').textContent = 'Ready';
run.onclick = () => player.run({ ...example, mode: document.getElementById('mode').value, files: [{ ...example.files[0], text: source.value }] }).catch(() => {});
document.getElementById('stop').onclick = () => player.stop();
