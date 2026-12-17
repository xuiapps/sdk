import { XuiPlayer } from '/runtime/player.js';

const status = document.getElementById('status');
const player = new XuiPlayer(new URL('/runtime/', location.href).href, document.getElementById('game'), state => {
    status.hidden = state.status === 'running';
    if (state.error) status.textContent = state.error;
});

try {
    const response = await fetch('./Forklift.dll');
    if (!response.ok) throw new Error('The Forklift scene could not be loaded.');
    const bytes = new Uint8Array(await response.arrayBuffer());
    let binary = '';
    for (let offset = 0; offset < bytes.length; offset += 16384)
        binary += String.fromCharCode(...bytes.subarray(offset, offset + 16384));
    await player.runAssembly({ entryType: 'Xui.Apps.DemoApp.Pages.Archery.ForkliftPro', mode: 'desktop' }, btoa(binary));
} catch (error) {
    status.hidden = false;
    status.textContent = 'Could not start Forklift Pro. ' + error.message;
}
