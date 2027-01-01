// Profile section 6, Timers. Only active entries can reach a cancellation source.
/** @intrinsic fiber_cancel_source_new */
declare function newToken(): number;
/** @intrinsic fiber_cancel */
declare function cancelFiber(tokenId: number): void;
/** @intrinsic fiber_is_cancelled */
declare function isCancelled(tokenId: number): boolean;
/** @intrinsic fiber_spawn_with_cancel */
declare function spawnFiber(f: () => void, tokenId: number): number;
/** @intrinsic fiber_start */
declare function startFiber(fiberId: number): void;
/** @intrinsic timer_wait_ms */
declare function waitMs(ms: number): void;

class Entry {
    running = false;
    cleared = false;
    constructor(public handle: number, public token: number) {}

    cancel(): void {
        this.cleared = true;
        if (!this.running) cancelFiber(this.token);
    }
}

const active: Entry[] = [];
let next = 0;

function remove(handle: number): Entry | undefined {
    for (let i = 0; i < active.length; i++) {
        const entry = active[i];
        if (entry.handle === handle) {
            active.splice(i, 1);
            return entry;
        }
    }
    return undefined;
}

export function clearTimer(handle: number): void {
    const entry = remove(handle);
    if (entry !== undefined) entry.cancel();
}

// VM-FIBER-007 wakes a cancelled sleeper after the wait instruction, so read the token on both
// sides. The fiber starts at once, so its first deadline is taken, and its clock grant checked,
// at the call. Every wait parks, for a delay of zero too (VM-FIBER-009(4)).
function startRepeating(tick: () => void, ms: number, repeat: boolean, token: number): void {
    startFiber(spawnFiber(() => {
        while (!isCancelled(token)) {
            waitMs(ms);
            if (isCancelled(token)) return;
            tick();
            if (!repeat) return;
        }
    }, token));
}

export function startTimer(callback: () => void, delay: number, repeat: boolean): number {
    if (next >= 9007199254740991) throw new RangeError("timer handles exhausted");
    // @caldril-difference TSD-085. spec: TS-TIMER-001(9). A calculation that failed is no delay.
    if (delay !== delay) throw new RangeError("A timer's delay is NaN.");
    // spec: TS-TIMER-001(11). A shorter wait than the one written would fire the timer too early.
    if (delay >= 2147483648) throw new RangeError("A timer's delay is at most 2147483647 milliseconds.");
    const entry = new Entry(++next, newToken());
    const ms = delay > 0 ? Math.trunc(delay) : 0;
    startRepeating(() => {
        if (!repeat) remove(entry.handle);
        entry.running = true;
        try {
            callback();
        } catch (error) {
            if (repeat) remove(entry.handle);
            throw error;
        } finally {
            // Clearing a running interval must let its current callback finish,
            // including any world-service operation the callback is waiting on.
            entry.running = false;
            if (entry.cleared) entry.cancel();
        }
    }, ms, repeat, entry.token);
    active.push(entry);
    return entry.handle;
}
