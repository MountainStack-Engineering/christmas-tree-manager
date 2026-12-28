import assert from "node:assert/strict";
import test from "node:test";
import { connect } from "../../src/ChristmasTreeManager/wwwroot/js/voice.js";

async function microphone(t) {
    const calls = [], sent = [], port = {};
    let stopped = false, resolve;
    const track = { stop() { stopped = true; } };
    const stream = { getTracks: () => [track], getAudioTracks: () => [track] };
    Object.defineProperty(globalThis, "navigator", {
        value: { mediaDevices: { getUserMedia: async () => stream } }, configurable:true
    });
    globalThis.document = Object.assign(new EventTarget(), { hidden:false });
    globalThis.MutationObserver = class { observe() {} disconnect() {} };
    globalThis.AudioWorkletNode = class { port = port; connect() {} disconnect() {} };
    globalThis.window = Object.assign(new EventTarget(), { isSecureContext:true, AudioWorkletNode });
    globalThis.AudioContext = class {
        sampleRate = 16000;
        audioWorklet = { addModule: async () => {} };
        async resume() {}
        async close() {}
        createMediaStreamSource() { return { connect: node => node, disconnect() {} }; }
    };
    globalThis.DotNet = { createJSStreamReference: pcm => pcm };
    const state = {};
    const button = { querySelector: () => ({}), setAttribute() {} };
    const root = { isConnected:true, setAttribute() {}, removeAttribute() {},
        querySelector: key => key === "[data-mic]" ? button : key === "[data-state]" ? state : {} };
    const handle = connect(root, { async invokeMethodAsync(...args) {
        calls.push(args.slice(0, 3));
        if (args[0] === "Receive") {
            sent.push(args[3]);
            return new Promise(done => { resolve = done; });
        }
    } });
    t.after(() => handle.dispose());
    await button.onclick();
    const blocks = (count, volume = 0) => {
        for (let i = 0; i < count; i++) port.onmessage({ data:new Float32Array(512).fill(volume) });
    };
    return { state, blocks, calls, sent, reply:async answer => {
        resolve(answer);
        await new Promise(done => setImmediate(done));
    }, closed:() => stopped, stop:() => button.onclick() };
}

test("PCM16 erst nach einer Pause, Folgesätze werden der Reihe nach übertragen", async t => {
    const mic = await microphone(t);
    assert.equal(mic.state.textContent, "Ich höre zu");
    mic.blocks(10, .007);
    mic.blocks(34);
    mic.blocks(8, .007);
    assert.equal(mic.sent.length, 0);
    mic.blocks(40);
    assert.equal(mic.sent.length, 1);
    assert.ok(mic.sent[0] instanceof Uint8Array);
    assert.equal(mic.sent[0].length, (10 + 34 + 8 + 10) * 1024);
    assert.equal(new DataView(mic.sent[0].buffer).getInt16(0,true), 229);
    mic.blocks(8, .02);
    mic.blocks(40);
    assert.equal(mic.sent.length, 1);
    await mic.reply({ prompt:"Weiter", saved:true });
    assert.equal(mic.sent.length, 2);
    await mic.reply({ prompt:"Weiter", saved:true });
    assert.deepEqual(mic.calls, [["Begin",1], ["Receive",1,1], ["Receive",1,2]]);
});

test("Bei Cloud-Fehler wird die Warteschlange ohne Wiederholung verworfen", async t => {
    const mic = await microphone(t);
    for (let i = 0; i < 2; i++) { mic.blocks(10, .021); mic.blocks(40); }
    await mic.reply({ stop:true, prompt:"Kontingent erschöpft" });
    assert.ok(mic.closed());
    assert.equal(mic.sent.length, 1);
    assert.deepEqual(mic.calls.at(-1), ["End",1]);
});

test("Gleichmäßiges Hintergrundgeräusch wird weder diktiert noch mit ganzen Anmeldungen verkettet", async t => {
    const mic = await microphone(t);
    const room = count => {
        for (let i = 0; i < count; i++) mic.blocks(1, .007 + (i % 3) * .0003);
    };
    room(80);
    assert.equal(mic.sent.length, 0);
    for (let i = 1; i <= 2; i++) {
        mic.blocks(10, .032);
        room(45);
        assert.equal(mic.sent.length, i);
        assert.ok(mic.sent[i - 1].length <= 34 * 1024);
        await mic.reply({ text:"Satz " + i });
    }
});

test("Auch ein leises Diktat mit deutlichem Abstand zum Grundrauschen wird verarbeitet", async t => {
    const mic = await microphone(t);
    mic.blocks(32, .0002);
    mic.blocks(12, .002);
    mic.blocks(40, .0002);
    assert.equal(mic.sent.length, 1);
});

test("Bei Stopp und Tabwechsel werden Aufnahme, Warteschlange und verspätete Ergebnisse verworfen", async t => {
    for (const hidden of [false, true]) {
        const mic = await microphone(t);
        mic.blocks(2, .03);
        mic.blocks(40);
        assert.equal(mic.sent.length, 0);
        for (let i = 0; i < 2; i++) { mic.blocks(12, .02); mic.blocks(40); }
        assert.equal(mic.sent.length, 1);
        if (hidden) {
            document.hidden = true;
            document.dispatchEvent(new Event("visibilitychange"));
        } else mic.stop();
        await mic.reply({ text:"Verspätet" });
        assert.ok(mic.closed());
        assert.deepEqual(mic.calls, [["Begin",1], ["Receive",1,1], ["End",1]]);
        assert.equal(mic.sent.length, 1);
    }
});
