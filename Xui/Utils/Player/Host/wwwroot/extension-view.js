import { XuiPlayer } from './player.js';
import { createProgressUI } from './progress-ui.js';
const showProgress = createProgressUI();
const vscode = acquireVsCodeApi();
const channel = document.querySelector('meta[name="xui-channel"]').content;
const run = document.getElementById('run');
const player = new XuiPlayer(document.baseURI, document.getElementById('preview'), state => {
    showProgress(state);
    document.getElementById('status').textContent = state.status;
    document.getElementById('errors').textContent = state.error ?? state.diagnostics.map(d => `${d.path ?? ''}:${d.line + 1} ${d.id}: ${d.message}`).join('\n');
    run.disabled = ['compiling', 'starting'].includes(state.status);
    vscode.postMessage({ type: 'state', state });
});
document.getElementById('reload-on-save').onchange = event => vscode.postMessage({ type: 'reload-on-save', enabled: event.target.checked });
run.onclick = () => vscode.postMessage({ type: 'run' });
document.getElementById('stop').onclick = () => player.stop();
addEventListener('message', async event => {
    // VS Code's relay does not preserve event.source consistently across hosts.
    // The per-panel capability is never sent into the opaque app/compiler frames.
    const message = event.data;
    if (message?.type !== 'request' || message.channel !== channel) return;
    try {
        let result;
        if (message.action === 'run') result = await player.run(message.payload);
        else if (message.action === 'status') result = player.state;
        else if (message.action === 'source-error') { player.update({ status: 'error', error: message.payload.error }); result = player.state; }
        else if (message.action === 'stop') { player.stop(); result = player.state; }
        else result = await player.request(message.action, message.payload);
        vscode.postMessage({ type: 'response', id: message.id, result });
    } catch (error) { vscode.postMessage({ type: 'response', id: message.id, error: String(error) }); }
});
vscode.postMessage({ type: 'ready' });
