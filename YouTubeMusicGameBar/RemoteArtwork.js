(() => {
    'use strict';
    if (window.top !== window || location.origin !== 'https://music.youtube.com') return null;
    const metadata = navigator.mediaSession?.metadata;
    if (!metadata || !metadata.title || /^youtube music$/i.test(metadata.title.trim())) return null;
    const allowed = new Set(['lh3.googleusercontent.com', 'lh3.ggpht.com', 'i.ytimg.com', 'img.youtube.com']);
    const artwork = Array.from(metadata.artwork || []).flatMap(image => {
        try {
            const url = new URL(image.src);
            if (url.protocol !== 'https:' || url.port || url.username || url.password || !allowed.has(url.hostname)) return [];
            const pixels = Math.max(0, ...String(image.sizes || '').split(/\s+/).map(size => {
                const [width, height] = size.split('x').map(Number);
                return Number.isFinite(width * height) ? width * height : 0;
            }));
            return [{ url: url.href, pixels }];
        } catch { return []; }
    }).sort((left, right) => right.pixels - left.pixels)[0];
    if (!artwork) return null;
    return {
        title: metadata.title,
        artist: metadata.artist || '',
        artworkUrl: artwork.url,
    };
})();
