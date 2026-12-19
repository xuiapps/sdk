import { XuiPlayer } from '/runtime/player.js';

const status = document.getElementById('status');
const player = new XuiPlayer(new URL('/runtime/', location.href).href, document.getElementById('game'), state => {
    status.hidden = state.status === 'running';
    if (state.error) status.textContent = state.error;
});

try {
    const build = new URLSearchParams(location.search).get('build');
    if (!build || !/^[0-9a-f]{64}$/.test(build)) throw new Error('Select a published build with xui_play.');
    const response = await fetch('/builds/' + build);
    if (!response.ok) throw new Error('Build unavailable.');
    const scene = await response.json();
    await player.runAssembly({ entryType: scene.entry_type, mode: scene.mode }, scene.assembly);
} catch (error) {
    status.hidden = false;
    status.textContent = 'Could not start Xui Player. ' + error.message;
}
