// Arithmetic from caldril-vm/third_party/ieee754. See LICENSE.
// Copyright (C) 1993 by Sun Microsystems, Inc. All rights reserved.
// Copyright 2016 the V8 project authors. All rights reserved.

namespace Caldril.Hil.Run;

internal static partial class Ieee754
{
    internal static double Acos(double x)
    {
        const double one = 1.00000000000000000000e+00,
                pi = 3.14159265358979311600e+00,
                pio2_hi = 1.57079632679489655800e+00,
                pio2_lo = 6.12323399573676603587e-17,
                pS0 = 1.66666666666666657415e-01,
                pS1 = -3.25565818622400915405e-01,
                pS2 = 2.01212532134862925881e-01,
                pS3 = -4.00555345006794114027e-02,
                pS4 = 7.91534994289814532176e-04,
                pS5 = 3.47933107596021167570e-05,
                qS1 = -2.40339491173441421878e+00,
                qS2 = 2.02094576023350569471e+00,
                qS3 = -6.88283971605453293030e-01,
                qS4 = 7.70381505559019352791e-02;
        double z, p, q, r, w, s, c, df;
        int hx, ix;
        hx = High(x);
        ix = hx & 0x7FFFFFFF;
        if (ix >= 0x3FF00000)
        {
            uint lx;
            lx = Low(x);
            if (((ix - 0x3FF00000) | (int)lx) == 0)
            {
                if (hx > 0)
                    return 0.0;
                else
                    return pi + 2.0 * pio2_lo;
            }
            return double.NaN;
        }
        if (ix < 0x3FE00000)
        {
            if (ix <= 0x3C600000) return pio2_hi + pio2_lo;
            z = x * x;
            p = z * (pS0 + z * (pS1 + z * (pS2 + z * (pS3 + z * (pS4 + z * pS5)))));
            q = one + z * (qS1 + z * (qS2 + z * (qS3 + z * qS4)));
            r = p / q;
            return pio2_hi - (x - (pio2_lo - x * r));
        }
        else if (hx < 0)
        {
            z = (one + x) * 0.5;
            p = z * (pS0 + z * (pS1 + z * (pS2 + z * (pS3 + z * (pS4 + z * pS5)))));
            q = one + z * (qS1 + z * (qS2 + z * (qS3 + z * qS4)));
            s = Math.Sqrt(z);
            r = p / q;
            w = r * s - pio2_lo;
            return pi - 2.0 * (s + w);
        }
        else
        {
            z = (one - x) * 0.5;
            s = Math.Sqrt(z);
            df = s;
            df = Words(High(df), 0);
            c = (z - df * df) / (s + df);
            p = z * (pS0 + z * (pS1 + z * (pS2 + z * (pS3 + z * (pS4 + z * pS5)))));
            q = one + z * (qS1 + z * (qS2 + z * (qS3 + z * qS4)));
            r = p / q;
            w = r * s + c;
            return 2.0 * (df + w);
        }
    }

    internal static double Acosh(double x)
    {
        const double one = 1.0,
                ln2 = 6.93147180559945286227e-01;
        double t;
        int hx;
        uint lx;
        hx = High(x);
        lx = Low(x);
        if (hx < 0x3FF00000)
        {
            return double.NaN;
        }
        else if (hx >= 0x41B00000)
        {
            if (hx >= 0x7FF00000)
            {
                return x + x;
            }
            else
            {
                return Log(x) + ln2;
            }
        }
        else if (((hx - 0x3FF00000) | (int)lx) == 0)
        {
            return 0.0;
        }
        else if (hx > 0x40000000)
        {
            t = x * x;
            return Log(2.0 * x - one / (x + Math.Sqrt(t - one)));
        }
        else
        {
            t = x - one;
            return Log1p(t + Math.Sqrt(2.0 * t + t * t));
        }
    }

    internal static double Asin(double x)
    {
        const double one = 1.00000000000000000000e+00,
                huge = 1.000e+300,
                pio2_hi = 1.57079632679489655800e+00,
                pio2_lo = 6.12323399573676603587e-17,
                pio4_hi = 7.85398163397448278999e-01,
                pS0 = 1.66666666666666657415e-01,
                pS1 = -3.25565818622400915405e-01,
                pS2 = 2.01212532134862925881e-01,
                pS3 = -4.00555345006794114027e-02,
                pS4 = 7.91534994289814532176e-04,
                pS5 = 3.47933107596021167570e-05,
                qS1 = -2.40339491173441421878e+00,
                qS2 = 2.02094576023350569471e+00,
                qS3 = -6.88283971605453293030e-01,
                qS4 = 7.70381505559019352791e-02;
        double t, w, p, q, c, r, s;
        int hx, ix;
        t = 0;
        hx = High(x);
        ix = hx & 0x7FFFFFFF;
        if (ix >= 0x3FF00000)
        {
            uint lx;
            lx = Low(x);
            if (((ix - 0x3FF00000) | (int)lx) == 0)
            {
                return x * pio2_hi + x * pio2_lo;
            }
            return double.NaN;
        }
        else if (ix < 0x3FE00000)
        {
            if (ix < 0x3E400000)
            {
                if (huge + x > one) return x;
            }
            else
            {
                t = x * x;
            }
            p = t * (pS0 + t * (pS1 + t * (pS2 + t * (pS3 + t * (pS4 + t * pS5)))));
            q = one + t * (qS1 + t * (qS2 + t * (qS3 + t * qS4)));
            w = p / q;
            return x + x * w;
        }
        w = one - Math.Abs(x);
        t = w * 0.5;
        p = t * (pS0 + t * (pS1 + t * (pS2 + t * (pS3 + t * (pS4 + t * pS5)))));
        q = one + t * (qS1 + t * (qS2 + t * (qS3 + t * qS4)));
        s = Math.Sqrt(t);
        if (ix >= 0x3FEF3333)
        {
            w = p / q;
            t = pio2_hi - (2.0 * (s + s * w) - pio2_lo);
        }
        else
        {
            w = s;
            w = Words(High(w), 0);
            c = (t - w * w) / (s + w);
            r = p / q;
            p = 2.0 * s * r - (pio2_lo - 2.0 * c);
            q = pio4_hi - 2.0 * w;
            t = pio4_hi - (p - q);
        }
        if (hx > 0)
            return t;
        else
            return -t;
    }

    internal static double Asinh(double x)
    {
        const double one = 1.00000000000000000000e+00,
                ln2 = 6.93147180559945286227e-01,
                huge = 1.00000000000000000000e+300;
        double t, w;
        int hx, ix;
        hx = High(x);
        ix = hx & 0x7FFFFFFF;
        if (ix >= 0x7FF00000) return x + x;
        if (ix < 0x3E300000)
        {
            if (huge + x > one) return x;
        }
        if (ix > 0x41B00000)
        {
            w = Log(Math.Abs(x)) + ln2;
        }
        else if (ix > 0x40000000)
        {
            t = Math.Abs(x);
            w = Log(2.0 * t + one / (Math.Sqrt(x * x + one) + t));
        }
        else
        {
            t = x * x;
            w = Log1p(Math.Abs(x) + t / (one + Math.Sqrt(one + t)));
        }
        if (hx > 0)
        {
            return w;
        }
        else
        {
            return -w;
        }
    }

    internal static double Atan(double x)
    {
        double[] atanhi = {
                4.63647609000806093515e-01,
                7.85398163397448278999e-01,
                9.82793723247329054082e-01,
                1.57079632679489655800e+00,
        };
        double[] atanlo = {
                2.26987774529616870924e-17,
                3.06161699786838301793e-17,
                1.39033110312309984516e-17,
                6.12323399573676603587e-17,
        };
        double[] aT = {
                3.33333333333329318027e-01,
                -1.99999999998764832476e-01,
                1.42857142725034663711e-01,
                -1.11111104054623557880e-01,
                9.09088713343650656196e-02,
                -7.69187620504482999495e-02,
                6.66107313738753120669e-02,
                -5.83357013379057348645e-02,
                4.97687799461593236017e-02,
                -3.65315727442169155270e-02,
                1.62858201153657823623e-02,
        };
        const double one = 1.0, huge = 1.0e300;
        double w, s1, s2, z;
        int ix, hx, id;
        hx = High(x);
        ix = hx & 0x7FFFFFFF;
        if (ix >= 0x44100000)
        {
            uint low;
            low = Low(x);
            if (ix > 0x7FF00000 || (ix == 0x7FF00000 && (low != 0)))
                return x + x;
            if (hx > 0)
                return atanhi[3] + atanlo[3];
            else
                return -atanhi[3] - atanlo[3];
        }
        if (ix < 0x3FDC0000)
        {
            if (ix < 0x3E400000)
            {
                if (huge + x > one) return x;
            }
            id = -1;
        }
        else
        {
            x = Math.Abs(x);
            if (ix < 0x3FF30000)
            {
                if (ix < 0x3FE60000)
                {
                    id = 0;
                    x = (2.0 * x - one) / (2.0 + x);
                }
                else
                {
                    id = 1;
                    x = (x - one) / (x + one);
                }
            }
            else
            {
                if (ix < 0x40038000)
                {
                    id = 2;
                    x = (x - 1.5) / (one + 1.5 * x);
                }
                else
                {
                    id = 3;
                    x = -1.0 / x;
                }
            }
        }
        z = x * x;
        w = z * z;
        s1 = z * (aT[0] +
                            w * (aT[2] + w * (aT[4] + w * (aT[6] + w * (aT[8] + w * aT[10])))));
        s2 = w * (aT[1] + w * (aT[3] + w * (aT[5] + w * (aT[7] + w * aT[9]))));
        if (id < 0)
        {
            return x - x * (s1 + s2);
        }
        else
        {
            z = atanhi[id] - ((x * (s1 + s2) - atanlo[id]) - x);
            return (hx < 0) ? -z : z;
        }
    }

    internal static double Atan2(double y, double x)
    {
        double tiny = 1.0e-300;
        const double zero = 0.0,
                pi_o_4 = 7.8539816339744827900E-01,
                pi_o_2 = 1.5707963267948965580E+00,
                pi = 3.1415926535897931160E+00;
        double pi_lo =
                1.2246467991473531772E-16;
        double z;
        int k, m, hx, hy, ix, iy;
        uint lx, ly;
        hx = High(x);
        lx = Low(x);
        ix = hx & 0x7FFFFFFF;
        hy = High(y);
        ly = Low(y);
        iy = hy & 0x7FFFFFFF;
        if ((((uint)ix | ((lx | unchecked(0u - lx)) >> 31)) > 0x7FF00000) ||
                (((uint)iy | ((ly | unchecked(0u - ly)) >> 31)) > 0x7FF00000))
                {
            return x + y;
        }
        if ((unchecked(hx - 0x3FF00000) | (int)lx) == 0)
        {
            return Atan(y);
        }
        m = ((hy >> 31) & 1) | ((hx >> 30) & 2);
        if ((iy | (int)ly) == 0)
        {
            switch (m)
            {
                case 0:
                case 1:
                    return y;
                case 2:
                    return pi + tiny;
                case 3:
                    return -pi - tiny;
            }
        }
        if ((ix | (int)lx) == 0) return (hy < 0) ? -pi_o_2 - tiny : pi_o_2 + tiny;
        if (ix == 0x7FF00000)
        {
            if (iy == 0x7FF00000)
            {
                switch (m)
                {
                    case 0:
                        return pi_o_4 + tiny;
                    case 1:
                        return -pi_o_4 - tiny;
                    case 2:
                        return 3.0 * pi_o_4 + tiny;
                    case 3:
                        return -3.0 * pi_o_4 - tiny;
                }
            }
            else
            {
                switch (m)
                {
                    case 0:
                        return zero;
                    case 1:
                        return -zero;
                    case 2:
                        return pi + tiny;
                    case 3:
                        return -pi - tiny;
                }
            }
        }
        if (iy == 0x7FF00000) return (hy < 0) ? -pi_o_2 - tiny : pi_o_2 + tiny;
        k = (iy - ix) >> 20;
        if (k > 60)
        {
            z = pi_o_2 + 0.5 * pi_lo;
            m &= 1;
        }
        else if (hx < 0 && k < -60)
        {
            z = 0.0;
        }
        else
        {
            z = Atan(Math.Abs(y / x));
        }
        switch (m)
        {
            case 0:
                return z;
            case 1:
                return -z;
            case 2:
                return pi - (z - pi_lo);
            default:
                return (z - pi_lo) - pi;
        }
    }
}
