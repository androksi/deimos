// Compares translation models served by llama.cpp. Usage: node llm-bench.js <llama-server.exe> <model.gguf> [extra server args]
const { spawn } = require("child_process");
const [exe, model, ...extra] = process.argv.slice(2), port = 18765, key = "bench";
const TEXTS = {
  ru: ["Нет провала, кроме того, чтобы больше не пытаться.", "Ну всё, ребята, погнали, сейчас будет жарко!", "Да ладно, не вешай мне лапшу на уши, я всё прекрасно понимаю.", "Короче, я вчера стримил до трёх ночи, и чат просто взорвался, когда мы прошли босса с первого раза."],
  es: ["Más vale pájaro en mano que cien volando.", "No me tomes el pelo, que ya me di cuenta de todo.", "Oye, ¿qué onda? Hace un montón que no nos vemos."],
  en: ["He really let the cat out of the bag this time.", "Hold on, let me pull that up on my screen real quick."],
};
const NAME = { pt: "Brazilian Portuguese", en: "English", es: "Spanish", ru: "Russian" };
const p = spawn(exe, ["-m", model, "--host", "127.0.0.1", "--port", port, "--api-key", key, "-ngl", "99", "-c", "4096", "--parallel", "4", "--no-webui", ...extra], { stdio: ["ignore", "ignore", "pipe"] });
let err = ""; p.stderr.on("data", d => err += d);
async function tr(text, to) {
  const t0 = performance.now();
  const r = await fetch(`http://127.0.0.1:${port}/v1/chat/completions`, { method: "POST", headers: { "content-type": "application/json", authorization: "Bearer " + key },
    body: JSON.stringify({ messages: [{ role: "user", content: `Translate the following text into ${NAME[to]}. Note that you should **only output the translated result without any additional explanation**:\n\n${text}` }], temperature: 0, max_tokens: 200, cache_prompt: true }) });
  const j = await r.json(); return { s: j.choices ? j.choices[0].message.content.trim() : JSON.stringify(j), ms: performance.now() - t0, tps: j.timings && j.timings.predicted_per_second };
}
(async () => {
  const t0 = performance.now(); let up = false;
  while (performance.now() - t0 < 120000 && p.exitCode === null) { try { if ((await fetch(`http://127.0.0.1:${port}/health`)).ok) { up = true; break; } } catch {} await new Promise(r => setTimeout(r, 200)); }
  if (!up) { console.log("server failed\n" + err.slice(-2500)); p.kill(); return; }
  console.log("load_ms", Math.round(performance.now() - t0)); await tr("ok", "pt");
  const one = [], three = [];
  for (const [l, list] of Object.entries(TEXTS)) for (const t of list) { const r = await tr(t, "pt"); one.push(r.ms); console.log(`${l} ${Math.round(r.ms)}ms ${r.tps && r.tps.toFixed(0)}t/s | ${t}\n      -> ${r.s}`); }
  for (const t of [...TEXTS.ru, ...TEXTS.es]) { const s = performance.now(); const r = await Promise.all(["pt", "en", "es"].map(l => tr(t + " ", l))); three.push(performance.now() - s); }
  const med = a => Math.round(a.sort((x, y) => x - y)[a.length >> 1]);
  console.log(`1 caption: median ${med(one)}ms max ${Math.round(Math.max(...one))}ms | 3 captions at once: median ${med(three)}ms max ${Math.round(Math.max(...three))}ms`);
  const smi = require("child_process").spawnSync("nvidia-smi", ["--query-gpu=memory.used,memory.total", "--format=csv,noheader"]).stdout; console.log("gpu memory in use:", String(smi).trim());
  p.kill();
})();
