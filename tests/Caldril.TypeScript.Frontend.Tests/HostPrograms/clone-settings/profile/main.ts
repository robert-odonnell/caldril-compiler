const defaults = { tags: ["public"] };
const preview = { tags: defaults.tags.slice() };
preview.tags.push("draft");
console.log(defaults.tags.join(","), preview.tags.join(","));
