// excludes: a value only said to be something simple
export {};
const data: unknown = 7, text = data as string; console.log(typeof text, text === "7");
// > number false
