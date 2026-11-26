async function watchExit() {
    if (readingExit || fullCheckRunning || !navigator.onLine) return;
    readingExit = true;
    const revision = networkRevision;
    try {
        const response = await fetch('https://claude.ai/cdn-cgi/trace', {
            cache:'no-store', credentials:'omit', referrerPolicy:'no-referrer', signal:AbortSignal.timeout(8000)
        });
        if (revision !== networkRevision) return;
        showConnection('online');
        if (!response.ok) return;
        const text = await response.text();
        const match = /^ip=([\da-f:.]+)\s*$/im.exec(text);
        const ip = match && match[1].toLowerCase();
        if (!ip || revision !== networkRevision) return;
        if (ip !== observedExit) {
            observedExit = ip;
            if (webview) webview.postMessage('exitChanged');
        }
    } catch (e) { if (revision === networkRevision) showConnection('uncertain'); }
    finally { readingExit = false; }
}
