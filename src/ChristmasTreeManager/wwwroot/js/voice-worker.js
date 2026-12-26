import { pipeline, env } from "../voice/transformers.min.js";
env.allowRemoteModels = false;
env.allowLocalModels = true;
env.localModelPath = new URL("../voice/", self.location.href).href;
env.backends.onnx.wasm.wasmPaths = env.localModelPath;
env.backends.onnx.wasm.numThreads = 1;
let transcribe;
self.onmessage = async ({ data }) => {
    try {
        transcribe ??= await pipeline("automatic-speech-recognition", "base", {dtype:"q8",device:"wasm"});
        if (data === "prepare") { self.postMessage({ ready:true }); return; }
        const result = await transcribe(data, {language:"german", task:"transcribe", chunk_length_s:25, stride_length_s:4});
        self.postMessage({ text:result.text.trim().slice(0,2000) });
    } catch { self.postMessage({ error:"Spracherkennung nicht verfügbar. Bitte das Formular verwenden." }); }
};
