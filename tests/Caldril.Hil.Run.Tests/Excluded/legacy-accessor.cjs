// excludes: members made by code
const point = {};
point.__defineGetter__("x", () => 3);
console.log(point.x, typeof point.__lookupGetter__("x"));
// > 3 function
