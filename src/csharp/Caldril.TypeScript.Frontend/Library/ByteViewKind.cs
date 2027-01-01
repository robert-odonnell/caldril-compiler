namespace Caldril.TypeScript.Frontend.Library;

// INTRINSIC-013(1): the VM's byte-storage kinds, including 0 for a buffer.
internal enum ByteViewKind
{
    ArrayBuffer,
    Int8Array,
    Uint8Array,
    Uint8ClampedArray,
    Int16Array,
    Uint16Array,
    Int32Array,
    Uint32Array,
    Float32Array,
    Float64Array,
    BigInt64Array,
    BigUint64Array,
    DataView,
}

internal static class ByteViewKinds
{
    public static bool IsTypedArray(this ByteViewKind kind) =>
        kind is > ByteViewKind.ArrayBuffer and < ByteViewKind.DataView;

    public static bool IsBigInt(this ByteViewKind kind) =>
        kind is ByteViewKind.BigInt64Array or ByteViewKind.BigUint64Array;

    public static int Width(this ByteViewKind kind) => kind switch
    {
        ByteViewKind.Int16Array or ByteViewKind.Uint16Array => 2,
        ByteViewKind.Int32Array or ByteViewKind.Uint32Array or ByteViewKind.Float32Array => 4,
        ByteViewKind.Float64Array or ByteViewKind.BigInt64Array or ByteViewKind.BigUint64Array => 8,
        _ => 1,
    };

    public static string RuntimeName(this ByteViewKind kind) => kind.ToString() + "Value";
}
