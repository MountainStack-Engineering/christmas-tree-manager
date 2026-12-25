// The QR contains only a tour code. The PIN never enters the URL or browser storage.
(() => {
    const key = "ctm.crew.pin.v1";
    let code = "", ticket = "";
    function clear() {
        code = ticket = "";
        try {
            sessionStorage.removeItem(key);
            sessionStorage.removeItem("ctm.crew");
        } catch { }
    }
    function scan() {
        const value = location.hash.slice(1);
        history.replaceState(null, "", "/einsatz");
        clear();
        if (/^[A-Z2-9]{8}$/i.test(value)) code = value.toUpperCase();
    }
    function onCrewPage() {
        return location.pathname.toLowerCase().replace(/\/$/, "") === "/einsatz";
    }
    if (onCrewPage()) {
        if (location.hash) scan();
        else {
            try {
                sessionStorage.removeItem("ctm.crew");
                ticket = sessionStorage.getItem(key) || "";
            } catch { }
        }
    }
    window.addEventListener("hashchange", () => {
        if (onCrewPage() && location.hash) location.reload();
    });
    document.addEventListener("click", event => {
        if (event.target.closest(".crew-top button")) clear();
    }, true);
    window.ctmCrew = {
        read: () => [code, ticket],
        remember(value) {
            ticket = value;
            try { sessionStorage.setItem(key, ticket); } catch { }
        },
        clear
    };
})();
