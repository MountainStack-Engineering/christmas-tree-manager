import { pipeline, env } from "../voice/transformers.min.js";
env.allowRemoteModels = false;
env.allowLocalModels = true;
env.localModelPath = new URL("../voice/", self.location.href).href;
env.backends.onnx.wasm.wasmPaths = env.localModelPath;
// Bei fehlender Browser-Isolation bleibt das Modell auch ohne SharedArrayBuffer nutzbar.
env.backends.onnx.wasm.numThreads = self.crossOriginIsolated && typeof SharedArrayBuffer !== "undefined"
    ? Math.max(1, Math.min(4, (navigator.hardwareConcurrency || 2) - 1)) : 1;
let transcribe;
self.onmessage = async ({ data }) => {
    try {
        transcribe ??= await pipeline("automatic-speech-recognition", "base", {dtype:"q8",device:"wasm"});
        if (data === "prepare") { self.postMessage({ ready:true }); return; }
        const result = await transcribe(data, {language:"german", task:"transcribe", chunk_length_s:25, stride_length_s:4});
        const text = result.text.trim();
        self.postMessage({ text:text.length <= 2000 ? text : "" });
    } catch { self.postMessage({ error:"Spracherkennung nicht verfügbar. Bitte das Formular verwenden." }); }
};
