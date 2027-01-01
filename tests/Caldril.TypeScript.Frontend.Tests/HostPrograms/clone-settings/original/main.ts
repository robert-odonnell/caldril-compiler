const defaults = { tags: ["public"] };
const preview = structuredClone(defaults);
preview.tags.push("draft");
console.log(defaults.tags.join(","), preview.tags.join(","));
