// IteratorBindingInitialization skips value on elisions. IteratorClose
// follows the default and preserves a throw from the binding.
const it: any = {
    [Symbol.iterator]() { return this },
    next() { console.log("next"); return { get value() { console.log("value"); return undefined } } },
    return() { console.log("close"); return {} }
};
const [, a = console.log("default")] = it;
try { const [b = fail()] = it } catch (e) { console.log(e) }
function fail(): never { throw 1 }
const [] = it;
// > next
// > next
// > value
// > default
// > close
// > next
// > value
// > close
// > 1
// > close
