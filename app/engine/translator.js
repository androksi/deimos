// Offline translation process. One JSON request per line on stdin, one JSON response per line on stdout.
// Request:  { text, from|null, targets: [..], previous|null }
// Response: { from, out: { lang: text }, missing: [pair], ms }
const fs = require("fs"), path = require("path"), readline = require("readline");
const [models, runner, strongFile] = process.argv.slice(2); // the last two only with a strong model
const ALIGN = { model: 256, lex: 64, vocab: 64, srcvocab: 64, trgvocab: 64 };
const W = s => new Set(s.split(" "));
const WORDS = {
  en: W("the and is are of to in that it you for with was this have not be on what he she they we my your do so just but"),
  es: W("el la los las y es son de que en un una por con para no se lo está pero como más muy su mi yo usted del al qué esto"),
  pt: W("o a os as e é são de que em um uma por com para não se do da no na está mas como mais muito seu meu eu você isso ao foi"),
  fr: W("le la les et est sont de que en un une pour avec pas ne se du des dans je vous nous il elle ce qui mais sur au c'est"),
  it: W("il la i gli le e è sono di che in un una per con non si del della ma come più molto mio io lei questo anche ho"),
  de: W("der die das und ist sind von zu in ein eine für mit nicht sich ich sie wir er es auf aber wie den dem auch was hat"),
  nl: W("de het een en is zijn van te in dat voor met niet ik je we hij ze op maar als ook wat dit er aan heb naar"),
  pl: W("i w na z to jest się nie że do jak ale o co po tak za od dla są przez był czy tym już tylko"),
  cs: W("a je v na se že to s z do ale jako o co po tak za od pro jsou by byl jsem není které už jen"),
  sk: W("a je v na sa že to s z do ale ako o čo po tak za od pre sú by bol som nie ktoré už len"),
  sl: W("in je v na se da to s z do pa kot o kaj po tako za od so bi bil sem ni ki že še tudi"),
  hr: W("i je u na se da to s iz do ali kao o što po tako za od su bi bio sam nije koji već još samo"),
  ro: W("și si este sunt de că în un o pentru cu nu se din la dar ca mai foarte eu care ce am a fost pe sa"),
  hu: W("a az és is van nem hogy egy ez de mint csak meg már volt ki mi én ha el még lehet vagy nagyon"),
  fi: W("ja on ei se että en ole oli mutta kun niin hän minä me he tämä myös kuin joka mitä sitä nyt jos ovat"),
  et: W("ja on ei see et ma oli aga kui nii ta me nad ka mis seda nüüd siis oma veel kas või olen"),
  lv: W("un ir nav ka es tas bet kā tā viņš mēs arī par ar no uz kas to bija vai lai tikai ļoti"),
  lt: W("ir yra ne kad aš tai bet kaip jis mes taip pat su iš į kas buvo ar tik labai apie dar jau"),
  sv: W("och är att det en ett som för med inte jag du vi han hon på men om av den har var till så"),
  da: W("og er at det en et som for med ikke jeg du vi han hun på men om af den har var til så"),
  mt: W("u hija huwa li ta il fil ma biex dan din jien aħna minn għal kien mhux iżda kif wkoll"),
  ru: W("и в не на что я с он как это по но они мы она так его за от же вы бы только меня был нет если все"),
  uk: W("і в не на що я з він як це по але вони ми вона так його за від ви би тільки мене був ні якщо та"),
  bg: W("и в на че аз с той как това по но те ние тя така от за се да е са ще си съм като има"),
};
const MARKS = {
  es: /[ñ¿¡]|ción|ado\b/g, pt: /[ãõ]|ç[aãoõ]|nh|lh/g, fr: /[êèœ]|\b[ldjqnc]'|eau|eux\b/g, it: /zione|gli|\bc'è|[èò]\b/g, de: /[ßäöü]|sch|ung\b/g,
  nl: /ij|aa|oe/g, pl: /[łżźśćęą]|sz|cz/g, cs: /[řůěť]/g, sk: /[ľĺŕô]|ť/g, ro: /[ășțî]/g, hu: /[őű]|gy|sz/g, fi: /ää|yy|uu|ssa\b|sta\b/g,
  et: /õ|üü|öö/g, lv: /[āēīūģķļņ]/g, lt: /[ėįųū]/g, sv: /[åäö]/g, da: /[æøå]/g, mt: /[ħġċż]/g, ru: /[ыэё]/g, uk: /[\u0456\u0457\u0454\u0491]/g, bg: /\u044a/g,
};
function detect(text, previous) {
  const t = text.toLowerCase(), letters = (t.match(/\p{L}/gu) || []).length;
  if ((t.match(/[\u0370-\u03ff]/g) || []).length > letters / 3) return "el";
  const cyrillic = (t.match(/[\u0400-\u04ff]/g) || []).length > letters / 3;
  const words = t.match(/[\p{L}']+/gu) || [];
  let best = null, top = 0;
  for (const l of Object.keys(WORDS)) {
    if (cyrillic !== ["ru", "uk", "bg"].includes(l)) continue;
    let n = words.filter(w => WORDS[l].has(w)).length;
    if (MARKS[l]) n += 0.7 * (t.match(MARKS[l]) || []).length;
    if (l === previous) n = n * 1.2 + 0.8; // speakers rarely switch language mid-stream
    if (n > top) { top = n; best = l; }
  }
  return best || (cyrillic ? "ru" : previous || "en");
}
(async () => {
  const load = new Function(fs.readFileSync(path.join(__dirname, "glue.js"), "utf8") + "\nreturn loadBergamot;")();
  const wasmBinary = fs.readFileSync(path.join(__dirname, "bergamot.wasm"));
  const b = await new Promise((ok, fail) => {
    const m = load({ INITIAL_MEMORY: 41943040, wasmBinary, print: () => {}, printErr: () => {},
      onAbort: fail, onRuntimeInitialized: async () => { await Promise.resolve(); ok(m); } });
  });
  const service = new b.BlockingService({ cacheSize: 0 }), loaded = {};
  const exists = pair => pair in loaded || fs.existsSync(path.join(models, pair, "model.bin"));
  function model(pair) {
    if (loaded[pair]) return loaded[pair];
    const mem = {}, dir = path.join(models, pair);
    for (const t of Object.keys(ALIGN)) {
      const file = path.join(dir, t + ".bin");
      if (!fs.existsSync(file)) continue;
      const buf = fs.readFileSync(file);
      mem[t] = new b.AlignedMemory(buf.byteLength, ALIGN[t]);
      mem[t].getByteArrayView().set(buf);
    }
    const vocabs = new b.AlignedMemoryList();
    if (mem.vocab) vocabs.push_back(mem.vocab); else { vocabs.push_back(mem.srcvocab); vocabs.push_back(mem.trgvocab); }
    const cfg = { "beam-size": 1, normalize: "1.0", "word-penalty": 0, "max-length-break": 128, "mini-batch-words": 1024,
      workspace: 128, "max-length-factor": "2.0", "skip-cost": true, "cpu-threads": 0, quiet: true, "quiet-translation": true,
      "gemm-precision": "int8shiftAlphaAll", alignment: "soft" };
    const text = "\n" + Object.entries(cfg).map(([k, v]) => `            ${k}: ${v}\n`).join("") + "            ";
    const [, f, t] = pair.match(/^(.+?)-(.+)$/);
    return loaded[pair] = new b.TranslationModel(f, t, text, mem.model, mem.lex || null, vocabs, null);
  }
  function run(pair, text) {
    const m = new b.VectorString(), o = new b.VectorResponseOptions();
    m.push_back(text); o.push_back({ qualityScores: false, alignment: false, html: false });
    try { const r = service.translate(model(pair), m, o); const s = r.get(0).getTranslatedText(); r.delete(); return s; }
    finally { m.delete(); o.delete(); }
  }
  const reply = o => process.stdout.write(JSON.stringify(o) + "\n");
  const strong = runner ? await require("./strong.js")(runner, strongFile) : null;
  reply(strong ? { ready: true, server: strong.pid } : { ready: true });
  readline.createInterface({ input: process.stdin }).on("line", async line => { // the program sends one request at a time
    const t0 = performance.now(), out = {}, missing = new Set();
    let from = null;
    try {
      const q = JSON.parse(line);
      from = q.from || detect(q.text, q.previous);
      let english = from === "en" ? q.text : null; // every route goes through English, so translate to it once
      const better = {};
      if (strong) await Promise.all(q.targets.filter(to => to !== from && strong.supports(to)).map(async to => { better[to] = await strong.translate(q.text, to).catch(() => null); }));
      for (const to of q.targets) {
        if (to === from) { out[to] = q.text; continue; }
        if (better[to]) { out[to] = better[to]; continue; }
        const need = [];
        if (from !== "en") need.push(from + "-en");
        if (to !== "en") need.push("en-" + to);
        const absent = need.filter(p => !exists(p));
        if (absent.length) { if (!(strong && strong.supports(to))) absent.forEach(p => missing.add(p)); continue; } // one failed sentence is no reason to download
        if (english === null) english = run(from + "-en", q.text);
        out[to] = to === "en" ? english : run("en-" + to, english);
      }
      reply({ from, out, missing: [...missing], ms: performance.now() - t0 });
    } catch (e) { reply({ from, out, missing: [], error: String(e), ms: 0 }); }
  }).on("close", () => { if (strong) strong.stop(); process.exit(0); });
})().catch(e => { process.stdout.write(JSON.stringify({ ready: false, error: e.message || String(e) }) + "\n"); process.exit(1); });
