// spec: TS-CLASS-015(2)
class Counts {
    readonly values: Map<string, number>;
    readonly label: string;
    constructor(values = new Map<string, number>(), label = "new") {
        this.values = values;
        this.label = label;
    }
}
const first = new Counts();
first.values.set("x", 1);
console.log(first.label, new Counts().values.size, new Counts(first.values, "used").values.get("x"));
// > new 0 1

class Before {
    readonly name: string;
    constructor(name = "ready") {
        console.log(Object.hasOwn(this, "name"));
        this.name = name;
    }
}
console.log(new Before().name);
// > true
// > ready

// spec: TS-CLASS-015(2). Only the empty definition can disappear.
// Keep each instance's initializer and its position among the keys.
class Bucket {
    values: number[] = [];
    label: string;
    count = 0;
    constructor(label = "items") { this.label = label; }
}
const bucket = new Bucket();
bucket.values.push(1);
const next = new Bucket("next");
console.log(next.label, next.values.length, bucket.values.length, Object.keys(bucket).join(","));
// > next 0 1 values,label,count
