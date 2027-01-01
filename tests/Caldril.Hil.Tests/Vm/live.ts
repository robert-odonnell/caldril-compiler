const tags = new Set([1, 2]);
for (const tag of tags) {
    console.log(tag);
    if (tag === 1) { tags.delete(2); tags.add(3); }
}
const original = { a: 5, b: 6 };
const copy = { ...original, b: 7 };
console.log(copy.a, copy.b, original.b);
// > 1
// > 3
// > 5 7 6
