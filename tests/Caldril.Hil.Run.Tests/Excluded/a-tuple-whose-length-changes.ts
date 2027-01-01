// excludes: a tuple whose length changes
export {};
const pair: [number, number] = [1, 2]; pair.push(3); pair.shift(); pair.pop(); pair.pop(); console.log(pair.length, pair[0]);
// > 0 undefined
