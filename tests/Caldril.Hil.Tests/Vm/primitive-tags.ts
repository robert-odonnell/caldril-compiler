// spec: CMP-HIL-011(4). A primitive tag can be tested directly, but
// typeof null is "object" and a stored tag survives reassignment.
function tags(x: unknown): string {
    const before = typeof x;
    const same = typeof x === "number" || "string" === typeof x;
    x = undefined;
    return before + ":" + same + ":" + (typeof x !== "undefined");
}
console.log(tags(null), tags(1), tags(""), tags(false));
// > object:false:false number:true:false string:true:false boolean:false:false
