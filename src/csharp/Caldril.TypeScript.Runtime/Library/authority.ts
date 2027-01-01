// The type of a program's capabilities. The compiler finds it by the role it declares
// (VM-LOAD-009(6)), and gives it to every binding of the authority table. Its values are the VM's
// own: it has no members, and only the VM makes one.

// VM-CAP-002. What a binding grants is named by S, one of the classes below.
/** @intrinsic role(Capability) */
export interface Capability<S> {}

// The host's console (console.log, console.error).
export class ConsoleService {}

// One spawned isolate, to join or cancel (VM-ISO-010).
export class Supervision {}

// The box an isolate's requests arrive in, and the right to send to it (Lowerer.Isolates.cs).
export class Mailbox {}
