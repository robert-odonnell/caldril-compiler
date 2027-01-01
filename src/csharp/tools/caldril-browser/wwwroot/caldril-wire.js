// The world-service wire format, for a service a page answers
// (CONTRACT-SERVICE-004).
//
// Fields appear in contract order and are read in sequence: an i32 is four
// little-endian bytes and an i64 eight, an f32 and f64 their IEEE 754 bit
// patterns, and a string or bytes field a four-byte length followed by that
// many bytes. A record is its own fields inline; a list is a four-byte element
// count and then that many elements.
//
// This is another implementation of the same format, beside the host
// library's ServiceWire.cs and the runtime library's service.ts. That is the
// point of a wire format: a side can be written from the specification alone.

export class WireFormatError extends Error {
    constructor(message) {
        super(message);
        this.name = 'WireFormatError';
    }
}

export class ServiceReader {
    #bytes;
    #view;
    #cursor = 0;

    constructor(bytes) {
        this.#bytes = bytes;
        this.#view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    }

    /** Bytes after the fields read so far. A decoder ignores them. */
    get remaining() {
        return this.#bytes.byteLength - this.#cursor;
    }

    readI32() { return this.#view.getInt32(this.#take(4), true); }
    readI64() { return this.#view.getBigInt64(this.#take(8), true); }
    readF32() { return this.#view.getFloat32(this.#take(4), true); }
    readF64() { return this.#view.getFloat64(this.#take(8), true); }

    /** An i32 carrying 0 or 1: the wire has no boolean. */
    readBool() { return this.readI32() !== 0; }

    readBytes() {
        const length = this.#view.getUint32(this.#take(4), true);
        // Checked before the cursor moves, so a length near 2^32 cannot wrap
        // into a plausible-looking offset.
        if (length > this.remaining)
            throw new WireFormatError("a field's length runs past the end of the message");
        const at = this.#take(length);
        return this.#bytes.subarray(at, at + length);
    }

    readString() { return new TextDecoder().decode(this.readBytes()); }

    /** The element count a list field begins with. */
    readCount() {
        const count = this.#view.getUint32(this.#take(4), true);
        if (count > this.remaining)
            throw new WireFormatError('a list declares more elements than the message can hold');
        return count;
    }

    #take(count) {
        if (this.remaining < count) throw new WireFormatError('the message ends inside a field');
        const at = this.#cursor;
        this.#cursor += count;
        return at;
    }
}

export class ServiceWriter {
    #bytes = new Uint8Array(64);
    #length = 0;

    writeI32(value) { this.#view(4).setInt32(this.#advance(4), value, true); }
    writeI64(value) { this.#view(8).setBigInt64(this.#advance(8), BigInt(value), true); }
    writeF32(value) { this.#view(4).setFloat32(this.#advance(4), value, true); }
    writeF64(value) { this.#view(8).setFloat64(this.#advance(8), value, true); }
    writeBool(value) { this.writeI32(value ? 1 : 0); }
    writeCount(count) { this.writeI32(count); }

    writeBytes(value) {
        this.writeI32(value.byteLength);
        this.#reserve(value.byteLength);
        this.#bytes.set(value, this.#advance(value.byteLength));
    }

    writeString(value) { this.writeBytes(new TextEncoder().encode(value)); }

    toBytes() { return this.#bytes.slice(0, this.#length); }

    #view(count) {
        this.#reserve(count);
        return new DataView(this.#bytes.buffer, this.#bytes.byteOffset, this.#bytes.byteLength);
    }

    #advance(count) {
        const at = this.#length;
        this.#length += count;
        return at;
    }

    #reserve(count) {
        if (this.#length + count <= this.#bytes.byteLength) return;
        let capacity = this.#bytes.byteLength * 2;
        while (capacity < this.#length + count) capacity *= 2;
        const grown = new Uint8Array(capacity);
        grown.set(this.#bytes.subarray(0, this.#length));
        this.#bytes = grown;
    }
}

/**
 * The rights a contract's operations are admitted by, as the Host ABI numbers
 * them (caldril_host.h). They are bit positions and not a dense sequence, so they
 * are written out rather than counted.
 */
export const Rights = {
    delegate: 1 << 2,
    invoke: 1 << 4,
    read: 1 << 5,
    write: 1 << 6,
};

/**
 * Builds a dispatcher from a table of operations, each saying how to read its
 * request and write its answer. One decoder, so a table of twenty operations
 * is twenty lines and not twenty copies of the same eight.
 */
export function dispatcher(operations) {
    return (op, request) => {
        const operation = operations[op];
        // The machine admits only operations the declared contract carries, so
        // reaching here means the table and the declaration disagree.
        if (!operation) return { error: 0x7fffffff };

        let args;
        try {
            const reader = new ServiceReader(request);
            args = operation.request.map((read) => read(reader));
        } catch {
            return { error: 1 };
        }

        const encode = (result) => {
            try {
                if (!operation.response) return new Uint8Array(0);
                const writer = new ServiceWriter();
                operation.response(writer, result);
                return writer.toBytes();
            } catch { return { error: 0x7fffffff }; }
        };
        try {
            const result = operation.call(...args);
            return result && typeof result.then === 'function'
                ? Promise.resolve(result).then(encode, () => ({ error: 3 }))
                : encode(result);
        } catch {
            return { error: 3 };
        }
    };
}

/** Field readers and writers, named as a contract names its types. */
export const read = {
    i32: (r) => r.readI32(),
    i64: (r) => r.readI64(),
    f32: (r) => r.readF32(),
    f64: (r) => r.readF64(),
    bool: (r) => r.readBool(),
    string: (r) => r.readString(),
    bytes: (r) => r.readBytes(),
};

export const write = {
    i32: (w, v) => w.writeI32(v),
    i64: (w, v) => w.writeI64(v),
    f32: (w, v) => w.writeF32(v),
    f64: (w, v) => w.writeF64(v),
    bool: (w, v) => w.writeBool(v),
    string: (w, v) => w.writeString(v),
    bytes: (w, v) => w.writeBytes(v),
};
