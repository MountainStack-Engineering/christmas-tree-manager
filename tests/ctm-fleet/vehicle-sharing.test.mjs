import assert from "node:assert/strict";
import test from "node:test";
import { connect } from "../../src/ChristmasTreeManager/wwwroot/js/vehicle-sharing.js";

function device(t, response = null) {
    const button = { setAttribute() {} }, status = {};
    const calls = [], requests = [];
    globalThis.window = Object.assign(new EventTarget(), { isSecureContext: true });
    globalThis.document = Object.assign(new EventTarget(), { hidden: false });
    globalThis.MutationObserver = class { observe() {} disconnect() {} };
    Object.defineProperty(globalThis, "navigator", { configurable: true, value: {
        geolocation: { getCurrentPosition(ok, fail) { requests.push({ ok, fail }); } }
    } });
    const connection = connect({
        querySelector(selector) { return selector === "button" ? button : status; }
    }, {
        async invokeMethodAsync(...args) { calls.push(args); return response; }
    });
    t.after(() => connection.dispose());
    return { button, calls, requests, status };
}

const sample = { timestamp: 12345, coords: { latitude: 47.86, longitude: 12.64, accuracy: 10 } };

test("Erst nach Freigabe melden und bei manuellem Stopp die Sitzung beenden", async t => {
    const { button, calls, requests } = device(t);
    assert.deepEqual(requests, []);
    assert.deepEqual(calls, []);
    await button.onclick();
    await requests[0].ok(sample);
    await button.onclick();
    assert.deepEqual(calls, [["Begin", 1], ["Report", 1, 47.86, 12.64, 10, 12345], ["End", 1]]);
});

for (const event of ["visibilitychange", "pagehide", "offline"]) {
    test(event + " beendet die Freigabe, verspätete GPS-Antworten bleiben verworfen", async t => {
        const { button, calls, requests } = device(t);
        await button.onclick();
        document.hidden = event === "visibilitychange";
        (document.hidden ? document : window).dispatchEvent(new Event(event));
        document.hidden = false;
        document.dispatchEvent(new Event("visibilitychange"));
        assert.equal(requests.length, 1);
        await button.onclick();
        await requests[0].ok(sample);
        assert.deepEqual(calls, [["Begin", 1], ["End", 1], ["Begin", 2]]);
    });
}

test("Browser verweigert Standortzugriff", async t => {
    const { button, calls, requests } = device(t);
    await button.onclick();
    requests[0].fail({ code: 1 });
    assert.deepEqual(calls, [["Begin", 1], ["End", 1]]);
    assert.equal(button.textContent, "Standort teilen");
});

test("Entzogenes Tourrecht stoppt die Übermittlung", async t => {
    const { button, calls, requests, status } = device(t, "Ende: Zugang abgelaufen");
    await button.onclick();
    await requests[0].ok(sample);
    assert.deepEqual(calls.at(-1), ["End", 1]);
    assert.equal(status.textContent, "Ende: Zugang abgelaufen");
});
