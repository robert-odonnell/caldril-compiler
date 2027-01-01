// Each byte holds a palette index in the high two bits and length minus one
// in the low six. Runs never cross the boundary between two scanlines.
const palette = ".:o#";
const maxRun = 64;

function encode(row: string): number[] {
  const bytes: number[] = [];
  let start = 0;
  while (start < row.length) {
    const pixel = row[start];
    const index = palette.indexOf(pixel);
    if (index < 0) throw new Error(`unknown pixel at ${start}`);
    let end = start + 1;
    while (end < row.length && end - start < maxRun && row[end] === pixel) {
      end++;
    }
    bytes.push((index << 6) | (end - start - 1));
    start = end;
  }
  return bytes;
}

function decode(bytes: readonly number[], width: number): string {
  let row = "";
  for (const byte of bytes) {
    if (!Number.isInteger(byte) || byte < 0 || byte > 255) {
      throw new Error(`invalid byte ${byte}`);
    }
    const length = (byte & 63) + 1;
    if (row.length + length > width) throw new Error("scanline overflow");
    row += palette[byte >>> 6].repeat(length);
  }
  if (row.length !== width) throw new Error("short scanline");
  return row;
}

function picture(rows: string[]): void {
  let pixels = 0;
  let packed = 0;
  for (const row of rows) {
    const bytes = encode(row);
    const copy = decode(bytes, row.length);
    if (copy !== row) throw new Error("image changed during packing");
    const hex = bytes.map(byte => byte.toString(16).padStart(2, "0"));
    console.log(`  bytes [${hex.join(" ")}]`);
    console.log(`  image [${copy}]`);
    pixels += row.length;
    packed += bytes.length;
  }
  console.log(`${pixels} pixels, ${packed} bytes`);
}

picture([
  "..::::..",
  ".:oooo:.",
  ":o####o:",
  ":o####o:",
  ".:oooo:.",
  "..::::..",
]);

picture([
  "",
  "#".repeat(64),
  ":".repeat(65),
  ".:o#".repeat(4),
]);

try {
  encode(".. ..");
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}

for (const [byte, width] of [[256, 1], [2, 2], [0, 4]]) {
  try {
    decode([byte], width);
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log(error.message);
  }
}
