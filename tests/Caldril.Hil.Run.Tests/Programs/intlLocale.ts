// ECMA-402 9.2.1 CanonicalizeLocaleList and Intl.Locale.prototype.baseName.
const locale = new Intl.Locale("fr-ca-u-nu-latn");
console.log(locale.baseName, locale.numberingSystem);
console.log(Intl.getCanonicalLocales(["fr-ca", locale, "FR-CA"]).join("/"));
try { Intl.getCanonicalLocales(["en_US"]); } catch (e) { console.log(e.name); }
// > fr-CA latn
// > fr-CA/fr-CA-u-nu-latn
// > RangeError
