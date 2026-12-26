export function connect(root, bridge) {
    const button = root.querySelector("button");
    const status = root.querySelector("[role=status]");
    let next = 0, active = 0, timer;
    function stop(message) {
        const id = active;
        active = 0;
        clearTimeout(timer);
        button.textContent = "Standort teilen";
        button.setAttribute("aria-pressed", "false");
        status.textContent = message;
        if (id) bridge.invokeMethodAsync("End", id).catch(() => {});
    }
    const leave = () => stop("Freigabe aus");
    const hidden = () => { if (document.hidden && active) stop("Seite verlassen. Zum Teilen erneut starten."); };
    const offline = () => { if (active) stop("Offline. Zum Teilen erneut starten."); };
    const failed = id => { if (id === active) stop("Verbindung unterbrochen. Freigabe aus."); };
    function poll(id) {
        if (active !== id) return;
        const retry = () => { if (active === id) timer = setTimeout(() => poll(id), 12000); };
        const onError = error => {
            if (active !== id) return;
            if (error.code === 1) return stop("Standortzugriff verweigert. Bitte im Browser erlauben.");
            status.textContent = "Kein GPS-Signal. Neuer Versuch folgt.";
            retry();
        };
        navigator.geolocation.getCurrentPosition(async position => {
            if (active !== id || document.hidden) return;
            const { latitude, longitude, accuracy } = position.coords;
            if (![latitude, longitude, accuracy].every(Number.isFinite)) return onError({code:2});
            try {
                const message = await bridge.invokeMethodAsync("Report", id, latitude, longitude,
                    accuracy, Math.trunc(position.timestamp));
                if (active !== id) return;
                if (message?.startsWith("Ende")) return stop(message);
                const time = new Date(position.timestamp).toLocaleTimeString("de-DE");
                status.textContent = message || "GPS geteilt · " + time + " · ±" + Math.ceil(accuracy) + " m";
                retry();
            } catch { failed(id); }
        }, onError, { enableHighAccuracy:true, maximumAge:5000, timeout:12000 });
    }
    button.onclick = async () => {
        if (active) return leave();
        const id = active = ++next;
        status.textContent = "Standort wird ermittelt …";
        button.textContent = "Freigabe beenden";
        button.setAttribute("aria-pressed", "true");
        try { await bridge.invokeMethodAsync("Begin", id); poll(id); }
        catch { failed(id); }
    };
    button.disabled = !window.isSecureContext || !navigator.geolocation;
    if (button.disabled) status.textContent = "Standortfreigabe erfordert HTTPS und GPS im Browser.";
    document.addEventListener("visibilitychange", hidden);
    window.addEventListener("pagehide", leave);
    window.addEventListener("offline", offline);
    const observer = new MutationObserver(() => { if (!root.isConnected) dispose(); });
    observer.observe(document.body, { childList:true, subtree:true });
    function dispose() {
        leave();
        button.onclick = null;
        observer.disconnect();
        window.removeEventListener("pagehide", leave);
        window.removeEventListener("offline", offline);
        document.removeEventListener("visibilitychange", hidden);
    }
    return { dispose };
}
