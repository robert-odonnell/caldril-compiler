import { charWidth, clusters, padTo, textWidth, truncate } from "./width.ts";
import { justify, wrapText } from "./wrap.ts";
import type { WrapOptions } from "./wrap.ts";

function frame(lines: readonly string[], width: number): void {
  console.log("+" + "-".repeat(width) + "+");
  for (const line of lines) {
    console.log("|" + padTo(line, width) + "|" + (textWidth(line) > width ? " overflow" : ""));
  }
  console.log("+" + "-".repeat(width) + "+");
}

function options(width: number, overrides: Partial<WrapOptions> = {}): WrapOptions {
  return { width, indent: "", hangingIndent: "", breakLongWords: true, ...overrides };
}

const decomposed = "Café society: résumés, piñatas and ärger, all typed with combining marks.";
const cjk = "東京タワーは高さ333メートルの電波塔です。「展望台」からは富士山が見えます。";
const mixed = "Release 2.4 (リリース) adds 全角 text support and fixes the wrapping of 한국어 words.";

console.log("-- widths");
for (const sample of ["naïve", "naïve", "東京", "ｆｕｌｌ", "한국어", "ą́b"]) {
  console.log(
    "'" +
      sample +
      "' code points " +
      String(Array.from(sample).length) +
      ", clusters " +
      String(clusters(sample).length) +
      ", columns " +
      String(textWidth(sample)),
  );
}
console.log("tab " + String(charWidth("\t")) + ", space " + String(charWidth(" ")) + ", ー " + String(charWidth("ー")));

console.log("-- decomposed accents at 24");
frame(wrapText(decomposed, options(24)), 24);

console.log("-- cjk at 20");
frame(wrapText(cjk, options(20)), 20);

console.log("-- mixed at 22, hanging indent");
frame(wrapText(mixed, options(22, { indent: "* ", hangingIndent: "  " })), 22);

console.log("-- long words at 10");
const long = "an extraordinarily incomprehensible 配送センター受付 x";
frame(wrapText(long, options(10)), 10);
frame(wrapText(long, options(10, { breakLongWords: false })), 10);

console.log("-- paragraphs and justification at 30");
const two = "Pack my box with five dozen liquor jugs, then weigh it.\n\nSecond paragraph, short.";
const wrapped = wrapText(two, options(30));
frame(
  wrapped.map((line, index) => {
    const lastOfParagraph = index === wrapped.length - 1 || wrapped[index + 1] === "";
    return lastOfParagraph ? line : justify(line, 30);
  }),
  30,
);

console.log("-- truncation");
for (const width of [40, 16, 9, 4]) {
  console.log("[" + padTo(truncate("東京タワー: Tokyo Tower", width, "…"), width) + "] " + String(width));
}
console.log("[" + truncate("résumé", 5, "...") + "]");
