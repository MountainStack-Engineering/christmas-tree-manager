"""Fetch only versioned public model/runtime files. Never contact an external service for recognition."""
import concurrent.futures
import hashlib
import pathlib
import subprocess
import tarfile
import tempfile

root = pathlib.Path(__file__).resolve().parents[1] / "src/ChristmasTreeManager/wwwroot/voice"
version = "64da57285918e20ea79ea5c88eed7197933abaa8"
model = {
    "base/config.json": "d1d347fdb422e6347c2f843a90d375aa67ea3f4b3e20d2c3075f9a9f6243685b",
    "base/generation_config.json": "3bba359e33fdd6dc1c10f71846a477d339b0242f462f70ea1dd73274caa38d05",
    "base/onnx/decoder_model_merged_quantized.onnx": "a6beb6baabb66f00b6a686d828c95ffca6146d51900cbad0266cad38f64cf861",
    "base/onnx/encoder_model_quantized.onnx": "3e345e977b55620a37c0c2b2af0644e019afdfad562dcf71eb929bb7274285f9",
    "base/preprocessor_config.json": "a6a76d28c93edb273669eb9e0b0636a2bddbb1272c3261e47b7ca6dfdbac1b8d",
    "base/tokenizer.json": "27fc476bfe7f17299480be2273fc0608e4d5a99aba2ab5dec5374b4482d1a566",
    "base/tokenizer_config.json": "2a4c4281cf9f51ac6ccc406fdc711a087afe6530f671fa7b80953edc498275ce"
}
runtime = "207714c36765b87accfd9b7b0672c3505805af97140990e0d9f8ac6e3cd5471e"

def fetch(url, path, digest):
    path.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run(["curl", "--max-time", "180", "--retry", "3", "-fsSL", url, "-o", str(path)], check=True)
    if hashlib.sha256(path.read_bytes()).hexdigest() != digest:
        raise ValueError(f"Hash mismatch for {path.name}")

def download(name):
    with tempfile.TemporaryDirectory() as folder:
        path = pathlib.Path(folder) / name
        fetch(f"https://huggingface.co/Xenova/whisper-base/resolve/{version}/{name[5:]}", path, model[name])
        dest = root / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        dest.write_bytes(path.read_bytes())

with tempfile.TemporaryDirectory() as folder:
    path = pathlib.Path(folder) / "runtime.tgz"
    fetch("https://registry.npmjs.org/@huggingface/transformers/-/transformers-3.8.1.tgz", path, runtime)
    with tarfile.open(path) as tgz:
        for name in ("transformers.min.js", "ort-wasm-simd-threaded.jsep.mjs", "ort-wasm-simd-threaded.jsep.wasm"):
            (root / name).write_bytes(tgz.extractfile("package/dist/" + name).read())
with concurrent.futures.ThreadPoolExecutor(4) as pool:
    list(pool.map(download, model))
