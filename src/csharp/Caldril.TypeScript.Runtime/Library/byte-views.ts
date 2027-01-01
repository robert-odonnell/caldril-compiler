// INTRINSIC-013(1): the classes of the VM's byte buffers and views. The VM finds each by its role,
// and their contents are reached only through the byte-storage intrinsics.
/** @intrinsic role(ArrayBuffer) */
export class ArrayBufferValue {}
/** @intrinsic role(Int8Array) */
export class Int8ArrayValue {}
/** @intrinsic role(Uint8Array) */
export class Uint8ArrayValue {}
/** @intrinsic role(Uint8ClampedArray) */
export class Uint8ClampedArrayValue {}
/** @intrinsic role(Int16Array) */
export class Int16ArrayValue {}
/** @intrinsic role(Uint16Array) */
export class Uint16ArrayValue {}
/** @intrinsic role(Int32Array) */
export class Int32ArrayValue {}
/** @intrinsic role(Uint32Array) */
export class Uint32ArrayValue {}
/** @intrinsic role(Float32Array) */
export class Float32ArrayValue {}
/** @intrinsic role(Float64Array) */
export class Float64ArrayValue {}
/** @intrinsic role(BigInt64Array) */
export class BigInt64ArrayValue {}
/** @intrinsic role(BigUint64Array) */
export class BigUint64ArrayValue {}
/** @intrinsic role(DataView) */
export class DataViewValue {}
