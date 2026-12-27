// The browser's side of Fenix.Platform.Web: it draws lists of commands, tells what happens on the page and keeps files.
// Everything that decides something is in F#. Events are strings whose fields are separated by U+0001.

const canvas = document.createElement("canvas");
const context = canvas.getContext("2d", { alpha: false });
// The keyboard writes here, because only an editable element gets composed text and phone keyboards.
const writer = document.createElement("textarea");
const taken = new Map();
const images = new Map();
const glyphs = new Map();
const fonts = [];
const colors = new Map();
let nextTaken = 1;
let tell = () => {};
let composing = false;
let holding = false;
let touch = false;
let pasted = null;

const send = (...fields) => tell(fields.join("\u0001"));
const keep = (bytes) => { taken.set(nextTaken, bytes); return nextTaken++; };

export const take = (id) => { const bytes = taken.get(id); taken.delete(id); return bytes ?? new Uint8Array(0); };

function resize() {
    const scale = devicePixelRatio || 1;
    const view = visualViewport;
    // A phone's keyboard covers the page without changing its size.
    const covered = view && view.scale === 1 ? Math.max(0, innerHeight - view.height - view.offsetTop) : 0;
    canvas.width = Math.round(innerWidth * scale);
    canvas.height = Math.round(innerHeight * scale);
    canvas.style.width = innerWidth + "px";
    canvas.style.height = innerHeight + "px";
    send("size", innerWidth, innerHeight, canvas.width, canvas.height, scale, covered);
}

const modifiers = (e) => (e.ctrlKey ? 1 : 0) | (e.shiftKey ? 2 : 0) | (e.altKey ? 4 : 0) | (e.metaKey ? 8 : 0);

function pointer(e, changed) {
    send("pointer", e.pointerId, e.pointerType, e.clientX, e.clientY, changed, e.buttons, e.pressure, 0, 0, modifiers(e), e.timeStamp);
}

function listen() {
    canvas.addEventListener("pointerdown", (e) => {
        touch = e.pointerType === "touch";
        canvas.setPointerCapture(e.pointerId);
        pointer(e, e.button);
        e.preventDefault();
        if (!touch) writer.focus({ preventScroll: true });
    });
    canvas.addEventListener("pointermove", (e) => pointer(e, -1));
    canvas.addEventListener("pointerup", (e) => pointer(e, e.button));
    canvas.addEventListener("pointercancel", (e) => pointer(e, 0));
    canvas.addEventListener("contextmenu", (e) => e.preventDefault());
    canvas.addEventListener("wheel", (e) => {
        // Notches, which is what a wheel gives elsewhere: about 100 pixels or 3 lines each.
        const unit = e.deltaMode === 0 ? 100 : e.deltaMode === 1 ? 3 : 1;
        send("pointer", 0, "mouse", e.clientX, e.clientY, -1, e.buttons, 0, e.deltaX / unit, -e.deltaY / unit, modifiers(e), e.timeStamp);
        e.preventDefault();
    }, { passive: false });

    const key = (e) => send("key", e.key, e.code, e.repeat ? 1 : 0, modifiers(e), e.timeStamp);
    addEventListener("keydown", (e) => {
        if (e.isComposing || e.key === "Process" || e.key === "Unidentified") return;
        const command = e.ctrlKey || e.metaKey;
        // The page can only read the clipboard freely while it is being pasted into, so this key waits for that.
        if (command && !e.altKey && e.key.toLowerCase() === "v") { pasted = null; pending = () => key(e); return; }
        // Left to the browser: reloading and its own tools.
        if (e.key === "F5" || e.key === "F12" || (command && e.key.toLowerCase() === "r")) return;
        key(e);
        const writes = e.key.length === 1 && (!command || (e.ctrlKey && e.altKey));
        if (!writes) e.preventDefault();
    });
    let pending = null;
    addEventListener("paste", (e) => {
        // What is pasted is only there during the event, but for its files, which are read after it.
        const kinds = {};
        for (const kind of e.clipboardData?.types ?? []) if (kind !== "Files") kinds[kind] = e.clipboardData.getData(kind);
        for (const file of e.clipboardData?.files ?? []) kinds[file.type] ??= file;
        pasted = { kinds };
        e.preventDefault();
        pending?.();
        pending = null;
    });

    writer.addEventListener("beforeinput", (e) => {
        // Phone keyboards delete and break lines without a key.
        if (e.inputType === "deleteContentBackward" && !composing && writer.value === "") {
            send("key", "Backspace", "", 0, 0, e.timeStamp);
            e.preventDefault();
        } else if (e.inputType === "insertLineBreak" || e.inputType === "insertParagraph") {
            send("key", "Enter", "", 0, 0, e.timeStamp);
            e.preventDefault();
        }
    });
    writer.addEventListener("compositionstart", () => { composing = true; });
    writer.addEventListener("compositionupdate", (e) => send("composing", e.data));
    writer.addEventListener("compositionend", (e) => { composing = false; writer.value = ""; send("composed", e.data); });
    writer.addEventListener("input", () => {
        if (composing) return;
        const text = writer.value;
        writer.value = "";
        if (text) send("text", text);
    });

    addEventListener("resize", resize);
    visualViewport?.addEventListener("resize", resize);
    addEventListener("focus", () => send("focus", 1));
    addEventListener("blur", () => send("focus", 0));
    document.addEventListener("visibilitychange", () => send("visible", document.hidden ? 0 : 1));
    addEventListener("beforeunload", (e) => {
        holding = false;
        send("close");
        if (holding) e.preventDefault();
    });
    addEventListener("dragover", (e) => e.preventDefault());
    addEventListener("drop", async (e) => {
        e.preventDefault();
        for (const file of e.dataTransfer.files) send("dropped", file.name, keep(new Uint8Array(await file.arrayBuffer())));
    });
}

export function start(title, back) {
    tell = back;
    document.title = title;
    document.documentElement.style.cssText = "height:100%;overflow:hidden";
    document.body.replaceChildren(canvas, writer);
    document.body.style.cssText = "margin:0;height:100%;overflow:hidden;overscroll-behavior:none";
    canvas.style.cssText = "display:block;touch-action:none;outline:none";
    writer.style.cssText = "position:fixed;left:0;bottom:0;width:1px;height:1px;padding:0;border:0;opacity:0;font-size:16px;resize:none";
    writer.setAttribute("autocapitalize", "off");
    writer.setAttribute("autocomplete", "off");
    writer.setAttribute("spellcheck", "false");
    writer.setAttribute("aria-label", title);
    listen();
    resize();
    writer.focus({ preventScroll: true });
}

export const requestFrame = () => { requestAnimationFrame((time) => send("frame", time)); };
export const post = () => { setTimeout(() => send("post"), 0); };
export const setTitle = (title) => { document.title = title; };
export const setCursor = (cursor) => { canvas.style.cursor = cursor; };
export const hold = () => { holding = true; };
export const now = () => performance.now();

export function write(active) {
    // With a mouse the keyboard is always there, and shortcuts need the focus even where nothing is written.
    if (active) writer.focus({ preventScroll: true });
    else if (touch) writer.blur();
}

export function setFullscreen(on) {
    if (on) document.documentElement.requestFullscreen?.().catch(() => {});
    else if (document.fullscreenElement) document.exitFullscreen();
}

export function readClipboard(id) {
    if (pasted !== null) { send("answer", id, 1, pasted.kinds["text/plain"] ?? ""); pasted = null; return; }
    const read = navigator.clipboard?.readText?.() ?? Promise.reject(new Error("The browser does not let pages read the clipboard."));
    read.then((text) => send("answer", id, 1, text), (error) => send("answer", id, 0, String(error.message ?? error)));
}

export function writeClipboard(id, text) {
    const wrote = navigator.clipboard?.writeText?.(text) ?? Promise.reject(new Error("The browser does not let pages write the clipboard."));
    wrote.then(() => send("answer", id, 1, ""), (error) => send("answer", id, 0, String(error.message ?? error)));
}

const bytesOf = async (value) => typeof value === "string" ? new TextEncoder().encode(value) : new Uint8Array(await value.arrayBuffer());
const plain = (kind) => kind.split(";")[0];

export async function readClipboardData(id, wanted) {
    const kinds = wanted.split("\n");
    const last = pasted;
    pasted = null;
    try {
        if (last !== null) {
            const kind = kinds.find((kind) => last.kinds[kind] !== undefined || last.kinds[plain(kind)] !== undefined);
            if (kind) send("answer", id, 1, kind, keep(await bytesOf(last.kinds[kind] ?? last.kinds[plain(kind)])));
            else send("answer", id, 1, "", 0);
            return;
        }
        const items = await navigator.clipboard.read();
        for (const kind of kinds) {
            // Kinds of the application's own go with a name that says so.
            for (const item of items) for (const name of [plain(kind), "web " + plain(kind)]) {
                if (!item.types.includes(name)) continue;
                send("answer", id, 1, kind, keep(await bytesOf(await item.getType(name))));
                return;
            }
        }
        send("answer", id, 1, "", 0);
    } catch (error) { send("answer", id, 0, String(error.message ?? error)); }
}

let copying = {};
export function holdClipboardData(kind, bytes) { copying[plain(kind)] = bytes.slice(); }

export async function writeClipboardData(id) {
    const held = copying;
    copying = {};
    const forms = (own) => {
        const result = {};
        for (const [kind, bytes] of Object.entries(held)) {
            const isUsual = kind === "text/plain" || kind === "text/html" || kind === "image/png";
            if (isUsual) result[kind] = new Blob([bytes], { type: kind });
            else if (own) result["web " + kind] = new Blob([bytes], { type: "web " + kind });
        }
        return [new ClipboardItem(result)];
    };
    try {
        try { await navigator.clipboard.write(forms(true)); }
        // Not every browser takes kinds that are not its own.
        catch { await navigator.clipboard.write(forms(false)); }
        send("answer", id, 1, "");
    } catch (error) {
        const text = held["text/plain"];
        try { await navigator.clipboard.writeText(text ? new TextDecoder().decode(text) : ""); send("answer", id, 1, ""); }
        catch { send("answer", id, 0, String(error.message ?? error)); }
    }
}

export function placeWriter(x, y, height) {
    writer.style.left = `${x}px`;
    writer.style.top = `${y}px`;
    writer.style.bottom = "auto";
    writer.style.height = `${height}px`;
}

// --- Files

export function pick(id, accept, several) {
    const input = document.createElement("input");
    input.type = "file";
    input.accept = accept;
    input.multiple = several;
    input.addEventListener("cancel", () => send("picked", id));
    input.addEventListener("change", async () => {
        const fields = [];
        for (const file of input.files) fields.push(file.name, keep(new Uint8Array(await file.arrayBuffer())));
        send("picked", id, ...fields);
    });
    input.click();
}

export function download(name, bytes) {
    const link = document.createElement("a");
    link.href = URL.createObjectURL(new Blob([bytes]));
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 60000);
}

export const watch = (milliseconds) => { setInterval(() => send("watch"), milliseconds); };

let store = null;
const table = (mode) => store.transaction("files", mode).objectStore("files");

// Answers with the files kept from other visits.
export function openStore(name) {
    const request = indexedDB.open(name, 1);
    request.onupgradeneeded = () => request.result.createObjectStore("files");
    request.onerror = () => send("stored");
    request.onsuccess = () => {
        store = request.result;
        const fields = [];
        table("readonly").openCursor().onsuccess = (e) => {
            const cursor = e.target.result;
            if (!cursor) { send("stored", ...fields); return; }
            fields.push(cursor.key, keep(cursor.value));
            cursor.continue();
        };
    };
}

export const putStored = (path, bytes) => { if (store) table("readwrite").put(new Uint8Array(bytes), path); };
export const removeStored = (path) => { if (store) table("readwrite").delete(path); };

// --- Drawing

export function loadFont(index, bytes) {
    const name = "fenix-" + index;
    fonts[index] = `"${name}", system-ui, sans-serif`;
    const face = new FontFace(name, bytes);
    document.fonts.add(face);
    face.load().then(() => send("font"), (error) => console.error(error));
}

export function measure(font, size, text) {
    prepareText(context);
    context.font = size + "px " + fonts[font];
    return context.measureText(text).width;
}

export const loadGlyph = (id, path) => { glyphs.set(id, new Path2D(path)); };

export function loadImage(id, width, height, bytes) {
    const picture = document.createElement("canvas");
    picture.width = width;
    picture.height = height;
    picture.getContext("2d").putImageData(new ImageData(new Uint8ClampedArray(bytes), width, height), 0, 0);
    images.set(id, picture);
}

function prepareText(target) {
    // Widths are calculated in F# from the font, one letter after another.
    target.fontKerning = "none";
    target.textRendering = "optimizeSpeed";
}

function color(value) {
    let text = colors.get(value);
    if (text === undefined) {
        if (colors.size > 5000) colors.clear();
        text = "#" + value.toString(16).padStart(8, "0");
        colors.set(value, text);
    }
    return text;
}

function rounded(x, y, width, height, radius) {
    const most = Math.max(0, Math.min(radius, width / 2, height / 2));
    context.beginPath();
    if (most > 0) context.roundRect(x, y, width, height, most);
    else context.rect(x, y, width, height);
}

const rules = ["nonzero", "evenodd"];
const joins = ["miter", "round", "bevel"];
const caps = ["butt", "round", "square"];
const blends = ["source-over", "lighter", "multiply", "screen"];

// The numbers of WebCanvas.fs.
export function draw(list, texts) {
    const n = list;
    const c = context;
    const scale = n[0];
    let i = 1;
    let depth = 0;
    let font = "";
    c.setTransform(scale, 0, 0, scale, 0, 0);
    c.globalAlpha = 1;
    prepareText(c);
    while (i < n.length) {
        switch (n[i++]) {
            case 1:
                c.fillStyle = color(n[i + 5]);
                if (n[i + 4] > 0) { rounded(n[i], n[i + 1], n[i + 2], n[i + 3], n[i + 4]); c.fill(); }
                else c.fillRect(n[i], n[i + 1], n[i + 2], n[i + 3]);
                i += 6;
                break;
            case 2: {
                const width = n[i + 5];
                c.strokeStyle = color(n[i + 6]);
                c.lineWidth = width;
                c.lineJoin = "miter";
                c.setLineDash([]);
                rounded(n[i] + width / 2, n[i + 1] + width / 2, Math.max(0, n[i + 2] - width), Math.max(0, n[i + 3] - width), n[i + 4] - width / 2);
                c.stroke();
                i += 7;
                break;
            }
            case 3:
                c.strokeStyle = color(n[i + 5]);
                c.lineWidth = n[i + 4];
                c.lineCap = "butt";
                c.setLineDash([]);
                c.beginPath();
                c.moveTo(n[i], n[i + 1]);
                c.lineTo(n[i + 2], n[i + 3]);
                c.stroke();
                i += 6;
                break;
            case 4: {
                const next = n[i + 4] + "px " + fonts[n[i + 3]];
                if (next !== font) { c.font = next; font = next; }
                c.fillStyle = color(n[i + 5]);
                c.fillText(texts[n[i]], n[i + 1], n[i + 2]);
                i += 6;
                break;
            }
            case 5: c.save(); depth++; break;
            case 6: if (depth > 0) { c.restore(); depth--; font = ""; } break;
            case 7: c.beginPath(); c.rect(n[i], n[i + 1], n[i + 2], n[i + 3]); c.clip(); i += 4; break;
            case 8: c.transform(n[i], n[i + 1], n[i + 2], n[i + 3], n[i + 4], n[i + 5]); i += 6; break;
            case 10: c.beginPath(); break;
            case 11: c.moveTo(n[i], n[i + 1]); i += 2; break;
            case 12: c.lineTo(n[i], n[i + 1]); i += 2; break;
            case 13: c.quadraticCurveTo(n[i], n[i + 1], n[i + 2], n[i + 3]); i += 4; break;
            case 14: c.bezierCurveTo(n[i], n[i + 1], n[i + 2], n[i + 3], n[i + 4], n[i + 5]); i += 6; break;
            case 15: c.ellipse(n[i], n[i + 1], n[i + 2], n[i + 3], 0, n[i + 4], n[i + 5], n[i + 5] < n[i + 4]); i += 6; break;
            case 16: c.closePath(); break;
            case 17: c.fillStyle = color(n[i + 1]); c.fill(rules[n[i]]); i += 2; break;
            case 18: {
                const dashes = n[i + 6];
                c.strokeStyle = color(n[i]);
                c.lineWidth = n[i + 1];
                c.lineJoin = joins[n[i + 2]];
                c.lineCap = caps[n[i + 3]];
                c.miterLimit = n[i + 4];
                c.lineDashOffset = n[i + 5];
                c.setLineDash(Array.from(n.slice(i + 7, i + 7 + dashes)));
                c.stroke();
                i += 7 + dashes;
                break;
            }
            case 19: c.clip(rules[n[i]]); i += 1; break;
            case 20: {
                const stops = n[i + 5];
                const gradient = c.createLinearGradient(n[i + 1], n[i + 2], n[i + 3], n[i + 4]);
                for (let stop = 0; stop < stops; stop++)
                    gradient.addColorStop(Math.min(1, Math.max(0, n[i + 6 + 2 * stop])), color(n[i + 7 + 2 * stop]));
                c.fillStyle = gradient;
                c.fill(rules[n[i]]);
                i += 6 + 2 * stops;
                break;
            }
            case 21: {
                const picture = images.get(n[i]);
                c.save();
                rounded(n[i + 5], n[i + 6], n[i + 7], n[i + 8], n[i + 13]);
                c.clip();
                c.globalAlpha *= n[i + 14];
                if (picture) c.drawImage(picture, n[i + 1], n[i + 2], n[i + 3], n[i + 4], n[i + 9], n[i + 10], n[i + 11], n[i + 12]);
                c.restore();
                font = "";
                i += 15;
                break;
            }
            case 22:
                // Only the shadow: the shape that throws it is drawn far away.
                c.save();
                c.shadowColor = color(n[i + 6]);
                c.shadowBlur = n[i + 5] * scale;
                c.shadowOffsetX = 100000 * scale;
                c.fillStyle = "#000";
                rounded(n[i] - 100000, n[i + 1], n[i + 2], n[i + 3], n[i + 4]);
                c.fill();
                c.restore();
                font = "";
                i += 7;
                break;
            case 23: c.globalAlpha *= n[i]; c.globalCompositeOperation = blends[n[i + 1]]; i += 2; break;
            case 24: {
                const at = c.getTransform();
                const size = n[i + 1];
                const count = n[i + 2];
                c.fillStyle = color(n[i]);
                i += 3;
                for (let glyph = 0; glyph < count; glyph++, i += 3) {
                    c.setTransform(at.a, at.b, at.c, at.d, at.e, at.f);
                    c.transform(size, 0, 0, size, n[i + 1], n[i + 2]);
                    c.fill(glyphs.get(n[i]));
                }
                c.setTransform(at);
                break;
            }
            default: throw new Error("Unknown drawing command.");
        }
    }
    while (depth-- > 0) c.restore();
}
