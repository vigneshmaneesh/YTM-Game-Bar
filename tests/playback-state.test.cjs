const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const script = fs.readFileSync(path.join(__dirname, '../YouTubeMusicGameBar/PlaybackState.js'), 'utf8');

function fixture({ origin = 'https://music.youtube.com', frame = false } = {}) {
    const messages = [];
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
            postMessage: message => messages.push(JSON.parse(JSON.stringify(message))),
            addEventListener: on
        } }
    };
    window.top = frame ? {} : window;
    const context = vm.createContext({
        window, location: { origin }, HTMLMediaElement,
        navigator: { mediaSession },
        document: { querySelectorAll: () => media, addEventListener: on }
    });
    const run = () => vm.runInContext(script, context);
    run();
    return {
        messages, media, mediaSession, run,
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
