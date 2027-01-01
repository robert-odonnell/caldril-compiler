const scores = new Map<string, number>();
scores.set("a", 3);
const tags = new Set([1, 2, 1]);
const costs: Record<string, number> = {};
const key = "tea";
costs[key] = 5;
console.log(scores.get("a") ?? 0, scores.has("b"), tags.size, tags.delete(2), costs[key]);
// > 3 false 2 true 5
