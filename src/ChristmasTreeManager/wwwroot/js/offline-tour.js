// The current sheet is kept in memory. Persist only pending IDs, versions and status in this tab.
const boards = new Map();
const labels = ["Offen", "Abgeholt", "Fehlt"];
const element = (tag, text, cls = "") => {
    const el = document.createElement(tag);
    el.className = cls;
    el.textContent = text;
    return el;
};
function button(text, fn) {
    const el = element("button", text, "ctm-btn small");
    el.type = "button";
    el.onclick = fn;
    return el;
}
export function prepare(host, dotnet, key, name, rows) {
    let board = boards.get(key);
    if (board && board.host === host) { board.update(rows); return; }
    detach(key);
    const store = "ctm.queue." + key;
    const queue = new Map();
    const conflicts = new Set();
    let running = false, disposed = false, memoryOnly = false;
    try {
        const saved = JSON.parse(sessionStorage.getItem(store));
        if (saved && Date.now() - saved.time < 86400000)
            for (const item of saved.items) queue.set(item.id, item);
        else sessionStorage.removeItem(store);
    } catch { memoryOnly = true; }
    const sheet = element("dialog", "", "ops-sheet");
    const title = element("h2", name + " · Offline-Liste");
    const msg = element("p", "");
    msg.setAttribute("role", "status");
    const list = element("div", "", "ops-sheet-list");
    const open = button("Offline-Liste", () => { if (!sheet.open) sheet.showModal(); });
    const close = button("Schließen", () => sheet.close());
    const send = button("Abgleichen", sync);
    const head = element("header", "");
    head.append(title, close, msg, send);
    sheet.append(head, list);
    host.replaceChildren(open, sheet);
    function save() {
        try {
            if (queue.size) sessionStorage.setItem(store, JSON.stringify({time:Date.now(),items:[...queue.values()]}));
            else sessionStorage.removeItem(store);
        } catch { memoryOnly = true; }
    }
    function status(message = "") {
        open.textContent = queue.size ? "Offline-Liste · " + queue.size + " ausstehend" : "Offline-Liste öffnen";
        send.disabled = !navigator.onLine || running || !queue.size;
        msg.textContent = (message || (navigator.onLine ? "Bereit zum Abgleich." : "Offline. Diesen Tab geöffnet lassen.")) +
            " " + queue.size + " ausstehend." + (memoryOnly ? " Nur im Arbeitsspeicher." : "");
    }
    function draw(message) {
        list.replaceChildren();
        const all = [...rows];
        for (const id of queue.keys()) if (!rows.some(row => row.id === id)) all.push({id, address:"Stopp nicht mehr auf der Tour"});
        for (const row of all) {
            const item = queue.get(row.id);
            const li = element("article", "");
            const warning = conflicts.has(row.id) || item && (item.revision !== row.revision || item.editVersion !== row.editVersion);
            li.append(element("strong", row.address + (row.trees ? " · " + row.trees + " ×" : "")));
            const actions = element("div", "", "ops-sheet-actions");
            if (warning) li.append(element("p","Konflikt. Live-Stand prüfen, lokale Meldung „" + labels[item.status] + "“ wurde nicht übernommen."));
            if (!warning) labels.forEach((text, i) => {
                const b = button(text, () => {
                    if (i === row.status) queue.delete(row.id);
                    else queue.set(row.id,{id:row.id,revision:row.revision,editVersion:row.editVersion,status:i});
                    save(); draw();
                });
                b.disabled = running;
                b.setAttribute("aria-pressed", String((item?.status ?? row.status) === i));
                actions.append(b);
            });
            if (item) {
                li.dataset.pending = "true";
                const discard = button("Lokale Meldung verwerfen", () => {
                    queue.delete(row.id); conflicts.delete(row.id); save(); draw();
                });
                discard.disabled = running;
                li.append(discard);
            }
            li.append(actions);
            list.append(li);
        }
        status(message);
    }
    async function sync() {
        if (disposed || running || !navigator.onLine || !queue.size) return;
        running = true; draw("Abgleich läuft …");
        let message = "";
        try {
            for (const entry of [...queue.values()]) {
                if (disposed || !navigator.onLine) break;
                const answer = await dotnet.invokeMethodAsync("SyncStop", entry.id, entry.revision, entry.editVersion, entry.status);
                if (answer === "denied") { message = "Bitte erneut anmelden."; break; }
                if (answer === "ok") { queue.delete(entry.id); conflicts.delete(entry.id); save(); }
                else conflicts.add(entry.id);
            }
            if (!disposed) await dotnet.invokeMethodAsync("FinishSync");
            message ||= queue.size ? "Offene Meldungen prüfen." : "Abgleich abgeschlossen.";
        } catch { message = "Verbindung noch nicht bereit. Abgleich erneut versuchen."; }
        finally { running = false; if (!disposed) draw(message); }
    }
    function offline() { status(); if (host.isConnected && !sheet.open) sheet.showModal(); }
    function online() { status(); setTimeout(sync, 2500); }
    addEventListener("offline", offline);
    addEventListener("online", online);
    const observer = new MutationObserver(() => { if (!host.isConnected) detach(key); });
    observer.observe(document.body, {childList:true,subtree:true});
    boards.set(key, {host, update(next) { rows = next; draw(); }, dispose() {
        disposed = true; observer.disconnect(); removeEventListener("offline", offline); removeEventListener("online", online);
        sheet.remove(); rows = [];
    }});
    draw();
    if (!navigator.onLine) offline();
    else if (queue.size) open.click();
}
export function detach(key) {
    boards.get(key)?.dispose();
    boards.delete(key);
}
