// `this` is the global object, and in a function that is called without one it is that too, for this is not strict.
this;
const arrow = () => this;
function plain(a: any) { arguments[0] = 1; return [this, a]; }
function strict(this: any, a: any) { "use strict"; return this; }
class Held { [`${this}`] = this; }
(this as any).added = 1;
namespace Space { export const at = this; }
