// Arithmetic from caldril-vm/third_party/ieee754. See LICENSE.
// Copyright (C) 1993 by Sun Microsystems, Inc. All rights reserved.
// Copyright 2016 the V8 project authors. All rights reserved.

namespace Caldril.Hil.Run;

internal static partial class Ieee754
{
    private static double KernelCos(double x, double y)
    {
        const double one = 1.00000000000000000000e+00,
                C1 = 4.16666666666666019037e-02,
                C2 = -1.38888888888741095749e-03,
                C3 = 2.48015872894767294178e-05,
                C4 = -2.75573143513906633035e-07,
                C5 = 2.08757232129817482790e-09,
                C6 = -1.13596475577881948265e-11;
        double a, iz, z, r, qx;
        int ix;
        ix = High(x);
        ix &= 0x7FFFFFFF;
        if (ix < 0x3E400000)
        {
            if ((int)(x) == 0) return one;
        }
        z = x * x;
        r = z * (C1 + z * (C2 + z * (C3 + z * (C4 + z * (C5 + z * C6)))));
        if (ix < 0x3FD33333)
        {
            return one - (0.5 * z - (z * r - x * y));
        }
        else
        {
            if (ix > 0x3FE90000)
            {
                qx = 0.28125;
            }
            else
            {
                qx = Words(ix - 0x00200000, 0);
            }
            iz = 0.5 * z - qx;
            a = one - qx;
            return a - (iz - (z * r - x * y));
        }
    }

    private static double KernelSin(double x, double y, int iy)
    {
        const double half = 5.00000000000000000000e-01,
                S1 = -1.66666666666666324348e-01,
                S2 = 8.33333333332248946124e-03,
                S3 = -1.98412698298579493134e-04,
                S4 = 2.75573137070700676789e-06,
                S5 = -2.50507602534068634195e-08,
                S6 = 1.58969099521155010221e-10;
        double z, r, v;
        int ix;
        ix = High(x);
        ix &= 0x7FFFFFFF;
        if (ix < 0x3E400000)
        {
            if ((int)(x) == 0) return x;
        }
        z = x * x;
        v = z * x;
        r = S2 + z * (S3 + z * (S4 + z * (S5 + z * S6)));
        if (iy == 0)
        {
            return x + v * (S1 + z * r);
        }
        else
        {
            return x - ((z * (half * y - v * r) - y) - v * S1);
        }
    }

    private static double KernelTan(double x, double y, int iy)
    {
        double[] coefficients = {
                3.33333333333334091986e-01,
                1.33333333333201242699e-01,
                5.39682539762260521377e-02,
                2.18694882948595424599e-02,
                8.86323982359930005737e-03,
                3.59207910759131235356e-03,
                1.45620945432529025516e-03,
                5.88041240820264096874e-04,
                2.46463134818469906812e-04,
                7.81794442939557092300e-05,
                7.14072491382608190305e-05,
                -1.85586374855275456654e-05,
                2.59073051863633712884e-05,
                  1.00000000000000000000e+00,
                  7.85398163397448278999e-01,
                  3.06161699786838301793e-17
        };
        double one = coefficients[13], pio4 = coefficients[14], pio4lo = coefficients[15];
        double z, r, v, w, s;
        int ix, hx;
        hx = High(x);
        ix = hx & 0x7FFFFFFF;
        if (ix < 0x3E300000)
        {
            if ((int)(x) == 0)
            {
                uint low;
                low = Low(x);
                if (((ix | (int)low) | (iy + 1)) == 0)
                {
                    return one / Math.Abs(x);
                }
                else
                {
                    if (iy == 1)
                    {
                        return x;
                    }
                    else
                    {
                        double a, t;
                        z = w = x + y;
                        z = Words(High(z), 0);
                        v = y - (z - x);
                        t = a = -one / w;
                        t = Words(High(t), 0);
                        s = one + t * z;
                        return t + a * (s + t * v);
                    }
                }
            }
        }
        if (ix >= 0x3FE59428)
        {
            if (hx < 0)
            {
                x = -x;
                y = -y;
            }
            z = pio4 - x;
            w = pio4lo - y;
            x = z + w;
            y = 0.0;
        }
        z = x * x;
        w = z * z;
        r = coefficients[1] + w * (coefficients[3] + w * (coefficients[5] + w * (coefficients[7] + w * (coefficients[9] + w * coefficients[11]))));
        v = z *
                (coefficients[2] + w * (coefficients[4] + w * (coefficients[6] + w * (coefficients[8] + w * (coefficients[10] + w * coefficients[12])))));
        s = z * x;
        r = y + z * (s * (r + v) + y);
        r += coefficients[0] * s;
        w = x + r;
        if (ix >= 0x3FE59428)
        {
            v = iy;
            return (1 - ((hx >> 30) & 2)) * (v - 2.0 * (x - (w * w / (w + v) - r)));
        }
        if (iy == 1)
        {
            return w;
        }
        else
        {
            double a, t;
            z = w;
            z = Words(High(z), 0);
            v = r - (z - x);
            t = a = -1.0 / w;
            t = Words(High(t), 0);
            s = 1.0 + t * z;
            return t + a * (s + t * v);
        }
    }
}
