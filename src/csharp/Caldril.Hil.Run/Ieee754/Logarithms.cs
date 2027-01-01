// Arithmetic from caldril-vm/third_party/ieee754. See LICENSE.
// Copyright (C) 1993 by Sun Microsystems, Inc. All rights reserved.
// Copyright 2016 the V8 project authors. All rights reserved.

namespace Caldril.Hil.Run;

internal static partial class Ieee754
{
    internal static double Log(double x)
    {
        const double ln2_hi = 6.93147180369123816490e-01,
                ln2_lo = 1.90821492927058770002e-10,
                two54 = 1.80143985094819840000e+16,
                Lg1 = 6.666666666666735130e-01,
                Lg2 = 3.999999999940941908e-01,
                Lg3 = 2.857142874366239149e-01,
                Lg4 = 2.222219843214978396e-01,
                Lg5 = 1.818357216161805012e-01,
                Lg6 = 1.531383769920937332e-01,
                Lg7 = 1.479819860511658591e-01;
        const double zero = 0.0;
        double hfsq, f, s, z, R, w, t1, t2, dk;
        int k, hx, i, j;
        uint lx;
        hx = High(x);
        lx = Low(x);
        k = 0;
        if (hx < 0x00100000)
        {
            if (((hx & 0x7FFFFFFF) | (int)lx) == 0)
            {
                return -double.PositiveInfinity;
            }
            if (hx < 0)
            {
                return double.NaN;
            }
            k -= 54;
            x *= two54;
            hx = High(x);
        }
        if (hx >= 0x7FF00000) return x + x;
        k += (hx >> 20) - 1023;
        hx &= 0x000FFFFF;
        i = (hx + 0x95F64) & 0x100000;
        x = Words(hx | (i ^ 0x3FF00000), Low(x));
        k += (i >> 20);
        f = x - 1.0;
        if ((0x000FFFFF & (2 + hx)) < 3)
        {
            if (f == zero)
            {
                if (k == 0)
                {
                    return zero;
                }
                else
                {
                    dk = (double)(k);
                    return dk * ln2_hi + dk * ln2_lo;
                }
            }
            R = f * f * (0.5 - 0.33333333333333333 * f);
            if (k == 0)
            {
                return f - R;
            }
            else
            {
                dk = (double)(k);
                return dk * ln2_hi - ((R - dk * ln2_lo) - f);
            }
        }
        s = f / (2.0 + f);
        dk = (double)(k);
        z = s * s;
        i = hx - 0x6147A;
        w = z * z;
        j = 0x6B851 - hx;
        t1 = w * (Lg2 + w * (Lg4 + w * Lg6));
        t2 = z * (Lg1 + w * (Lg3 + w * (Lg5 + w * Lg7)));
        i |= j;
        R = t2 + t1;
        if (i > 0)
        {
            hfsq = 0.5 * f * f;
            if (k == 0)
                return f - (hfsq - s * (hfsq + R));
            else
                return dk * ln2_hi - ((hfsq - (s * (hfsq + R) + dk * ln2_lo)) - f);
        }
        else
        {
            if (k == 0)
                return f - s * (f - R);
            else
                return dk * ln2_hi - ((s * (f - R) - dk * ln2_lo) - f);
        }
    }

    internal static double Log1p(double x)
    {
        const double ln2_hi = 6.93147180369123816490e-01,
                ln2_lo = 1.90821492927058770002e-10,
                two54 = 1.80143985094819840000e+16,
                Lp1 = 6.666666666666735130e-01,
                Lp2 = 3.999999999940941908e-01,
                Lp3 = 2.857142874366239149e-01,
                Lp4 = 2.222219843214978396e-01,
                Lp5 = 1.818357216161805012e-01,
                Lp6 = 1.531383769920937332e-01,
                Lp7 = 1.479819860511658591e-01;
        const double zero = 0.0;
        double hfsq, f = 0, c = 0, s, z, R, u;
        int k, hx, hu = 0, ax;
        hx = High(x);
        ax = hx & 0x7FFFFFFF;
        k = 1;
        if (hx < 0x3FDA827A)
        {
            if (ax >= 0x3FF00000)
            {
                if (x == -1.0)
                    return -double.PositiveInfinity;
                else
                    return double.NaN;
            }
            if (ax < 0x3E200000)
            {
                if (two54 + x > zero
                        && ax < 0x3C900000)
                    return x;
                else
                    return x - x * x * 0.5;
            }
            if (hx > 0 || hx <= unchecked((int)0xBFD2BEC4))
            {
                k = 0;
                f = x;
                hu = 1;
            }
        }
        if (hx >= 0x7FF00000) return x + x;
        if (k != 0)
        {
            if (hx < 0x43400000)
            {
                u = 1.0 + x;
                hu = High(u);
                k = (hu >> 20) - 1023;
                c = (k > 0) ? 1.0 - (u - x) : x - (u - 1.0);
                c /= u;
            }
            else
            {
                u = x;
                hu = High(u);
                k = (hu >> 20) - 1023;
                c = 0;
            }
            hu &= 0x000FFFFF;
            if (hu < 0x6A09E)
            {
                u = Words(hu | 0x3FF00000, Low(u));
            }
            else
            {
                k += 1;
                u = Words(hu | 0x3FE00000, Low(u));
                hu = (0x00100000 - hu) >> 2;
            }
            f = u - 1.0;
        }
        hfsq = 0.5 * f * f;
        if (hu == 0)
        {
            if (f == zero)
            {
                if (k == 0)
                {
                    return zero;
                }
                else
                {
                    c += k * ln2_lo;
                    return k * ln2_hi + c;
                }
            }
            R = hfsq * (1.0 - 0.66666666666666666 * f);
            if (k == 0)
                return f - R;
            else
                return k * ln2_hi - ((R - (k * ln2_lo + c)) - f);
        }
        s = f / (2.0 + f);
        z = s * s;
        R = z * (Lp1 +
                          z * (Lp2 + z * (Lp3 + z * (Lp4 + z * (Lp5 + z * (Lp6 + z * Lp7))))));
        if (k == 0)
            return f - (hfsq - s * (hfsq + R));
        else
            return k * ln2_hi - ((hfsq - (s * (hfsq + R) + (k * ln2_lo + c))) - f);
    }

    private const double Lg1 = 6.666666666666735130e-01,
            Lg2 = 3.999999999940941908e-01,
            Lg3 = 2.857142874366239149e-01,
            Lg4 = 2.222219843214978396e-01,
            Lg5 = 1.818357216161805012e-01,
            Lg6 = 1.531383769920937332e-01,
            Lg7 = 1.479819860511658591e-01;
    static double LogKernel(double f)
    {
        double hfsq, s, z, R, w, t1, t2;
        s = f / (2.0 + f);
        z = s * s;
        w = z * z;
        t1 = w * (Lg2 + w * (Lg4 + w * Lg6));
        t2 = z * (Lg1 + w * (Lg3 + w * (Lg5 + w * Lg7)));
        R = t2 + t1;
        hfsq = 0.5 * f * f;
        return s * (hfsq + R);
    }

    internal static double Log2(double x)
    {
        const double two54 = 1.80143985094819840000e+16,
                ivln2hi = 1.44269504072144627571e+00,
                ivln2lo = 1.67517131648865118353e-10;
        double f, hfsq, hi, lo, r, val_hi, val_lo, w, y;
        int i, k, hx;
        uint lx;
        hx = High(x);
        lx = Low(x);
        k = 0;
        if (hx < 0x00100000)
        {
            if (((hx & 0x7FFFFFFF) | (int)lx) == 0)
            {
                return -double.PositiveInfinity;
            }
            if (hx < 0)
            {
                return double.NaN;
            }
            k -= 54;
            x *= two54;
            hx = High(x);
        }
        if (hx >= 0x7FF00000) return x + x;
        if (hx == 0x3FF00000 && lx == 0) return 0.0;
        k += (hx >> 20) - 1023;
        hx &= 0x000FFFFF;
        i = (hx + 0x95F64) & 0x100000;
        x = Words(hx | (i ^ 0x3FF00000), Low(x));
        k += (i >> 20);
        y = (double)(k);
        f = x - 1.0;
        hfsq = 0.5 * f * f;
        r = LogKernel(f);
        hi = f - hfsq;
        hi = Words(High(hi), 0);
        lo = (f - hi) - hfsq + r;
        val_hi = hi * ivln2hi;
        val_lo = (lo + hi) * ivln2lo + lo * ivln2hi;
        w = y + val_hi;
        val_lo += (y - w) + val_hi;
        val_hi = w;
        return val_lo + val_hi;
    }

    internal static double Log10(double x)
    {
        const double two54 = 1.80143985094819840000e+16,
                ivln10 = 4.34294481903251816668e-01,
                log10_2hi = 3.01029995663611771306e-01,
                log10_2lo = 3.69423907715893078616e-13;
        double y;
        int i, k, hx;
        uint lx;
        hx = High(x);
        lx = Low(x);
        k = 0;
        if (hx < 0x00100000)
        {
            if (((hx & 0x7FFFFFFF) | (int)lx) == 0)
            {
                return -double.PositiveInfinity;
            }
            if (hx < 0)
            {
                return double.NaN;
            }
            k -= 54;
            x *= two54;
            hx = High(x);
            lx = Low(x);
        }
        if (hx >= 0x7FF00000) return x + x;
        if (hx == 0x3FF00000 && lx == 0) return 0.0;
        k += (hx >> 20) - 1023;
        i = k >>> 31;
        hx = (hx & 0x000FFFFF) | ((0x3FF - i) << 20);
        y = k + i;
        x = Words(hx, Low(x));
        x = Words(High(x), lx);
        double z = y * log10_2lo + ivln10 * Log(x);
        return z + y * log10_2hi;
    }
}
