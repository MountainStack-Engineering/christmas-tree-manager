export function connect(root, target) {
    const file = root.querySelector("input[type=file]");
    const status = root.querySelector("[role=status]");
    let worker;
    const finish = message => {
        worker?.terminate();
        worker = null;
        file.disabled = false;
        file.value = "";
        status.textContent = message;
    };
    file.onchange = async () => {
        const audio = file.files[0];
        if (!audio) return;
        if (audio.size > 8 * 1024 * 1024) return finish("Die Datei darf maximal 8 MB groß sein.");
        file.disabled = true;
        status.textContent = "Audiodatei wird gelesen …";
        try {
            const decoder = new OfflineAudioContext(1,1,16000);
            const buffer = await decoder.decodeAudioData(await audio.arrayBuffer());
            if (buffer.duration > 90) return finish("Bitte auf höchstens 90 Sekunden kürzen.");
            const samples = buffer.getChannelData(0).slice();
            if (samples.length < 4000 || !samples.some(s => Math.abs(s) > 0.01))
                return finish("Keine Sprache hörbar. Bitte Aufnahme prüfen.");
            status.textContent = "Lokales Sprachmodell wird geladen …";
            worker = new Worker(new URL("./voice-worker.js?v=050", import.meta.url), {type:"module"});
            worker.onerror = () => finish("Sprachmodell konnte nicht geladen werden. Text direkt einfügen.");
            worker.onmessage = async ({data}) => {
                if (data.progress) { status.textContent = data.progress; return; }
                if (!data.text) return finish(data.error || "Kein Text erkannt.");
                try { await target.invokeMethodAsync("Receive", data.text); finish("Erkannt. Bitte den Text prüfen."); }
                catch { finish("Verbindung unterbrochen. Bitte neu laden."); }
            };
            worker.postMessage(samples, [samples.buffer]);
        } catch { finish("Audioformat konnte nicht gelesen werden. Bitte WAV, MP3 oder Text verwenden."); }
    };
    return { stop() { worker?.terminate(); file.onchange = null; } };
}
