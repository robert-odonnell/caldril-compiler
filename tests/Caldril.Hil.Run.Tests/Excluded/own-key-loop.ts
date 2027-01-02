// excludes: `for in`
export {};
const scores: Record<string, number> = { home: 7, away: 5 };
for (const key in scores) console.log(key, scores[key]);
// > home 7
// > away 5
