const o = { "[Symbol.iterator]": 1, [Symbol.iterator]: 2, "#p": 3 };
console.log(o["[Symbol.iterator]"], o[Symbol.iterator], o["#p"], "#p" in o);
// > 1 2 3 true
