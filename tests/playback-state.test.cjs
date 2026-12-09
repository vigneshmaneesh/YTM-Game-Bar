const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const script = fs.readFileSync(path.join(__dirname, '../YouTubeMusicGameBar/PlaybackState.js'), 'utf8');

function fixture({ origin = 'https://music.youtube.com', frame = false } = {}) {
    const allMessages = [];
    const listeners = new Map();
    const media = [];
    const on = (name, fn) => {
        if (!listeners.has(name)) listeners.set(name, []);
        listeners.get(name).push(fn);
    };
    class HTMLMediaElement {
        constructor() { this.paused = true; this.ended = false; this.error = null; }
    }
    const mediaSession = { metadata: { title: 'Test song' }, playbackState: 'playing' };
    const window = {
        addEventListener: on,
        chrome: { webview: {
            postMessage: message => allMessages.push(JSON.parse(JSON.stringify(message))),
            addEventListener: on
        } }
    };
    window.top = frame ? {} : window;
    const player = { adShowing: false };
    const timers = [];
    const context = vm.createContext({
        window, location: { origin }, HTMLMediaElement,
        navigator: { mediaSession },
        setTimeout: fn => { timers.push(fn); return timers.length; },
        clearTimeout: id => { if (id) timers[id - 1] = null; },
        document: {
            querySelectorAll: () => media,
            querySelector: selector => selector === '.html5-video-player.ad-showing' && player.adShowing ? {} : null,
            addEventListener: on
        }
    });
    const run = () => vm.runInContext(script, context);
    run();
    // The state tests look only at playback-state messages; now-playing
    // notices are checked separately below.
    const messages = new Proxy(allMessages, {
        get(target, key) {
            const state = target.filter(m => m.type === 'ytm-playback-state');
            const value = state[key];
            return typeof value === 'function' ? value.bind(state) : value;
        }
    });
    return {
        messages, allMessages, media, mediaSession, run, player,
        notices: () => allMessages.filter(m => m.type === 'ytm-now-playing'),
        runTimers: () => { const due = timers.splice(0); due.forEach(fn => fn && fn()); },
        emit: (name, target = media[0], data) => (listeners.get(name) || []).forEach(fn => fn({ target, data })),
        add: () => { const element = new HTMLMediaElement(); media.push(element); return element; },
        active: () => messages.at(-1)?.active
    };
}

test('initially idle; play and pause produce correct state', () => {
    const f = fixture();
    assert.equal(f.active(), false);
    const player = f.add();
    player.paused = false; f.emit('play');
    assert.equal(f.active(), true);
    player.paused = true; f.emit('pause');
    assert.equal(f.active(), false);
});

test('buffering, silence, mute and hidden overlay keep playback active', () => {
    const f = fixture();
    const player = f.add(); player.paused = false; f.emit('play');
    player.muted = true; player.volume = 0; player.readyState = 0;
    f.emit('waiting'); f.emit('stalled'); f.emit('visibilitychange');
    assert.equal(f.active(), true);
});

test('replacement player and multiple media elements are handled', () => {
    const f = fixture();
    const old = f.add(); old.paused = false; f.emit('play');
    old.ended = true; f.emit('ended'); assert.equal(f.active(), false);
    f.media.length = 0;
    const next = f.add(); next.paused = false; f.emit('playing', next);
    const paused = f.add(); f.emit('pause', paused);
    assert.equal(f.active(), true);
});

test('fatal player error reports inactive, then recovery reports active', () => {
    const f = fixture();
    const player = f.add(); player.paused = false; f.emit('play');
    player.error = { code: 3 }; f.emit('error'); assert.equal(f.active(), false);
    player.error = null; f.emit('playing'); assert.equal(f.active(), true);
});

test('deduplicates events; explicit host query forces a fresh snapshot', () => {
    const f = fixture(); const player = f.add();
    player.paused = false; f.emit('play');
    const count = f.messages.length;
    for (let i = 0; i < 100; i++) f.emit('playing');
    assert.equal(f.messages.length, count);
    f.emit('message', undefined, 'unrelated'); assert.equal(f.messages.length, count);
    f.emit('message', undefined, 'ytm-request-playback-state');
    assert.equal(f.messages.length, count + 1);
});

test('page teardown releases state and pageshow resynchronizes', () => {
    const f = fixture(); const player = f.add();
    player.paused = false; f.emit('play'); f.emit('pagehide');
    assert.equal(f.active(), false);
    f.emit('pageshow'); assert.equal(f.active(), true);
});

test('ignores events from non-media elements', () => {
    const f = fixture(); const count = f.messages.length;
    f.emit('play', {}); assert.equal(f.messages.length, count);
});

test('never installs on sign-in pages, other origins, HTTP or child frames', () => {
    for (const origin of ['https://accounts.google.com', 'http://music.youtube.com',
        'https://music.youtube.com.evil.test', 'https://music.youtube.com:444']) {
        assert.equal(fixture({ origin }).messages.length, 0);
    }
    assert.equal(fixture({ frame: true }).messages.length, 0);
});

test('duplicate installation adds no listeners and does not modify the native media session', () => {
    const f = fixture();
    const original = JSON.stringify(f.mediaSession);
    f.run(); assert.equal(f.messages.length, 1);
    const player = f.add(); player.paused = false; f.emit('play');
    assert.equal(f.messages.length, 2);
    assert.equal(JSON.stringify(f.mediaSession), original);
    assert.deepEqual(Object.keys(f.messages.at(-1)).sort(), ['active', 'type']);
});

test('reports a now-playing notice once per track when a track starts playing', () => {
    const f = fixture(); const player = f.add();
    f.mediaSession.metadata = { title: 'Song A', artist: 'Artist A', artwork: [] };
    player.paused = false; f.emit('play');
    assert.equal(f.notices().length, 0, 'play alone does not announce');
    f.emit('playing'); f.emit('playing'); f.runTimers();
    assert.deepEqual(f.notices(), [{ type: 'ytm-now-playing', title: 'Song A', artist: 'Artist A', artwork: '' }]);
    f.mediaSession.metadata = { title: 'Song B', artist: 'Artist B', artwork: [] };
    f.emit('playing');
    assert.equal(f.notices().length, 2);
    assert.equal(f.notices()[1].title, 'Song B');
});

test('never announces ads or tracks without a title', () => {
    const f = fixture(); const player = f.add(); player.paused = false;
    f.player.adShowing = true;
    f.mediaSession.metadata = { title: 'TV ad', artist: 'Advertiser', artwork: [] };
    f.emit('playing'); f.runTimers();
    assert.equal(f.notices().length, 0);
    f.player.adShowing = false;
    f.mediaSession.metadata = { title: '   ', artist: 'Nobody', artwork: [] };
    f.emit('playing');
    f.mediaSession.metadata = null;
    f.emit('playing');
    assert.equal(f.notices().length, 0);
    f.mediaSession.metadata = { title: 'Real song', artist: 'Band', artwork: [] };
    f.emit('playing');
    assert.equal(f.notices().length, 1);
});

test('re-reads metadata that arrives after the playing event', () => {
    const f = fixture(); const player = f.add(); player.paused = false;
    f.mediaSession.metadata = null;
    f.emit('playing');
    assert.equal(f.notices().length, 0);
    f.mediaSession.metadata = { title: 'Late song', artist: 'Slow label', artwork: [] };
    f.runTimers();
    assert.equal(f.notices().length, 1);
    assert.equal(f.notices()[0].title, 'Late song');
});

test('cleans text, caps its length and picks the largest https artwork', () => {
    const f = fixture(); const player = f.add(); player.paused = false;
    f.mediaSession.metadata = {
        title: '  Tab\tand\nnew  line\u0000 ' + 'x'.repeat(400),
        artist: 'Artist',
        artwork: [
            { src: 'https://lh3.googleusercontent.com/small', sizes: '60x60' },
            { src: 'http://insecure.example/huge', sizes: '2000x2000' },
            { src: 'https://lh3.googleusercontent.com/large', sizes: '544x544' },
            { src: 'https://lh3.googleusercontent.com/medium', sizes: '226x226' }
        ]
    };
    f.emit('playing');
    const [notice] = f.notices();
    assert.ok(notice.title.startsWith('Tab and new line x'));
    assert.equal(notice.title.length, 200);
    assert.equal(notice.artwork, 'https://lh3.googleusercontent.com/large');
});

test('now-playing failures never break the playback-state bridge', () => {
    const f = fixture(); const player = f.add(); player.paused = false;
    Object.defineProperty(f.mediaSession, 'metadata', { get() { throw new Error('boom'); } });
    f.emit('playing');
    assert.equal(f.active(), true);
    assert.equal(f.notices().length, 0);
});
