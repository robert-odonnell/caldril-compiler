interface Box<T> { item: T }
function box<T>(item: T): Box<T> { return { item }; }
const entry = box(3);
console.log([...[entry]]);
// > [{ item: 3 }]
