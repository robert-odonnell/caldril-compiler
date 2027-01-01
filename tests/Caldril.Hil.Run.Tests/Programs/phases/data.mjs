// ECMA-262 16.2, import attributes and synthetic modules.
import values from "./list.json" with { type: "json" };
import text from "./label.txt" with { type: "text" };
import bytes from "./label.txt" with { type: "bytes" };
console.log(text, bytes[0], values[1]);
const again = await import("./list.json", { with: { type: "json" } });
console.log(values === again.default);
// > One 79 5
// > true
