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

    // Now-playing notice for the host's Game Bar notification. It is read
    // from the page's own Media Session (the same title and artist Windows
    // shows), only when a track starts playing, and only once per track.
    // Ads also publish Media Session metadata, so nothing is reported while
    // the player marks an ad. Nothing here changes the Media Session.
    const TEXT_LIMIT = 200;
    let lastTrackKey;
    let trackRecheck;
    function clean(value) {
        return typeof value === 'string'
            ? value.replace(/[\u0000-\u001f\u007f]+/g, ' ').replace(/\s+/g, ' ').trim().slice(0, TEXT_LIMIT)
            : '';
    }
    function largestArtwork(artwork) {
        let best = '';
        let bestArea = -1;
        for (const image of Array.isArray(artwork) ? artwork : []) {
            const src = image && typeof image.src === 'string' ? image.src : '';
            if (!src.startsWith('https://') || src.length > 1000) continue;
            const size = /^(\d+)x(\d+)/.exec(typeof image.sizes === 'string' ? image.sizes : '');
            const area = size ? Number(size[1]) * Number(size[2]) : 0;
            if (area > bestArea) { best = src; bestArea = area; }
        }
        return best;
    }
    function reportTrack() {
        try {
            if (document.querySelector('.html5-video-player.ad-showing')) return;
            const metadata = navigator.mediaSession && navigator.mediaSession.metadata;
            const title = clean(metadata && metadata.title);
            if (!title) return;
            const artist = clean(metadata.artist);
            const key = title + '\u0000' + artist;
            if (key === lastTrackKey) return;
            lastTrackKey = key;
            window.chrome.webview.postMessage({
                type: 'ytm-now-playing', title, artist, artwork: largestArtwork(metadata.artwork)
            });
        } catch (_) {
            // A notice is optional; never disturb the page or the state bridge.
        }
    }
    function onTrackPlaying() {
        reportTrack();
        // The metadata can trail the first 'playing' event by a moment; one
        // delayed re-read covers that without polling.
        clearTimeout(trackRecheck);
        trackRecheck = setTimeout(reportTrack, 1500);
    }

    // Capture handles non-bubbling media events, including replacement players
    // during YouTube's same-document navigation. No polling or DOM-wide observer.
    for (const name of ['play', 'playing', 'pause', 'ended', 'emptied', 'waiting', 'stalled', 'error']) {
        document.addEventListener(name, event => {
            if (!(event.target instanceof HTMLMediaElement)) return;
            report();
            if (name === 'playing') onTrackPlaying();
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
