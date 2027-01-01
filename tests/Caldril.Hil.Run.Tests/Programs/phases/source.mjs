// Source phase imports, GetModuleSource of a source text module.
try { await import.source("./give.mjs"); }
catch (error) { console.log(error.name); }
// > SyntaxError
