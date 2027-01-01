// The ordered table helpers allocate these templates with their fields in declaration order.
// A cleared entry releases both its key and its value.
export class TableEntry<K, V> {
    constructor(public key: K, public value: V) {}
}

// Each collection answers `<>held`, which the compiler gives it (Lowerer.ShownTexts.cs): its kind and then what it holds,
// for a print that does not know its type arguments.

// A host reads and builds a map through this role, by these field names (native_values::mapFields in
// the VM; CONTRACT-NATIVES-004(6)). It leaves `slots` empty, and the next lookup indexes the table.
/** @intrinsic role(Map) */
export class Map<K, V> {
    entries: (TableEntry<K, V> | undefined)[] = [];
    hashes: number[] = [];
    order: number[] = [];
    live: boolean[] = [];
    slots: number[] = [];
    used = 0;
    size = 0;
    next = 0;
    // A dictionary has this storage too, with string keys, and prints as an object does.
    isDictionary = false;
}

export class Set<K> {
    entries: (TableEntry<K, boolean> | undefined)[] = [];
    hashes: number[] = [];
    order: number[] = [];
    live: boolean[] = [];
    slots: number[] = [];
    used = 0;
    size = 0;
    next = 0;
}

export class WeakMap<K, V> {
    constructor(public table: object) {}
}

export class WeakSet<K> {
    constructor(public table: object) {}
}
