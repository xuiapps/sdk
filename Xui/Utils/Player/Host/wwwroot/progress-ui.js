/** Show measured counts per stage; never pretend Roslyn exposes an overall percent. */
export function createProgressUI() {
    const area = document.createElement('div');
    area.className = 'player-progress';
    area.innerHTML = `<div class="progress-caption"><span class="progress-spinner" aria-hidden="true"></span><span id="progress-label"></span><span class="progress-count" aria-hidden="true"></span><span class="progress-elapsed" aria-hidden="true"></span></div><div class="progress-track" role="progressbar" aria-labelledby="progress-label"><span class="progress-fill"></span></div>`;
    document.querySelector('header').after(area);
    const label = area.querySelector('#progress-label');
    const count = area.querySelector('.progress-count');
    const elapsed = area.querySelector('.progress-elapsed');
    const track = area.querySelector('.progress-track');
    const fill = area.querySelector('.progress-fill');
    let timer, start;
    const tick = () => { elapsed.textContent = `${((performance.now() - start) / 1000).toFixed(1)} s`; };
    return state => {
        const busy = ['compiling', 'starting'].includes(state.status);
        area.classList.toggle('is-busy', busy);
        area.setAttribute('aria-hidden', String(!busy));
        if (!busy) { clearInterval(timer); timer = undefined; return; }
        if (timer === undefined) { start = performance.now(); tick(); timer = setInterval(tick, 100); }
        const progress = state.progress ?? {};
        const labels = {
            preparing: 'Preparing preview', assets: 'Loading player assets',
            runtime: progress.role === 'preview' ? 'Loading preview runtime' : 'Loading compiler runtime',
            'reference-download': 'Downloading compiler references', 'reference-unpack': 'Unpacking compiler references',
            references: 'Preparing compiler references', parsing: 'Parsing C# sources',
            emitting: 'Compiling and emitting DLL', initializing: 'Starting app', rendering: 'Rendering first frame'
        };
        label.textContent = labels[progress.stage] ?? 'Preparing preview';
        const measured = Number.isFinite(progress.total) && progress.total > 0 && Number.isFinite(progress.completed);
        track.classList.toggle('indeterminate', !measured);
        if (measured) {
            const completed = Math.min(progress.total, Math.max(0, progress.completed));
            count.textContent = progress.stage === 'reference-download'
                ? `${(completed / 1048576).toFixed(1)} / ${(progress.total / 1048576).toFixed(1)} MB`
                : `${completed} / ${progress.total}`;
            track.setAttribute('aria-valuemin', '0'); track.setAttribute('aria-valuemax', String(progress.total));
            track.setAttribute('aria-valuenow', String(completed));
            fill.style.width = `${100 * completed / progress.total}%`;
        } else {
            count.textContent = '';
            track.removeAttribute('aria-valuemin'); track.removeAttribute('aria-valuemax'); track.removeAttribute('aria-valuenow');
            fill.style.width = '';
        }
        tick();
    };
}
