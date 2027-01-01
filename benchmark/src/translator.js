// Offline translation process. Reads one JSON request per line on stdin and
// writes one JSON response per line on stdout.
const fs = require("fs"), path = require("path"), readline = require("readline");
const root = process.argv[2];
const ALIGN = { model: 256, lex: 64, vocab: 64 };
const STOP = {
  en: "the and is are of to in that it you for with was this have not be on what he she they we my your".split(" "),
  es: "el la los las y es son de que en un una por con para no se lo está pero como más muy su mi yo usted".split(" "),
  pt: "o a os as e é são de que em um uma por com para não se do da no na está mas como mais muito seu meu eu você".split(" "),
};
function detect(text) {
  const cyr = (text.match(/[\u0400-\u04FF]/g) || []).length;
  if (cyr > text.replace(/\s/g, "").length / 3) return "ru";
  const words = text.toLowerCase().match(/\p{L}+/gu) || [];
  let best = "en", top = -1;
  for (const l of Object.keys(STOP)) {
    let n = words.filter(w => STOP[l].includes(w)).length;
    if (l === "pt") n += (text.match(/[ãõç]|lh|nh/gi) || []).length;
    if (l === "es") n += (text.match(/[ñ¿¡]|ción/gi) || []).length;
    if (n > top) { top = n; best = l; }
  }
  return best;
}
(async () => {
  const load = new Function(fs.readFileSync(path.join(root, "bergamot/glue.js"), "utf8") + "\nreturn loadBergamot;")();
  const wasmBinary = fs.readFileSync(path.join(root, "bergamot/bergamot.wasm"));
  const b = await new Promise((ok, fail) => {
    const m = load({ INITIAL_MEMORY: 41943040, wasmBinary, print: () => {}, printErr: t => console.error(t),
      onAbort: fail, onRuntimeInitialized: async () => { await Promise.resolve(); ok(m); } });
  });
  const service = new b.BlockingService({ cacheSize: 0 });
  const models = {};
  function model(pair) {
    if (models[pair]) return models[pair];
    const mem = {};
    for (const t of Object.keys(ALIGN)) {
      const buf = fs.readFileSync(path.join(root, "translation", pair, t + ".bin"));
      mem[t] = new b.AlignedMemory(buf.byteLength, ALIGN[t]);
      mem[t].getByteArrayView().set(buf);
    }
    const vocabs = new b.AlignedMemoryList(); vocabs.push_back(mem.vocab);
    const cfg = { "beam-size": 1, normalize: "1.0", "word-penalty": 0, "max-length-break": 128, "mini-batch-words": 1024,
      workspace: 128, "max-length-factor": "2.0", "skip-cost": true, "cpu-threads": 0, quiet: true, "quiet-translation": true,
      "gemm-precision": "int8shiftAlphaAll", alignment: "soft" };
    const text = "\n" + Object.entries(cfg).map(([k, v]) => `            ${k}: ${v}\n`).join("") + "            ";
    const [f, t] = pair.split("-");
    return models[pair] = new b.TranslationModel(f, t, text, mem.model, mem.lex, vocabs, null);
  }
  function translate(text, from, to) {
    if (from === to) return text;
    const m = new b.VectorString(), o = new b.VectorResponseOptions();
    m.push_back(text); o.push_back({ qualityScores: false, alignment: true, html: false });
    try {
      const r = from === "en" || to === "en" ? service.translate(model(from + "-" + to), m, o)
        : service.translateViaPivoting(model(from + "-en"), model("en-" + to), m, o);
      const out = r.get(0).getTranslatedText(); r.delete(); return out;
    } finally { m.delete(); o.delete(); }
  }
  console.log(JSON.stringify({ ready: true }));
  readline.createInterface({ input: process.stdin }).on("line", line => {
    const q = JSON.parse(line), from = q.from || detect(q.text), t0 = performance.now(), out = {};
    try { for (const to of q.targets) out[to] = translate(q.text, from, to); } catch (e) { out.error = String(e); }
    console.log(JSON.stringify({ from, out, ms: performance.now() - t0 }));
  }).on("close", () => process.exit(0));
})().catch(e => { console.error(e); process.exit(1); });
