
const fs = require("fs");
const cp = require("child_process");
const path = require("path");
const WT = process.argv[2];
const specs = JSON.parse(fs.readFileSync(process.argv[3], "utf8"));

for (const spec of specs) {
  for (const e of spec.edits || []) {
    const p = path.join(WT, e.file);
    let s = fs.readFileSync(p, "utf8");
    const hasCRLF = s.includes("\r\n");
    const normS = hasCRLF ? s.replace(/\r\n/g, "\n") : s;
    const normFind = e.find.replace(/\r\n/g, "\n");
    const normRep = e.replace.replace(/\r\n/g, "\n");
    if (e.replaceAll) {
      if (!normS.includes(normFind)) throw new Error("Bug #" + spec.bug + ": pattern not found in " + e.file + ": " + normFind.slice(0, 80));
      s = normS.split(normFind).join(normRep);
    } else {
      const idx = normS.indexOf(normFind);
      if (idx === -1) throw new Error("Bug #" + spec.bug + ": pattern not found in " + e.file + ": " + normFind.slice(0, 80));
      if (normS.indexOf(normFind, idx + 1) !== -1) throw new Error("Bug #" + spec.bug + ": multiple matches in " + e.file + ": " + normFind.slice(0, 80));
      s = normS.slice(0, idx) + normRep + normS.slice(idx + normFind.length);
    }
    if (hasCRLF) s = s.replace(/\n/g, "\r\n");
    fs.writeFileSync(p, s, "utf8");
  }
  for (const w of spec.writes || []) {
    const p = path.join(WT, w.file);
    fs.mkdirSync(path.dirname(p), { recursive: true });
    fs.writeFileSync(p, w.content, "utf8");
  }
  cp.execFileSync("git", ["add", "-A"], { cwd: WT, stdio: "pipe" });
  cp.execFileSync("git", ["commit", "-m", spec.message], { cwd: WT, stdio: "pipe" });
  const hash = cp.execFileSync("git", ["rev-parse", "--short", "HEAD"], { cwd: WT, encoding: "utf8" }).trim();
  console.log("#" + spec.bug + " " + hash + " " + spec.message);
}
