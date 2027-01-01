// excludes: key that is not there
export {};
const prices: Record<string, number> = { tea: 2 }; const cake = prices["cake"]; console.log(cake + 1);
// > NaN
