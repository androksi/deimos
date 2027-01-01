// Runs a strong translation model with llama.cpp, in a private server only this PC can reach.
const { spawn } = require("child_process"), crypto = require("crypto"), net = require("net");
const portuguese = Intl.DateTimeFormat().resolvedOptions().locale === "pt-PT" ? "European Portuguese" : "Brazilian Portuguese";
const NAMES = { af: "Afrikaans", ar: "Arabic", az: "Azerbaijani", be: "Belarusian", bg: "Bulgarian", bn: "Bengali", ca: "Catalan", cs: "Czech", da: "Danish", de: "German",
  el: "Greek", en: "English", es: "Spanish", et: "Estonian", eu: "Basque", fa: "Persian", fi: "Finnish", fr: "French", gl: "Galician", gu: "Gujarati", he: "Hebrew", hi: "Hindi",
  hr: "Croatian", hu: "Hungarian", id: "Indonesian", is: "Icelandic", it: "Italian", ja: "Japanese", kn: "Kannada", ko: "Korean", lt: "Lithuanian", lv: "Latvian", ml: "Malayalam",
  mr: "Marathi", ms: "Malay", mt: "Maltese", nb: "Norwegian", nl: "Dutch", pl: "Polish", pt: portuguese, ro: "Romanian", ru: "Russian", sk: "Slovak", sl: "Slovenian", sq: "Albanian",
  sr: "Serbian", sv: "Swedish", ta: "Tamil", te: "Telugu", th: "Thai", tl: "Filipino", tr: "Turkish", ug: "Uyghur", uk: "Ukrainian", ur: "Urdu", vi: "Vietnamese",
  "zh-Hans": "Simplified Chinese", "zh-Hant": "Traditional Chinese" };
const SLOTS = 4;
const freePort = () => new Promise((ok, fail) => { const s = net.createServer().on("error", fail).listen(0, "127.0.0.1", () => { const { port } = s.address(); s.close(() => ok(port)); }); });

async function start(exe, file, extra) {
  const key = crypto.randomBytes(24).toString("hex"), port = await freePort(), url = `http://127.0.0.1:${port}`;
  // Uses as much graphics memory as is free, and the processor for the rest.
  const p = spawn(exe, ["-m", file, "--host", "127.0.0.1", "--port", port, "-c", SLOTS * 1024, "--parallel", SLOTS, "--fit-target", 384, "--offline", "--no-ui", ...extra],
    { windowsHide: true, stdio: "ignore", env: { ...process.env, LLAMA_API_KEY: key } });
  const strong = { alive: true, pid: p.pid };
  p.on("error", () => strong.alive = false).on("exit", () => strong.alive = false);
  strong.supports = to => strong.alive && to in NAMES;
  strong.stop = () => p.kill();
  strong.translate = async (text, to) => {
    const content = `Translate the following text into ${NAMES[to]}. Note that you should **only output the translated result without any additional explanation**:\n\n${text}`;
    const r = await fetch(url + "/v1/chat/completions", { method: "POST", signal: AbortSignal.timeout(20000), headers: { "content-type": "application/json", authorization: "Bearer " + key },
      body: JSON.stringify({ messages: [{ role: "user", content }], temperature: 0, repeat_penalty: 1.05, max_tokens: Math.min(400, 40 + text.length * 2) }) });
    if (!r.ok) throw new Error("HTTP " + r.status);
    const s = (await r.json()).choices[0].message.content.replace(/\*\*/g, "").replace(/\s+/g, " ").trim();
    if (!s) throw new Error("empty translation");
    return s;
  };
  while (strong.alive) {
    try { if ((await fetch(url + "/health", { signal: AbortSignal.timeout(2000) })).ok) break; } catch {}
    await new Promise(ok => setTimeout(ok, 150));
  }
  if (!strong.alive) return strong;
  // The graphics driver prepares itself on first use, which would otherwise freeze the first captions.
  const words = "Well, this is the first sentence and it is only here to get everything ready for the people who are about to speak";
  for (let n = 1; n <= SLOTS; n++) await Promise.all(Array.from({ length: n }, (_, i) => strong.translate(words.slice(0, 20 + 25 * i), "pt").catch(() => {})));
  return strong;
}

module.exports = async (exe, file) => {
  let strong = await start(exe, file, []);
  if (!strong.alive) strong = await start(exe, file, ["--device", "none"]); // graphics driver trouble: use the processor
  if (!strong.alive) throw new Error("this translation model did not load. Choose a lighter one.");
  return strong;
};
