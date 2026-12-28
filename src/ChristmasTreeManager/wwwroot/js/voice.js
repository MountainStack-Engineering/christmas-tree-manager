// Nur abgeschlossene Sprechabschnitte an die angemeldete CTM-Sitzung übertragen.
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
        clearTimeout(s.speechTimeout);
        if (s.speaking) synth?.cancel();
        s.stream?.getTracks().forEach(t => t.stop());
        s.node?.disconnect();
        s.source?.disconnect();
        s.audio?.close().catch(() => {});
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
            s.skip = 1;
            state.textContent = "Ich höre zu";
        };
        utterance.onend = utterance.onerror = done;
        s.speechTimeout = setTimeout(() => { synth.cancel(); done(); }, 12000);
        try { synth.speak(utterance); } catch { done(); }
    }

    async function recognize(s) {
        if (s.busy || !s.queue.length || !current(s)) return;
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
            const pcm = new DataView(new ArrayBuffer(samples.length * 2));
            for (let i = 0; i < samples.length; i++) {
                const sample = Math.max(-1, Math.min(1, samples[i]));
                pcm.setInt16(i * 2, Math.round(sample * 32767), true);
            }
            const audio = DotNet.createJSStreamReference(new Uint8Array(pcm.buffer));
            const answer = await target.invokeMethodAsync("Receive", s.id, ++s.turn, audio);
            if (current(s)) result(s, answer);
        } catch { if (current(s)) stop("Übertragung unterbrochen. Bitte vor erneutem Diktat die gespeicherten Anmeldungen prüfen."); }
    }

    function listen(s, block) {
        if (!current(s) || s.speaking) return;
        if (s.skip > 0) { s.skip--; return; }
        let energy = 0;
        for (const sample of block) energy += sample * sample;
        const level = Math.sqrt(energy / block.length);
        // Ein konstantes Grundgeräusch kann schon beim Einschalten über dem
        // Startpegel liegen. Auch während der Aufnahme auf einen ruhigen Pegel achten.
        s.levels.push(level);
        if (s.levels.length > 16) s.levels.shift();
        if (s.levels.length === 16 && Math.max(...s.levels) < 1.25 * Math.min(...s.levels)) {
            s.noise = Math.max(...s.levels);
            if (s.recording && s.peak < 1.6 * s.noise) {
                s.recording = false;
                s.blocks = [];
                if (!s.busy) state.textContent = "Ich höre zu";
            }
        }
        const speaking = level > Math.max(s.recording ? .0008 : .0014, s.noise * (s.recording ? 1.65 : 2.2));
        s.blocks.push(block);
        if (!s.recording) {
            if (s.blocks.length > 14) s.blocks.shift();
            if (!speaking) { s.noise = .95 * s.noise + .05 * level; return; }
            s.recording = true;
            s.silent = s.voiced = 0;
            s.peak = 0;
            state.textContent = "Sprache erkannt …";
        }
        if (speaking) { s.peak = Math.max(s.peak, level); s.silent = 0; s.voiced++; }
        else s.silent++;
        if (s.blocks.length > 1200) return stop("Bitte zwischen den Angaben eine kurze Pause lassen. Letzten Satz wiederholen.");
        // Beim Vorlesen bleiben Atempausen bis ca. 1,25 s im selben Satz.
        // Ein kurzer Nachlauf erhält leise Endsilben (ein Block entspricht 32 ms).
        const pause = 40;
        if (s.silent < pause) return;
        s.recording = false;
        if (s.voiced >= 4) {
            if (s.queue.length >= 3) return stop("Zu viele offene Sätze. Bitte den letzten Entwurf prüfen.");
            s.queue.push(s.blocks.slice(0, 10 - pause));
        }
        s.blocks = [];
        state.textContent = s.busy ? "Ich verarbeite die Angaben …" : "Ich höre zu";
        recognize(s);
    }

    function result(s, answer) {
        if (answer.transcript) {
            heard.textContent = "Erkannt „" + answer.transcript + "“";
            heard.hidden = false;
        }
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
        const s = active = { id: ++serial, turn:0, queue:[], blocks:[], levels:[], noise:.001 };
        root.setAttribute("data-active", "");
        button.setAttribute("aria-pressed", "true");
        button.querySelector("span").textContent = "Mikrofon stoppen";
        state.textContent = "Mikrofon wird gestartet …";
        prompt.textContent = "Bitte Mikrofonzugriff erlauben.";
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
            state.textContent = "Ich höre zu";
            prompt.textContent = "Bitte Name, Straße mit Hausnummer, Baumzahl und Gesamtbetrag in Euro nennen.";
            s.node.port.onmessage = event => listen(s, event.data);
            s.source.connect(s.node).connect(s.audio.destination);
            synth?.getVoices();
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
