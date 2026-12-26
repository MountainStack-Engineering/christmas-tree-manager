import assert from "node:assert/strict";
import test from "node:test";

globalThis.HTMLElement = EventTarget;
globalThis.customElements = { define() {} };
const { VehicleRadio } = await import("../../src/ChristmasTreeManager/wwwroot/js/vehicle-awake.js");

test("Wachhalten endet beim Wechsel in den Hintergrund und nach dem Abmelden", async () => {
    globalThis.document = Object.assign(new EventTarget(), { hidden:false });
    globalThis.window = new EventTarget();
    let released = 0;
    const wakeLock = { request: async () => Object.assign(new EventTarget(), { release: async () => { released++; } }) };
    Object.defineProperty(globalThis, "navigator", { value:{ wakeLock }, configurable:true });
    const label = {};
    const radio = Object.assign(new VehicleRadio(), { isConnected:true, querySelector: () => label });
    radio.connectedCallback();
    await Promise.resolve();
    assert.equal(label.textContent, "Bildschirm bleibt an");
    document.hidden = true;
    document.dispatchEvent(new Event("visibilitychange"));
    assert.equal(released, 1);
    document.hidden = false;
    document.dispatchEvent(new Event("visibilitychange"));
    radio.disconnectedCallback();
    await Promise.resolve();
    assert.equal(released, 2);
    assert.equal(radio.lock, null);
    wakeLock.request = async () => { throw Error("not allowed"); };
    radio.connectedCallback();
    await Promise.resolve();
    assert.match(label.textContent, /Displaysperre möglich/);
    radio.disconnectedCallback();
});
