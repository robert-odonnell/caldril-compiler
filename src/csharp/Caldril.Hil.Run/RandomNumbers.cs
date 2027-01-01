namespace Caldril.Hil.Run;

// spec: TS-TEXT-009(1), TS-TEXT-009(2). SplitMix64 fills the four
// words of xoshiro256**. The high 53 bits give a number in [0, 1).
internal sealed class RandomNumbers
{
    private ulong seeds;
    private ulong a, b, c, d;

    internal RandomNumbers(ulong seed)
    {
        seeds = seed;
        a = NextSeed();
        b = NextSeed();
        c = NextSeed();
        d = NextSeed();
    }

    internal double Next()
    {
        var bits = unchecked(BitOperations.RotateLeft(b * 5, 7) * 9);
        var shift = b << 17;
        c ^= a;
        d ^= b;
        b ^= c;
        a ^= d;
        c ^= shift;
        d = BitOperations.RotateLeft(d, 45);
        return (bits >> 11) * (1.0 / (1UL << 53));
    }

    // spec: TS-TEXT-009(5). Drawing a number leaves the next seed alone.
    internal ulong NextSeed()
    {
        unchecked
        {
            seeds += 0x9e3779b97f4a7c15;
            var x = seeds;
            x = (x ^ (x >> 30)) * 0xbf58476d1ce4e5b9;
            x = (x ^ (x >> 27)) * 0x94d049bb133111eb;
            return x ^ (x >> 31);
        }
    }
}
