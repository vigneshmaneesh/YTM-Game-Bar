(() => {
    'use strict';
    if (window.top !== window || location.origin !== 'https://music.youtube.com') return;
    if (window.__ytmPlaybackObserverInstalled) return;
    window.__ytmPlaybackObserverInstalled = true;

    let lastActive;
    function report(force = false) {
        // paused remains false during buffering, silence and player mute. Do not
        // use volume, readyState or audible output as a substitute for intent.
        const active = Array.from(document.querySelectorAll('video, audio'))
            .some(media => !media.paused && !media.ended && !media.error);
        if (force || active !== lastActive) {
            window.chrome.webview.postMessage({ type: 'ytm-playback-state', active });
            lastActive = active;
        }
    }

    // Capture handles non-bubbling media events, including replacement players
    // during YouTube's same-document navigation. No polling or DOM-wide observer.
    for (const name of ['play', 'playing', 'pause', 'ended', 'emptied', 'waiting', 'stalled', 'error']) {
        document.addEventListener(name, event => {
            if (event.target instanceof HTMLMediaElement) report();
        }, true);
    }
    document.addEventListener('DOMContentLoaded', () => report(true), { once: true });
    document.addEventListener('visibilitychange', () => report(true));
    window.addEventListener('pageshow', () => report(true));
    window.addEventListener('pagehide', () => {
        lastActive = false;
        window.chrome.webview.postMessage({ type: 'ytm-playback-state', active: false });
    });
    window.chrome.webview.addEventListener('message', event => {
        if (event.data === 'ytm-request-playback-state') report(true);
    });
    report(true);
})();
