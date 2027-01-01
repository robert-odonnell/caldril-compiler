// excludes: an optional member the source does not mention
export {};
// A T can have more than its bound says, and as other types than Partial<T> tells whoever asks for it.
const part = <T extends object>(whole: T): Partial<T> => whole; const seen = part({ name: "Ada", size: 5 }); console.log(seen.name, typeof seen.size);
// > Ada number
