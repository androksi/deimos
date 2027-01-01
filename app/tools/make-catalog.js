// Builds src/catalog.json: the pinned list of model files the app may download.
// Usage: node make-catalog.js <translations-models records.json> <output>
const fs = require("fs");
const [input, output] = process.argv.slice(2);
const groups = {};
for (const r of JSON.parse(fs.readFileSync(input)).data) {
  const pair = r.fromLang + "-" + r.toLang;
  ((groups[pair] = groups[pair] || {})[r.version] = groups[pair][r.version] || []).push(r);
}
const rank = (v, rows) => {
  const f = rows[0].filter_expression || "";
  const tier = /a\d+$/.test(v) ? 0 : f.includes("nightly") ? 1 : 2; // prefer released versions
  return tier * 1000 + parseFloat(v) * 10;
};
const pairs = {};
for (const [pair, versions] of Object.entries(groups)) {
  const [v, rows] = Object.entries(versions).sort((a, b) => rank(...b) - rank(...a))[0];
  pairs[pair] = rows.map(r => ({ type: r.fileType, size: r.attachment.size, sha256: r.attachment.hash, path: r.attachment.location }));
  if (!rows.some(r => r.fileType === "model")) throw new Error(pair + " " + v + " has no model");
}
fs.writeFileSync(output, JSON.stringify({
  base: "https://firefox-settings-attachments.cdn.mozilla.net/",
  asr: {
    url: "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2",
    folder: "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8", size: 488140948,
    sha256: "45894326b0394a80b928be7f80dad937e94275acd0ebbd8de356c95f4d539f9d",
  },
  pairs,
}));
console.log(Object.keys(pairs).length + " pairs");
