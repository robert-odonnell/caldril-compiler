// An object gives its array indices first, by number, and then the other keys as they were added.
const counts: Record<string, number> = { "10": 1, b: 2, "2": 3, a: 4 };
counts["1"] = 5;
counts["01"] = 6;
counts["4294967295"] = 7;
counts["4294967294"] = 8;
delete counts["10"];
counts["10"] = 9;
console.log(Object.keys(counts).join(), Object.values(counts).join());
console.log(Object.entries(counts).map(([key, value]) => key + "=" + value).join());
let seen = "";
for (const key in counts) {
    if (key === "2") delete counts["a"];
    seen += key + " ";
}
console.log(seen);
const known = { z: 1, "7": 2, "3": 3, y: 4 };
console.log(Object.keys(known).join(), Object.values(known).join(), JSON.stringify(known));
for (const key in known) console.log(key);
const list = ["x"];
list[list.length] = "y";
list[2] = "z";
console.log(list.length, list.join());
// > 1,2,10,4294967294,b,a,01,4294967295 5,3,9,8,2,4,6,7
// > 1=5,2=3,10=9,4294967294=8,b=2,a=4,01=6,4294967295=7
// > 1 2 10 4294967294 b 01 4294967295 
// > 3,7,z,y 3,2,1,4 {"3":3,"7":2,"z":1,"y":4}
// > 3
// > 7
// > z
// > y
// > 3 x,y,z
