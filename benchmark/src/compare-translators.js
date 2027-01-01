// Same sentences through the app's own translator with each model. Usage: node compare-translators.js <engine dir> <data root>
const { spawn } = require("child_process"), path = require("path"), readline = require("readline"), fs = require("fs");
const [engine, root] = process.argv.slice(2);
const TEXTS = [
  ["ru", "Нет провала, кроме того, чтобы больше не пытаться."], ["ru", "Слушай, я не уверен, что он вообще придёт, но давай подождём ещё минут десять."], ["ru", "Ты чего, совсем с ума сошёл?"],
  ["ru", "Сегодня мы поговорим о том, почему цены на жильё выросли почти в два раза за последние пять лет."], ["ru", "Руки не доходят доделать этот ремонт."], ["ru", "Ставьте лайки, подписывайтесь на канал, дальше будет ещё интереснее."],
  ["ru", "Он не сказал, что не придёт, он сказал, что, может быть, опоздает."], ["ru", "Ну и жесть, вы видели, что он сейчас сделал?"],
  ["es", "No creo que sea buena idea salir ahora, está lloviendo a cántaros."], ["es", "Se me fue el santo al cielo y se me quemó la comida."], ["es", "El gobierno anunció que no subirá los impuestos hasta el próximo año."], ["es", "Vale, tío, luego te llamo y quedamos."],
  ["en", "I can't say I'm not disappointed, but we'll get them next time."], ["en", "This phone costs an arm and a leg, but the camera is insane."], ["en", "The defendant was found not guilty on all but one of the charges."], ["en", "Guys, he's one shot, push him, push him!"],
  ["fr", "J'ai pas du tout envie d'y aller, franchement ça me saoule."], ["fr", "Il pleut des cordes depuis ce matin, on va rester à la maison."], ["de", "Ich verstehe nur Bahnhof, kannst du das noch mal erklären?"], ["de", "Der Zug fällt heute aus, deshalb müssen wir den Bus nehmen."],
  ["uk", "Не переживай, все буде добре, ми щось придумаємо."], ["pl", "To nie mój cyrk, nie moje małpy."], ["it", "In bocca al lupo per l'esame di domani!"], ["pt", "Essa live tá muito massa, galera, bora que bora!"] ];
function ask(args) {
  return new Promise(done => {
    const p = spawn(path.join(engine, "deimos-translator.exe"), [path.join(engine, "translator.js"), path.join(root, "models/translation"), ...args], { stdio: ["pipe", "pipe", "inherit"] });
    const out = []; let i = -1;
    readline.createInterface({ input: p.stdout }).on("line", l => {
      const r = JSON.parse(l); if (i >= 0) out.push(r); else if (!r.ready) { console.log(l); return done([]); }
      if (++i === TEXTS.length) { p.stdin.end(); return done(out); }
      const [from, text] = TEXTS[i]; p.stdin.write(JSON.stringify({ text, from, previous: null, targets: from === "pt" ? ["es"] : ["pt"] }) + "\n");
    });
  });
}
(async () => {
  const runner = path.join(root, "llama-b13893/llama-server.exe"), strong = m => [runner, path.join(root, "models/strong", m + ".gguf")];
  const all = { light: await ask([]), "1.8b": await ask(strong("hymt-1.8b")), "7b": await ask(strong("hymt-7b")) };
  TEXTS.forEach(([l, t], i) => { console.log(`\n[${l}] ${t}`); for (const k in all) { const r = all[k][i]; console.log(`  ${k.padEnd(5)} ${String(Math.round(r.ms)).padStart(5)}ms  ${Object.values(r.out)[0] || "missing " + r.missing}`); } });
  for (const k in all) { const ms = all[k].map(r => r.ms).sort((a, b) => a - b); console.log(`${k}: median ${Math.round(ms[ms.length >> 1])}ms, slowest ${Math.round(ms[ms.length - 1])}ms`); }
})();
