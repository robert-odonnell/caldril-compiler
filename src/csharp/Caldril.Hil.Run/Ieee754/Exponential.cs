// Arithmetic from caldril-vm/third_party/ieee754. See LICENSE.
// Copyright (C) 1993 by Sun Microsystems, Inc. All rights reserved.
// Copyright 2016 the V8 project authors. All rights reserved.

namespace Caldril.Hil.Run;

internal static partial class Ieee754
{
    internal static double Exp(double x)
    {
        const double one = 1.0;
        double[] halF = {0.5, -0.5};
        const double o_threshold = 7.09782712893383973096e+02,
                u_threshold = -7.45133219101941108420e+02;
        double[] ln2HI = {6.93147180369123816490e-01,
                    -6.93147180369123816490e-01};
        double[] ln2LO = {1.90821492927058770002e-10,
                    -1.90821492927058770002e-10};
        const double invln2 = 1.44269504088896338700e+00,
                P1 = 1.66666666666666019037e-01,
                P2 = -2.77777777770155933842e-03,
                P3 = 6.61375632143793436117e-05,
                P4 = -1.65339022054652515390e-06,
                P5 = 4.13813679705723846039e-08,
                E = 2.718281828459045;
        double huge = 1.0e+300,
                twom1000 = 9.33263618503218878990e-302,
                two1023 = 8.988465674311579539e307;
        double y, hi = 0.0, lo = 0.0, c, t, twopk;
        int k = 0, xsb;
        int hx;
        hx = High(x);
        xsb = (hx >> 31) & 1;
        hx &= 0x7FFFFFFF;
        if (hx >= 0x40862E42)
        {
            if (hx >= 0x7FF00000)
            {
                uint lx;
                lx = Low(x);
                if (((hx & 0xFFFFF) | (int)lx) != 0)
                    return x + x;
                else
                    return (xsb == 0) ? x : 0.0;
            }
            if (x > o_threshold) return huge * huge;
            if (x < u_threshold) return twom1000 * twom1000;
        }
        if (hx > 0x3FD62E42)
        {
            if (hx < 0x3FF0A2B2)
            {
                if (x == 1.0) return E;
                hi = x - ln2HI[xsb];
                lo = ln2LO[xsb];
                k = 1 - xsb - xsb;
            }
            else
            {
                k = (int)(invln2 * x + halF[xsb]);
                t = k;
                hi = x - t * ln2HI[0];
                lo = t * ln2LO[0];
            }
            x = hi - lo;
        }
        else if (hx < 0x3E300000)
        {
            if (huge + x > one) return one + x;
        }
        else
        {
            k = 0;
        }
        t = x * x;
        if (k >= -1021)
        {
            twopk = Words(0x3FF00000 + (int)((uint)(k) << 20), 0);
        }
        else
        {
            twopk = Words(0x3FF00000 + ((uint)(k + 1000) << 20),
                    0);
        }
        c = x - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
        if (k == 0)
        {
            return one - ((x * c) / (c - 2.0) - x);
        }
        else
        {
            y = one - ((lo - (x * c) / (2.0 - c)) - hi);
        }
        if (k >= -1021)
        {
            if (k == 1024) return y * 2.0 * two1023;
            return y * twopk;
        }
        else
        {
            return y * twopk * twom1000;
        }
    }

    internal static double Atanh(double x)
    {
        const double one = 1.0, huge = 1e300;
        const double zero = 0.0;
        double t;
        int hx, ix;
        uint lx;
        hx = High(x);
        lx = Low(x);
        ix = hx & 0x7FFFFFFF;
        if (((uint)ix | ((lx | unchecked(0u - lx)) >> 31)) > 0x3FF00000)
        {
            return double.NaN;
        }
        if (ix == 0x3FF00000)
        {
            return x > 0 ? double.PositiveInfinity
                    : -double.PositiveInfinity;
        }
        if (ix < 0x3E300000 && (huge + x) > zero) return x;
        x = Words(ix, Low(x));
        if (ix < 0x3FE00000)
        {
            t = x + x;
            t = 0.5 * Log1p(t + t * x / (one - x));
        }
        else
        {
            t = 0.5 * Log1p((x + x) / (one - x));
        }
        if (hx >= 0)
            return t;
        else
            return -t;
    }

    internal static double Expm1(double x)
    {
        const double one = 1.0,
                tiny = 1.0e-300,
                o_threshold = 7.09782712893383973096e+02,
                ln2_hi = 6.93147180369123816490e-01,
                ln2_lo = 1.90821492927058770002e-10,
                invln2 = 1.44269504088896338700e+00,
                Q1 = -3.33333333333331316428e-02,
                Q2 = 1.58730158725481460165e-03,
                Q3 = -7.93650757867487942473e-05,
                Q4 = 4.00821782732936239552e-06,
                Q5 = -2.01099218183624371326e-07;
        double huge = 1.0e+300;
        double y, hi, lo, c = 0, t, e, hxs, hfx, r1, twopk;
        int k, xsb;
        int hx;
        hx = High(x);
        xsb = hx & int.MinValue;
        hx &= 0x7FFFFFFF;
        if (hx >= 0x4043687A)
        {
            if (hx >= 0x40862E42)
            {
                if (hx >= 0x7FF00000)
                {
                    uint low;
                    low = Low(x);
                    if (((hx & 0xFFFFF) | (int)low) != 0)
                        return x + x;
                    else
                        return (xsb == 0) ? x : -1.0;
                }
                if (x > o_threshold) return huge * huge;
            }
            if (xsb != 0)
            {
                if (x + tiny < 0.0)
                    return tiny - one;
            }
        }
        if (hx > 0x3FD62E42)
        {
            if (hx < 0x3FF0A2B2)
            {
                if (xsb == 0)
                {
                    hi = x - ln2_hi;
                    lo = ln2_lo;
                    k = 1;
                }
                else
                {
                    hi = x + ln2_hi;
                    lo = -ln2_lo;
                    k = -1;
                }
            }
            else
            {
                k = (int)(invln2 * x + ((xsb == 0) ? 0.5 : -0.5));
                t = k;
                hi = x - t * ln2_hi;
                lo = t * ln2_lo;
            }
            x = hi - lo;
            c = (hi - x) - lo;
        }
        else if (hx < 0x3C900000)
        {
            t = huge + x;
            return x - (t - (huge + x));
        }
        else
        {
            k = 0;
        }
        hfx = 0.5 * x;
        hxs = x * hfx;
        r1 = one + hxs * (Q1 + hxs * (Q2 + hxs * (Q3 + hxs * (Q4 + hxs * Q5))));
        t = 3.0 - r1 * hfx;
        e = hxs * ((r1 - t) / (6.0 - x * t));
        if (k == 0)
        {
            return x - (x * e - hxs);
        }
        else
        {
            twopk = Words(0x3FF00000 + (int)((uint)(k) << 20),
                    0);
            e = (x * (e - c) - c);
            e -= hxs;
            if (k == -1) return 0.5 * (x - e) - 0.5;
            if (k == 1)
            {
                if (x < -0.25)
                    return -2.0 * (e - (x + 0.5));
                else
                    return one + 2.0 * (x - e);
            }
            if (k <= -2 || k > 56)
            {
                y = one - (e - x);
                if (k == 1024)
                    y = y * 2.0 * 8.98846567431158e+307;
                else
                    y = y * twopk;
                return y - one;
            }
            t = one;
            if (k < 20)
            {
                t = Words(0x3FF00000 - (0x200000 >> k), Low(t));
                y = t - (e - x);
                y = y * twopk;
            }
            else
            {
                t = Words(((0x3FF - k) << 20), Low(t));
                y = x - (e + t);
                y += one;
                y = y * twopk;
            }
        }
        return y;
    }

    internal static double Cbrt(double x)
    {
        const uint B1 = 715094163,
                B2 = 696219795;
        const double P0 = 1.87595182427177009643,
                P1 = -1.88497979543377169875,
                P2 = 1.621429720105354466140,
                P3 = -0.758397934778766047437,
                P4 = 0.145996192886612446982;
        uint hx;
        double r, s, t = 0.0, w;
        uint sign;
        uint high, low;
        hx = (uint)High(x);
        low = Low(x);
        sign = hx & 0x80000000;
        hx ^= sign;
        if (hx >= 0x7FF00000) return (x + x);
        if (hx < 0x00100000)
        {
            if ((hx | low) == 0) return (x);
            t = Words(0x43500000, Low(t));
            t *= x;
            high = (uint)High(t);
            t = Words(sign | ((high & 0x7FFFFFFF) / 3 + B2), 0);
        }
        else
        {
            t = Words(sign | (hx / 3 + B1), 0);
        }
        r = (t * t) * (t / x);
        t = t * ((P0 + r * (P1 + r * P2)) + ((r * r) * r) * (P3 + r * P4));
        ulong bits = BitConverter.DoubleToUInt64Bits(t);
        bits = (bits + 0x80000000) & 0xFFFFFFFFC0000000UL;
        t = BitConverter.UInt64BitsToDouble(bits);
        s = t * t;
        r = x / s;
        w = t + t;
        r = (r - t) / (w + r);
        t = t + t * r;
        return (t);
    }
}
