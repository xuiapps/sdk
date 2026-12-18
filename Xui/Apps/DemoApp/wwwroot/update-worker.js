// Keep polling independent of the .NET runtime, including during startup.
const current = new URL(self.location.href).searchParams.get('build');
let checking = false;
async function check() {
    if (checking) return;
    checking = true;
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 10000);
    try {
        const response = await fetch('./build.txt', {
            cache: 'no-store', redirect: 'error', signal: controller.signal
        });
        if (!response.ok) return;
        const version = (await response.text()).trim();
        // Ignore sign-in pages and partial deployments.
        if (!/^[a-f0-9]{32}$/.test(version)) return;
        if (current && version !== current) {
            postMessage('update');
            close();
        }
    } catch {
        // Retry after a network interruption or a sleeping workspace.
    } finally {
        clearTimeout(timeout);
        checking = false;
    }
}
onmessage = check;
setInterval(check, 30000);
check();
