// Etwa 32 ms pro Block, unabhängig von der Abtastrate des Mikrofons.
// Der Ausgang bleibt stumm. Es wird kein Ton an die Lautsprecher geleitet.
class VoiceCapture extends AudioWorkletProcessor {
    constructor() {
        super();
        this.size = Math.round(sampleRate * .032);
        this.block = new Float32Array(this.size);
        this.position = 0;
    }
    process(inputs) {
        const input = inputs[0]?.[0];
        if (!input) return true;
        for (const sample of input) {
            this.block[this.position++] = sample;
            if (this.position === this.size) {
                this.port.postMessage(this.block, [this.block.buffer]);
                this.block = new Float32Array(this.size);
                this.position = 0;
            }
        }
        return true;
    }
}
registerProcessor("voice-capture", VoiceCapture);
