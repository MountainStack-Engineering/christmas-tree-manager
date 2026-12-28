// Ein Modell pro Sitzung. Nur das Transkript geht an den angemeldeten CTM-Dialog.
export function connect(root, target) {
    const button = root.querySelector("[data-mic]");
    const state = root.querySelector("[data-state]");
    const prompt = root.querySelector("[data-prompt]");
    const heard = root.querySelector("[data-heard]");
    const counter = root.querySelector("[data-counter]");
    let active, serial = 0, disposed = false, saved = 0;
    const available = !!(window.isSecureContext && navigator.mediaDevices?.getUserMedia && window.AudioWorkletNode);
    const synth = window.speechSynthesis;
    const current = s => !disposed && active === s;
    function stop(message) {
        const s = active;
        if (!s) return;
        active = null;
        clearTimeout(s.timeout);
        clearTimeout(s.speechTimeout);
        if (s.speaking) synth?.cancel();
        s.stream?.getTracks().forEach(t => t.stop());
        s.node?.disconnect();
        s.source?.disconnect();
        s.audio?.close().catch(() => {});
        s.worker?.terminate();
        s.queue.length = s.blocks.length = 0;
        if (s.begun && !disposed) target.invokeMethodAsync("End", s.id).catch(() => {});
        button.setAttribute("aria-pressed", "false");
        button.querySelector("span").textContent = "Mikrofon starten";
        root.removeAttribute("data-active");
        state.textContent = "Mikrofon aus";
        prompt.textContent = message;
        heard.hidden = true;
        heard.textContent = "";
    }

    function speak(s, text) {
        const voice = synth?.getVoices().find(v => v.localService && /^de(-|_|$)/i.test(v.lang));
        if (!voice || !text || s.queue.length || s.recording) return;
        // Ausschließlich lokale Stimmen und keine eigene Rückfrage mitdiktieren.
        const utterance = new SpeechSynthesisUtterance(text);
        utterance.voice = voice;
        utterance.lang = voice.lang;
        s.speaking = true;
        s.blocks.length = 0;
        state.textContent = "Rückmeldung";
        const done = () => {
            if (!current(s) || !s.speaking) return;
            clearTimeout(s.speechTimeout);
            s.speaking = false;
            s.skip = 3;
            state.textContent = "Ich höre zu";
        };
        utterance.onend = utterance.onerror = done;
        s.speechTimeout = setTimeout(() => { synth.cancel(); done(); }, 12000);
        try { synth.speak(utterance); } catch { done(); }
    }

    async function recognize(s) {
        if (!s.ready || s.busy || !s.queue.length || !current(s)) return;
        s.busy = true;
        state.textContent = "Ich verarbeite die Angaben …";
        try {
            const blocks = s.queue.shift();
            const size = blocks[0].length;
            let samples = new Float32Array(size * blocks.length);
            blocks.forEach((b, i) => samples.set(b, i * size));
            if (s.audio.sampleRate !== 16000) {
                const ctx = new OfflineAudioContext(1, Math.ceil(samples.length * 16000 / s.audio.sampleRate), 16000);
                const src = ctx.createBufferSource();
                src.buffer = ctx.createBuffer(1, samples.length, s.audio.sampleRate);
                src.buffer.copyToChannel(samples, 0);
                src.connect(ctx.destination);
                src.start();
                samples = (await ctx.startRendering()).getChannelData(0).slice();
            }
            if (!current(s)) return;
            s.timeout = setTimeout(() => { if (current(s)) stop("Erkennung dauert zu lange. Bitte den Entwurf prüfen."); }, 90000);
            s.worker.postMessage(samples, [samples.buffer]);
        } catch { if (current(s)) stop("Mikrofon konnte nicht verarbeitet werden."); }
    }

    function listen(s, block) {
        if (!current(s) || s.speaking) return;
        if (s.skip > 0) { s.skip--; return; }
        let energy = 0;
        for (const sample of block) energy += sample * sample;
        const level = Math.sqrt(energy / block.length);
        const speaking = level > Math.max(s.recording ? .0035 : .005, s.noise * (s.recording ? 2 : 3));
        s.blocks.push(block);
        if (!s.recording) {
            if (s.blocks.length > 10) s.blocks.shift();
            if (!speaking) { s.noise = .95 * s.noise + .05 * level; return; }
            s.recording = true;
            s.silent = s.voiced = 0;
            state.textContent = "Sprache erkannt …";
        }
        if (speaking) { s.silent = 0; s.voiced++; }
        else s.silent++;
        if (s.blocks.length > 1200) return stop("Bitte zwischen den Angaben eine kurze Pause lassen. Letzten Satz wiederholen.");
        // 24 Blöcke à 32 ms. Ein kurzer Nachlauf erhält leise Endsilben.
        if (s.silent < 24) return;
        s.recording = false;
        if (s.voiced >= 4) {
            if (s.queue.length >= 3) return stop("Zu viele offene Sätze. Bitte den letzten Entwurf prüfen.");
            s.queue.push(s.blocks.slice(0, -14));
        }
        s.blocks = [];
        state.textContent = !s.ready ? "Sprachmodell lädt …" : s.busy ? "Ich verarbeite die Angaben …" : "Ich höre zu";
        recognize(s);
    }

    async function result(s, data) {
        if (!current(s)) return;
        clearTimeout(s.timeout);
        if (data.error) return stop(data.error);
        if (data.ready) {
            s.ready = true;
            if (!s.recording) state.textContent = "Ich höre zu";
            recognize(s);
            return;
        }
        let answer = { prompt:"Bitte noch einmal sprechen." };
        if (data.text) {
            heard.textContent = "Erkannt „" + data.text + "“";
            heard.hidden = false;
            answer = await target.invokeMethodAsync("Receive", s.id, ++s.turn, data.text);
        }
        if (!current(s)) return;
        if (answer.saved) {
            counter.hidden = false;
            counter.textContent = ++saved + " gespeichert";
        }
        if (answer.clear) { heard.hidden = true; heard.textContent = ""; }
        if (answer.stop) return stop(answer.prompt);
        prompt.textContent = answer.prompt;
        state.textContent = s.recording ? "Sprache erkannt …" : "Ich höre zu";
        s.busy = false;
        // Die nächste Anmeldung darf gleich beginnen. Nur Rückfragen vorlesen.
        if (!answer.saved && !answer.clear) speak(s, answer.prompt);
        recognize(s);
    }

    async function start() {
        const s = active = { id: ++serial, turn:0, queue:[], blocks:[], noise:.002 };
        root.setAttribute("data-active", "");
        button.setAttribute("aria-pressed", "true");
        button.querySelector("span").textContent = "Mikrofon stoppen";
        state.textContent = "Mikrofon wird gestartet …";
        prompt.textContent = "Bitte Mikrofonzugriff erlauben. Das lokale Modell benötigt beim ersten Start rund 100 MB.";
        try {
            s.audio = new AudioContext();
            await s.audio.resume();
            if (!current(s)) return;
            const stream = await navigator.mediaDevices.getUserMedia({ audio:{channelCount:1, echoCancellation:true, noiseSuppression:true, autoGainControl:true} });
            if (!current(s)) { stream.getTracks().forEach(t => t.stop()); return; }
            s.stream = stream;
            stream.getAudioTracks()[0].onended = () => { if (current(s)) stop("Mikrofon getrennt. Bitte neu starten."); };
            await s.audio.audioWorklet.addModule(new URL("./voice-capture.js?v=060", import.meta.url));
            if (!current(s)) return;
            s.source = s.audio.createMediaStreamSource(stream);
            s.node = new AudioWorkletNode(s.audio, "voice-capture");
            s.begun = true;
            const error = await target.invokeMethodAsync("Begin", s.id);
            if (!current(s)) return;
            if (error) return stop(error);
            state.textContent = "Ich höre zu · Modell lädt …";
            prompt.textContent = "Bitte Name, Straße mit Hausnummer, Baumzahl und Gesamtbetrag in Euro nennen.";
            s.node.port.onmessage = event => listen(s, event.data);
            s.source.connect(s.node).connect(s.audio.destination);
            synth?.getVoices();
            s.worker = new Worker(new URL("./voice-worker.js?v=0130", import.meta.url), {type:"module"});
            s.worker.onerror = () => { if (current(s)) stop("Sprachmodell nicht verfügbar. Bitte das Formular verwenden."); };
            s.worker.onmessage = ({ data }) => result(s, data).catch(() => {
                if (current(s)) stop("Verbindung unterbrochen. Bitte vor erneutem Diktat die gespeicherten Anmeldungen prüfen.");
            });
            s.timeout = setTimeout(() => { if (current(s)) stop("Sprachmodell konnte nicht geladen werden."); }, 180000);
            s.worker.postMessage("prepare");
        } catch (e) {
            if (current(s)) stop(e.name === "NotAllowedError"
                ? "Bitte den Mikrofonzugriff in den Browsereinstellungen erlauben und erneut starten."
                : "Mikrofon nicht verfügbar. Bitte Gerät und Browser prüfen.");
        }
    }

    const leave = () => stop("Aufnahme beendet. Offene Angaben bleiben im Formular.");
    const visibility = () => { if (document.hidden) leave(); };
    const observer = new MutationObserver(() => { if (!root.isConnected) dispose(); });
    function dispose() {
        disposed = true;
        leave();
        button.onclick = null;
        observer.disconnect();
        window.removeEventListener("pagehide", leave);
        window.removeEventListener("offline", leave);
        document.removeEventListener("visibilitychange", visibility);
    }
    observer.observe(document.body, { childList:true, subtree:true });
    window.addEventListener("pagehide", leave);
    window.addEventListener("offline", leave);
    document.addEventListener("visibilitychange", visibility);
    button.disabled = !available;
    if (!available) prompt.textContent = "Für die Spracherfassung bitte einen aktuellen Browser mit Mikrofonzugriff über HTTPS verwenden.";
    button.onclick = () => active ? leave() : start();
    return { dispose };
}
