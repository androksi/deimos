// Converts the official sherpa-onnx C# bindings (C# 10) to C# 5 so the
// compiler that ships with Windows can build them.
const fs = require("fs"), path = require("path");
const [src, dst] = process.argv.slice(2);
for (const f of fs.readdirSync(src).filter(f => f.endsWith(".cs") && f !== "NativeResources.cs")) {
  let s = fs.readFileSync(path.join(src, f), "utf8").replace(/^\uFEFF/, "").replace(/\r/g, "");
  const names = [...s.matchAll(/public struct (\w+)/g)].map(m => m[1]);
  for (const n of names) s = s.replace(new RegExp(`\\n\\s*public ${n}\\(\\)\\s*\\{[^}]*\\}`), "");
  s = s.replace(/=>\s*([^;]+);/g, "{ get { return $1; } }");
  fs.writeFileSync(path.join(dst, f), "\uFEFF" + s);
}
