import assert from "node:assert/strict";
import test from "node:test";

let Stand;
globalThis.HTMLElement = class { isConnected = true; };
globalThis.customElements = { define(name, type) { if (name === "ctm-share-stand") Stand = type; } };
globalThis.Image = class { width = 300; height = 200; async decode() {} };
await import("../../src/ChristmasTreeManager/wwwroot/js/share-stand.js");

function preview(navigator) {
    const texts = [];
    const colors = new Map();
    const ctx = {
        fillText(value) { texts.push(value); colors.set(value, this.fillStyle); },
        measureText() { return { width: 100 }; },
        fillRect() {}, beginPath() {}, moveTo() {}, lineTo() {}, bezierCurveTo() {}, roundRect() {}, fill() {}, drawImage() {}
    };
    const canvas = {
        getContext: () => ctx,
        toBlob: callback => callback(new Blob(["test"], { type: "image/png" }))
    };
    globalThis.document = { baseURI: "https://ctm.example/", fonts: { load() {} }, createElement: () => canvas };
    globalThis.window = {};
    Object.defineProperty(globalThis, "navigator", { value: navigator, configurable: true });
    const link = { hidden: true, download: "Stand.png", removeAttribute() {} };
    const nodes = {
        img: { hidden: true, removeAttribute() {} }, a: link, '[role="status"]': {},
        "[data-close]": {}, "[data-share]": { hidden: true }, "[data-copy]": { hidden: true }
    };
    const dialog = {
        querySelector: key => nodes[key],
        showModal() { this.open = true; },
        close() { this.open = false; this.onclose(); }
    };
    const stand = new Stand();
    stand.querySelector = () => dialog;
    stand.dataset = { stamp: "26.12.2026 · 14:30 Uhr", year: "2027", pickups: "1", trees: "2",
        revenue: "12,50 €", donations: "6,50 €", customer: "Vertraulich" };
    return { stand, dialog, canvas, texts, colors, link, share: nodes["[data-share]"], status: nodes['[role="status"]'] };
}

test("Vorschau enthält nur Summen und Kampagnendaten. Teilen übergibt nach Klick genau ein PNG", async () => {
    const sent = [];
    const view = preview({ canShare: ({ files }) => files.length === 1, share: data => sent.push(data) });
    await view.stand.openPreview();
    assert.equal(view.canvas.width, 1080);
    assert.equal(view.canvas.height, 1350);
    for (const value of ["2027", "1", "Anmeldung", "2", "Bäume", "12,50 €", "6,50 €"]) assert.ok(view.texts.includes(value));
    for (const value of ["2027", "12,50 €", "6,50 €"]) assert.equal(view.colors.get(value), "#fad512");
    assert.ok(!view.texts.join(" ").includes("Vertraulich"));
    assert.equal(sent.length, 0);
    assert.equal(view.share.hidden, false);
    await view.share.onclick();
    assert.equal(sent.length, 1);
    assert.deepEqual(Object.keys(sent[0]), ["files"]);
    assert.equal(sent[0].files[0].type, "image/png");
    assert.equal(sent[0].files[0].name, view.link.download);
    view.dialog.close();
    assert.equal(view.stand.url, null);
});

test("Abbrechen bleibt ohne Fehlermeldung. Bei einem Fehler bleibt das PNG verfügbar", async () => {
    let name = "AbortError";
    const view = preview({ canShare: () => true, share: async () => { throw new DOMException("Test", name); } });
    await view.stand.openPreview();
    const before = view.status.textContent;
    await view.share.onclick();
    assert.equal(view.status.textContent, before);
    name = "NotAllowedError";
    await view.share.onclick();
    assert.match(view.status.textContent, /PNG speichern/);
    assert.equal(view.link.hidden, false);
    view.dialog.close();
});

test("Ohne Dateifreigabe bleibt das PNG herunterladbar", async () => {
    const view = preview({ canShare: () => false, share: () => assert.fail() });
    await view.stand.openPreview();
    assert.ok(view.share.hidden);
    assert.equal(view.link.hidden, false);
    assert.match(view.link.href, /^blob:/);
    view.dialog.close();
});
