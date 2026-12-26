// Nur im sichtbaren Einsatzmodus. Der Browser kann die Sperre jederzeit zurücknehmen.
export class VehicleRadio extends HTMLElement {
    connectedCallback() {
        this.events = new AbortController();
        const options = { signal: this.events.signal };
        document.addEventListener("visibilitychange", () => this.update(), options);
        window.addEventListener("pagehide", () => this.stop(), options);
        window.addEventListener("pageshow", () => this.update(), options);
        this.addEventListener("click", () => this.update(), options);
        this.update();
    }
    disconnectedCallback() {
        this.events.abort();
        this.stop();
    }
    label(on) {
        const label = this.querySelector("[data-awake]");
        if (label) label.textContent = on ? "Bildschirm bleibt an" : "Automatische Displaysperre möglich";
    }
    stop() {
        this.pending = null;
        const lock = this.lock;
        this.lock = null;
        this.label(false);
        lock?.release().catch(() => {});
    }
    async update() {
        if (document.hidden || !this.isConnected) return this.stop();
        if (this.lock || this.pending) return;
        const attempt = this.pending = {};
        try {
            const lock = await navigator.wakeLock.request("screen");
            if (this.pending !== attempt || document.hidden || !this.isConnected || lock.released) {
                await lock.release();
                return;
            }
            this.lock = lock;
            lock.addEventListener("release", () => {
                if (this.lock === lock) { this.lock = null; this.label(false); }
            }, { once: true });
            this.label(true);
        } catch { if (!this.lock) this.label(false); }
        finally { if (this.pending === attempt) this.pending = null; }
    }
}
customElements.define("ctm-radio", VehicleRadio);
