// Das PNG entsteht aus den vier freigegebenen Summen, ohne Bildschirmaufnahme.
async function artwork(path) {
    const image = new Image();
    image.src = new URL(path, document.baseURI).href;
    await image.decode();
    return image;
}

async function renderStand(data) {
    const canvas = document.createElement("canvas");
    canvas.width = 1080;
    canvas.height = 1350;
    const ctx = canvas.getContext("2d");
    const [truck, crest] = await Promise.all([
        artwork("images/feuerwehr.webp"), artwork("images/wappen.webp"),
        document.fonts.load('900 80px "Nunito Sans"')
    ]);
    const red = "#b91e12", ink = "#211f1d", cream = "#fff9ec", clubYellow = "#fad512";

    function text(value, x, y, width, size, weight, color, align = "left") {
        ctx.fillStyle = color;
        ctx.textAlign = align;
        ctx.font = weight + " " + size + 'px "Nunito Sans", sans-serif';
        const scale = width / ctx.measureText(value).width;
        if (scale < 1) ctx.font = weight + " " + Math.floor(size * scale) + 'px "Nunito Sans", sans-serif';
        ctx.fillText(value, x, y);
    }

    function rect(x, y, w, h, color) {
        ctx.fillStyle = color;
        ctx.fillRect(x, y, w, h);
    }

    function pine(x, y, height, color) {
        ctx.fillStyle = color;
        ctx.beginPath();
        for (let i = 0; i < 3; i++) {
            const w = height * (0.18 + i * 0.045);
            const top = y - height + i * height * 0.24;
            ctx.moveTo(x, top);
            ctx.lineTo(x + w, top + height * 0.52);
            ctx.lineTo(x - w, top + height * 0.52);
        }
        ctx.fill();
    }

    rect(0, 0, 1080, 1350, "#ffffff");
    rect(0, 0, 1080, 198, red);
    text("AKTION Christbaum", 54, 100, 754, 80, 1000, "#fff");
    text(data.year, 1026, 100, 195, 80, 1000, clubYellow, "right");
    text("Stand " + data.stamp, 58, 158, 950, 37, 720, cream);

    rect(0, 198, 1080, 397, cream);
    for (let i = 0; i < 20; i++) pine(i * 60, 595, 120 + (i * 97) % 147, "#dce6db");
    for (const [x, h] of [[-12, 340], [92, 250], [177, 298], [907, 232], [987, 364], [1084, 279]]) {
        pine(x, 615, h, "#a9c5b3");
    }
    ctx.fillStyle = "#fff";
    ctx.beginPath();
    ctx.moveTo(0, 552);
    ctx.bezierCurveTo(320, 500, 720, 651, 1080, 533);
    ctx.lineTo(1080, 640);
    ctx.lineTo(0, 640);
    ctx.fill();
    ctx.drawImage(truck, 168, 209, 744, 744 * truck.height / truck.width);

    text(data.pickups, 270, 790, 442, 122, 1000, red, "center");
    text(data.pickups === "1" ? "Anmeldung" : "Anmeldungen", 270, 849, 444, 43, 820, ink, "center");
    rect(539, 704, 3, 157, "#e4dfd6");
    text(data.trees, 810, 790, 442, 122, 1000, red, "center");
    text(data.trees === "1" ? "Baum" : "Bäume", 810, 849, 444, 43, 820, ink, "center");

    ctx.fillStyle = red;
    ctx.beginPath();
    ctx.roundRect(44, 906, 992, 267, 32);
    ctx.fill();
    text("Einnahmen gesamt", 91, 990, 394, 42, 820, "#fff");
    text(data.revenue, 988, 998, 469, 67, 960, clubYellow, "right");
    rect(92, 1037, 896, 2, "#ffffff52");
    text("davon Spenden", 91, 1114, 394, 42, 820, "#fff");
    text(data.donations, 988, 1122, 469, 67, 960, clubYellow, "right");

    ctx.drawImage(crest, 64, 1207, 96, 96 * crest.height / crest.width);
    text("Freiwillige Feuerwehren", 191, 1253, 842, 40, 900, ink);
    text("Stadt Traunstein und Surberg", 191, 1300, 842, 37, 700, "#55524f");

    return new Promise((resolve, reject) => {
        canvas.toBlob(blob => blob ? resolve(blob) : reject(new Error("PNG")), "image/png");
    });
}

class ShareStand extends HTMLElement {
    connectedCallback() {
        this.frame = requestAnimationFrame(() => this.openPreview());
    }

    disconnectedCallback() {
        cancelAnimationFrame(this.frame);
        this.release();
    }

    release() {
        if (this.url) URL.revokeObjectURL(this.url);
        this.url = null;
    }

    async openPreview() {
        const dialog = this.querySelector("dialog");
        const preview = dialog.querySelector("img");
        const status = dialog.querySelector('[role="status"]');
        const download = dialog.querySelector("a");
        const share = dialog.querySelector("[data-share]");
        const copy = dialog.querySelector("[data-copy]");
        dialog.querySelector("[data-close]").onclick = () => dialog.close();
        dialog.onclose = () => {
            this.release();
            share.onclick = copy.onclick = null;
            preview.removeAttribute("src");
            download.removeAttribute("href");
        };
        dialog.showModal();
        try {
            const blob = await renderStand(this.dataset);
            if (!this.isConnected || !dialog.open) return;
            this.url = URL.createObjectURL(blob);
            preview.src = download.href = this.url;
            preview.hidden = download.hidden = false;
            const file = new File([blob], download.download, { type: blob.type });
            const payload = { files: [file] };
            const supported = navigator.share && navigator.canShare?.(payload);
            // Ohne Umweg über Blazor aufrufen, solange die Nutzergeste aktiv ist.
            if (supported) {
                share.hidden = false;
                share.onclick = async () => {
                    try {
                        await navigator.share(payload);
                    } catch (error) {
                        if (error.name !== "AbortError") status.textContent = "Teilen nicht möglich. Bitte das PNG speichern und als Bild versenden.";
                    }
                };
            } else if (navigator.clipboard?.write && window.ClipboardItem) {
                copy.hidden = false;
                copy.onclick = async () => {
                    try {
                        await navigator.clipboard.write([new ClipboardItem({ "image/png": blob })]);
                        status.textContent = "Bild kopiert. Du kannst es jetzt in einen Chat einfügen.";
                    } catch {
                        status.textContent = "Kopieren nicht möglich. Bitte das PNG speichern.";
                    }
                };
            }
            status.textContent = supported || !copy.hidden
                ? "Enthält Einnahmen und Spenden, keine persönlichen Daten."
                : "Speichere das PNG und verschicke es als Bild. Es enthält auch Einnahmen und Spenden.";
        } catch {
            status.textContent = "Das Bild konnte nicht erstellt werden. Bitte schließen und erneut versuchen.";
        }
    }
}

customElements.define("ctm-share-stand", ShareStand);
