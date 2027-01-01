// The order in which an object gives its keys: the array indices by number, and then the others as they were added
// (ECMAScript, OrdinaryOwnPropertyKeys). A dictionary keeps every key as it was added, so whoever lists them asks here.

function index(key: string): number {
    const size = key.byte_length();
    if (size === 0 || size > 10) return -1;
    let value = 0;
    for (let at = 0; at < size; ++at) {
        const digit = key.byte_at(at) - 48;
        if (digit < 0 || digit > 9 || (digit === 0 && at === 0 && size > 1)) return -1;
        value = value * 10 + digit;
    }
    return value < 4294967295 ? value : -1;
}

// The keys themselves where there is no index among them.
export function ordered(keys: string[]): string[] {
    const indices: number[] = [];
    for (const key of keys) {
        const at = index(key);
        if (at >= 0) indices.push(at);
    }
    if (indices.length === 0) return keys;
    indices.sort((a, b) => a - b);
    const found: string[] = [];
    for (const at of indices) found.push(String(at));
    for (const key of keys) if (index(key) < 0) found.push(key);
    return found;
}
