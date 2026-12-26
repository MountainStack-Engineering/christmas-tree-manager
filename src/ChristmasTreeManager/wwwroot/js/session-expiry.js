// The remaining lifetime comes from the server. An idle tab can reach the login
// page even if its Blazor circuit disconnected while the device was asleep.
class CtmSession extends HTMLElement {
    connectedCallback() {
        this.until = Date.now() + Number(this.dataset.remaining);
        document.addEventListener("visibilitychange", this.check);
        window.addEventListener("pageshow", this.check);
        this.check();
    }

    check = () => {
        clearTimeout(this.timer);
        const remaining = this.until - Date.now();
        if (!this.isConnected || !Number.isFinite(remaining)) return;
        if (remaining > 0) {
            this.timer = setTimeout(this.check, remaining);
        } else {
            window.location.replace(new URL(this.dataset.login, document.baseURI).href);
        }
    };

    disconnectedCallback() {
        clearTimeout(this.timer);
        document.removeEventListener("visibilitychange", this.check);
        window.removeEventListener("pageshow", this.check);
    }
}

customElements.define("ctm-session", CtmSession);
