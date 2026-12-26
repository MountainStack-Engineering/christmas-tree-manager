import assert from "node:assert/strict";
import test from "node:test";

let Session;
globalThis.HTMLElement = class { isConnected = true; };
globalThis.customElements = { define(name, type) { if (name === "ctm-session") Session = type; } };
await import("../../src/ChristmasTreeManager/wwwroot/js/session-expiry.js");

test("Nach dem Aufwachen mit abgelaufener Sitzung zur aktuellen Seite zurückkehren", t => {
    const urls = [];
    globalThis.document = Object.assign(new EventTarget(), { baseURI: "https://ctm.example/" });
    globalThis.window = Object.assign(new EventTarget(), { location: { replace: url => urls.push(url) } });
    let time = 0;
    t.mock.method(Date, "now", () => time);
    const session = new Session();
    session.dataset = { remaining: "5000", login: "login?info=expired" };
    session.connectedCallback();
    time = 4000;
    document.dispatchEvent(new Event("visibilitychange"));
    assert.deepEqual(urls, []);
    session.dataset.login += "&redirectUrl=sammeltag";
    time = 5001;
    window.dispatchEvent(new Event("pageshow"));
    assert.deepEqual(urls, ["https://ctm.example/login?info=expired&redirectUrl=sammeltag"]);
    session.disconnectedCallback();
    document.dispatchEvent(new Event("visibilitychange"));
    assert.equal(urls.length, 1);
});
