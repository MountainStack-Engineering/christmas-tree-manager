// Lokale Bedienung auch bei kurzzeitig unterbrochener Blazor-Verbindung.
class CollectionDisplay extends HTMLElement {
    connectedCallback() {
        // Blazor fügt die Kinder erst nach dem Einhängen dieses Elements ein.
        queueMicrotask(() => { if (this.isConnected && !this.disconnect) this.connect(); });
    }
    connect() {
        const events = new AbortController();
        const options = {signal: events.signal};
        const screen = this.querySelector(".fleet-screen");
        const clock = new Intl.DateTimeFormat("de-DE", { timeZone:"Europe/Berlin", timeStyle:"medium" });
        let pageSize = 1, paused = false, changeAt = 0, lastUpdate = Date.now();
        const list = () => this.querySelector(".fleet-list");
        const wall = () => this.hasAttribute("data-wall");
        const schedule = () => changeAt = Date.now() + 12000;
        const showPage = () => {
            const rows = list(), pages = this.querySelector(".fleet-pages");
            if (!pages || !rows?.firstElementChild) return;
            const start = Math.round(rows.scrollTop / rows.firstElementChild.offsetHeight);
            const end = Math.min(start + pageSize, rows.childElementCount);
            pages.querySelector("span").textContent = (start + 1) + "–" + end + " / " + rows.childElementCount;
        };
        const pause = value => {
            paused = value;
            schedule();
            const auto = this.querySelector("[data-auto]");
            if (auto) {
                auto.setAttribute("aria-label", paused ? "Automatischen Wechsel starten" : "Automatischen Wechsel pausieren");
                auto.toggleAttribute("data-paused", paused);
            }
        };
        const measure = () => {
            const rows = list(), pages = this.querySelector(".fleet-pages");
            if (!rows || !pages) return;
            const height = rows.parentElement.clientHeight - rows.previousElementSibling.offsetHeight;
            const min = parseFloat(getComputedStyle(rows).fontSize) * 4.65;
            const stacked = getComputedStyle(this.querySelector(".fleet-grid")).gridTemplateColumns.split(" ").length < 2;
            pages.hidden = stacked || rows.childElementCount * min <= height;
            rows.style.removeProperty("--row-height");
            if (!stacked) {
                pageSize = Math.max(1, Math.floor(rows.clientHeight / min));
                rows.style.setProperty("--row-height", Math.floor(rows.clientHeight / pageSize) + "px");
            }
            showPage();
        };
        const step = direction => {
            const rows = list();
            if (!rows?.firstElementChild || this.querySelector(".fleet-pages").hidden) return;
            const dy = pageSize * rows.firstElementChild.offsetHeight;
            const last = rows.scrollHeight - rows.clientHeight;
            const y = rows.scrollTop;
            rows.scrollTop = direction > 0 ? (y >= last - 1 ? 0 : y + dy) : (y < 1 ? last : y - dy);
            showPage();
        };
        const setWall = value => {
            this.toggleAttribute("data-wall", value);
            this.querySelectorAll(".fleet-vehicle a").forEach(a => a.inert = value);
            screen.setAttribute("aria-pressed", String(value));
            pause(!value);
            if (list()) list().scrollTop = 0;
            measure();
        };
        screen.addEventListener("click", async () => {
            if (wall()) {
                setWall(false);
                if (document.fullscreenElement === this) await document.exitFullscreen().catch(() => {});
            } else {
                setWall(true);
                // Bei fehlender Fullscreen-API bleibt die bildschirmfüllende CSS-Ansicht.
                try { await this.requestFullscreen(); } catch {}
            }
        }, options);
        document.addEventListener("fullscreenchange", () => setWall(document.fullscreenElement === this), options);
        document.addEventListener("keydown", event => {
            if (event.key === "Escape" && wall() && !document.fullscreenElement) setWall(false);
        }, options);
        this.addEventListener("click", event => {
            const button = event.target.closest("button");
            if (button?.hasAttribute("data-auto")) pause(!paused);
            if (button?.matches("[data-next], [data-prev]")) {
                pause(true);
                step(button.hasAttribute("data-next") ? 1 : -1);
            }
        }, options);
        this.addEventListener("scroll", event => {
            if (event.target === list()) { showPage(); schedule(); }
        }, {...options, capture:true, passive:true});
        const resize = new ResizeObserver(measure);
        let watched;
        const sync = () => {
            lastUpdate = Date.now();
            this.removeAttribute("data-lost");
            if (wall()) this.querySelectorAll(".fleet-vehicle a").forEach(a => a.inert = true);
            if (watched !== list()) {
                resize.disconnect();
                watched = list();
                if (watched) {
                    resize.observe(watched.parentElement);
                    pause(!wall());
                }
            }
            measure();
        };
        const observer = new MutationObserver(sync);
        observer.observe(this, {attributes:true, attributeFilter:["data-stamp"]});
        sync();
        const timer = setInterval(() => {
            const time = this.querySelector("time");
            if (time) time.textContent = clock.format(new Date());
            this.toggleAttribute("data-lost", Date.now() - lastUpdate > 30000);
            if (!paused && Date.now() >= changeAt && !list()?.contains(document.activeElement)) {
                step(1);
                schedule();
            }
        }, 1000);
        this.disconnect = () => { events.abort(); resize.disconnect(); observer.disconnect(); clearInterval(timer); };
    }
    disconnectedCallback() { this.disconnect?.(); this.disconnect = null; }
}
customElements.define("ctm-sammeltag", CollectionDisplay);
