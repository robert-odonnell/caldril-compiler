// spec: TS-ITERATION-007(11), CMP-HIL-022(2)
function codes(text: string) {
    let s = "";
    for (const c of text) {
        const n = c.codePointAt(0) ?? -1;
        if (n === 120) continue;
        s += n.toString(16).padStart(4, "0") + " ";
    }
    return s.trim();
}
console.log(codes("Ax𐐀\ud800Z\udfff"));
console.log("X".padEnd(3, ".") + "abcd".padStart(2, "."));
// > 0041 10400 d800 005a dfff
// > X..abcd
