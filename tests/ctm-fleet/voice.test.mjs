import assert from "node:assert/strict";
import test from "node:test";
import { connect } from "../../src/ChristmasTreeManager/wwwroot/js/voice.js";

async function microphone(t) {
    const calls = [], sent = [], port = {};
    let stopped = false, terminated = false, worker;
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
    globalThis.Worker = class {
        constructor() { worker = this; }
        postMessage(data) { sent.push(data); }
        terminate() { terminated = true; }
    };
    const button = { querySelector: () => ({}), setAttribute() {} };
    const root = { isConnected:true, setAttribute() {}, removeAttribute() {},
        querySelector: key => key === "[data-mic]" ? button : {} };
    const handle = connect(root, { async invokeMethodAsync(...args) {
        calls.push(args);
        if (args[0] === "Receive") return { prompt:"Weiter", saved:true };
    } });
    t.after(() => handle.dispose());
    await button.onclick();
    const blocks = (count, volume = 0) => {
        for (let i = 0; i < count; i++) port.onmessage({ data:new Float32Array(512).fill(volume) });
    };
    return { blocks, calls, sent, reply:data => worker.onmessage({ data }),
        closed:() => stopped && terminated, stop:() => button.onclick() };
}

test("Diktat während des Modellstarts bleibt lokal, kurze Pausen trennen den Satz nicht", async t => {
    const mic = await microphone(t);
    mic.blocks(10, .007);
    mic.blocks(16);
    mic.blocks(8, .007);
    mic.blocks(24);
    assert.deepEqual(mic.sent, ["prepare"]);
    await mic.reply({ ready:true });
    assert.equal(mic.sent.length, 2);
    assert.ok(mic.sent[1] instanceof Float32Array);
    mic.blocks(8, .02);
    mic.blocks(24);
    assert.equal(mic.sent.length, 2);
    await mic.reply({ text:"Erster Satz" });
    assert.equal(mic.sent.length, 3);
    await mic.reply({ text:"Zweiter Satz" });
    assert.deepEqual(mic.calls, [["Begin",1], ["Receive",1,1,"Erster Satz"], ["Receive",1,2,"Zweiter Satz"]]);
});

test("Bei Stopp und Tabwechsel werden Aufnahme, Warteschlange und verspätete Ergebnisse verworfen", async t => {
    for (const hidden of [false, true]) {
        const mic = await microphone(t);
        await mic.reply({ ready:true });
        mic.blocks(2, .03);
        mic.blocks(30);
        assert.equal(mic.sent.length, 1);
        for (let i = 0; i < 2; i++) { mic.blocks(12, .02); mic.blocks(24); }
        assert.equal(mic.sent.length, 2);
        if (hidden) {
            document.hidden = true;
            document.dispatchEvent(new Event("visibilitychange"));
        } else mic.stop();
        await mic.reply({ text:"Verspätet" });
        assert.ok(mic.closed());
        assert.deepEqual(mic.calls, [["Begin",1], ["End",1]]);
        assert.equal(mic.sent.length, 2);
    }
});
