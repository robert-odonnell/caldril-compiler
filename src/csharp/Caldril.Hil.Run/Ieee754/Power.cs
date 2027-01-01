// Arithmetic from caldril-vm/third_party/ieee754. See LICENSE.
// Copyright (C) 1993 by Sun Microsystems, Inc. All rights reserved.
// Copyright 2016 the V8 project authors. All rights reserved.

namespace Caldril.Hil.Run;

internal static partial class Ieee754
{
    internal static double Pow(double x, double y)
    {
        double[] bp = {1.0, 1.5};
        double[] dp_h = {0.0, 5.84962487220764160156e-01};
        double[] dp_l = {0.0, 1.35003920212974897128e-08};
        const double zero = 0.0, one = 1.0, two = 2.0,
                two53 = 9007199254740992.0,
                huge = 1.0e300, tiny = 1.0e-300,
                L1 = 5.99999999999994648725e-01,
                L2 = 4.28571428578550184252e-01,
                L3 = 3.33333329818377432918e-01,
                L4 = 2.72728123808534006489e-01,
                L5 = 2.30660745775561754067e-01,
                L6 = 2.06975017800338417784e-01,
                P1 = 1.66666666666666019037e-01,
                P2 = -2.77777777770155933842e-03,
                P3 = 6.61375632143793436117e-05,
                P4 = -1.65339022054652515390e-06,
                P5 = 4.13813679705723846039e-08,
                lg2 = 6.93147180559945286227e-01,
                lg2_h = 6.93147182464599609375e-01,
                lg2_l = -1.90465429995776804525e-09,
                ovt = 8.0085662595372944372e-0017,
                cp = 9.61796693925975554329e-01,
                cp_h = 9.61796700954437255859e-01,
                cp_l = -7.02846165095275826516e-09,
                ivln2 = 1.44269504088896338700e+00,
                ivln2_h =
                        1.44269502162933349609e+00,
                ivln2_l =
                        1.92596299112661746887e-08;
        double z, ax, z_h, z_l, p_h, p_l;
        double y1, t1, t2, r, s, t, u, v, w;
        int i, j, k, yisint, n;
        int hx, hy, ix, iy;
        uint lx, ly;
        hx = High(x);
        lx = Low(x);
        hy = High(y);
        ly = Low(y);
        ix = hx & 0x7fffffff;
        iy = hy & 0x7fffffff;
        if ((iy | (int)ly) == 0) return one;
        if (ix > 0x7ff00000 || ((ix == 0x7ff00000) && (lx != 0)) || iy > 0x7ff00000 ||
                ((iy == 0x7ff00000) && (ly != 0)))
                {
            return x + y;
        }
        yisint = 0;
        if (hx < 0)
        {
            if (iy >= 0x43400000)
            {
                yisint = 2;
            }
            else if (iy >= 0x3ff00000)
            {
                k = (iy >> 20) - 0x3ff;
                if (k > 20)
                {
                    j = (int)ly >>> (52 - k);
                    if ((j << (52 - k)) == (int)(ly)) yisint = 2 - (j & 1);
                }
                else if (ly == 0)
                {
                    j = iy >> (20 - k);
                    if ((j << (20 - k)) == iy) yisint = 2 - (j & 1);
                }
            }
        }
        if (ly == 0)
        {
            if (iy == 0x7ff00000)
            {
                if (((ix - 0x3ff00000) | (int)lx) == 0)
                {
                    return y - y;
                }
                else if (ix >= 0x3ff00000)
                {
                    return (hy >= 0) ? y : zero;
                }
                else
                {
                    return (hy < 0) ? -y : zero;
                }
            }
            if (iy == 0x3ff00000)
            {
                if (hy < 0)
                {
                    return Divide(one, x);
                }
                else
                {
                    return x;
                }
            }
            if (hy == 0x40000000) return x * x;
            if (hy == 0x3fe00000)
            {
                if (hx >= 0)
                {
                    return Math.Sqrt(x);
                }
            }
        }
        ax = Math.Abs(x);
        if (lx == 0)
        {
            if (ix == 0x7ff00000 || ix == 0 || ix == 0x3ff00000)
            {
                z = ax;
                if (hy < 0) z = Divide(one, z);
                if (hx < 0)
                {
                    if (((ix - 0x3ff00000) | yisint) == 0)
                    {
                        z = double.NaN;
                    }
                    else if (yisint == 1)
                    {
                        z = -z;
                    }
                }
                return z;
            }
        }
        n = (hx >> 31) + 1;
        if ((n | yisint) == 0)
        {
            return double.NaN;
        }
        s = one;
        if ((n | (yisint - 1)) == 0) s = -one;
        if (iy > 0x41e00000)
        {
            if (iy > 0x43f00000)
            {
                if (ix <= 0x3fefffff) return (hy < 0) ? huge * huge : tiny * tiny;
                if (ix >= 0x3ff00000) return (hy > 0) ? huge * huge : tiny * tiny;
            }
            if (ix < 0x3fefffff) return (hy < 0) ? s * huge * huge : s * tiny * tiny;
            if (ix > 0x3ff00000) return (hy > 0) ? s * huge * huge : s * tiny * tiny;
            t = ax - one;
            w = (t * t) * (0.5 - t * (0.3333333333333333333333 - t * 0.25));
            u = ivln2_h * t;
            v = t * ivln2_l - w * ivln2;
            t1 = u + v;
            t1 = Words(High(t1), 0);
            t2 = v - (t1 - u);
        }
        else
        {
            double ss, s2, s_h, s_l, t_h, t_l;
            n = 0;
            if (ix < 0x00100000)
            {
                ax *= two53;
                n -= 53;
                ix = High(ax);
            }
            n += ((ix) >> 20) - 0x3ff;
            j = ix & 0x000fffff;
            ix = j | 0x3ff00000;
            if (j <= 0x3988E)
            {
                k = 0;
            }
            else if (j < 0xBB67A)
            {
                k = 1;
            }
            else
            {
                k = 0;
                n += 1;
                ix -= 0x00100000;
            }
            ax = Words(ix, Low(ax));
            u = ax - bp[k];
            v = Divide(one, ax + bp[k]);
            ss = u * v;
            s_h = ss;
            s_h = Words(High(s_h), 0);
            t_h = zero;
            t_h = Words(((ix >> 1) | 0x20000000) + 0x00080000 + (k << 18), Low(t_h));
            t_l = ax - (t_h - bp[k]);
            s_l = v * ((u - s_h * t_h) - s_h * t_l);
            s2 = ss * ss;
            r = s2 * s2 *
                    (L1 + s2 * (L2 + s2 * (L3 + s2 * (L4 + s2 * (L5 + s2 * L6)))));
            r += s_l * (s_h + ss);
            s2 = s_h * s_h;
            t_h = 3.0 + s2 + r;
            t_h = Words(High(t_h), 0);
            t_l = r - ((t_h - 3.0) - s2);
            u = s_h * t_h;
            v = s_l * t_h + t_l * ss;
            p_h = u + v;
            p_h = Words(High(p_h), 0);
            p_l = v - (p_h - u);
            z_h = cp_h * p_h;
            z_l = cp_l * p_h + p_l * cp + dp_l[k];
            t = (double)(n);
            t1 = (((z_h + z_l) + dp_h[k]) + t);
            t1 = Words(High(t1), 0);
            t2 = z_l - (((t1 - t) - dp_h[k]) - z_h);
        }
        y1 = y;
        y1 = Words(High(y1), 0);
        p_l = (y - y1) * t1 + y * t2;
        p_h = y1 * t1;
        z = p_l + p_h;
        j = High(z);
        i = (int)Low(z);
        if (j >= 0x40900000)
        {
            if (((j - 0x40900000) | i) != 0)
            {
                return s * huge * huge;
            }
            else
            {
                if (p_l + ovt > z - p_h) return s * huge * huge;
            }
        }
        else if ((j & 0x7fffffff) >= 0x4090cc00)
        {
            if (((j - unchecked((int)0xc090cc00)) | i) != 0)
            {
                return s * tiny * tiny;
            }
            else
            {
                if (p_l <= z - p_h) return s * tiny * tiny;
            }
        }
        i = j & 0x7fffffff;
        k = (i >> 20) - 0x3ff;
        n = 0;
        if (i > 0x3fe00000)
        {
            n = j + (0x00100000 >> (k + 1));
            k = ((n & 0x7fffffff) >> 20) - 0x3ff;
            t = zero;
            t = Words(n & ~(0x000fffff >> k), Low(t));
            n = ((n & 0x000fffff) | 0x00100000) >> (20 - k);
            if (j < 0) n = -n;
            p_h -= t;
        }
        t = p_l + p_h;
        t = Words(High(t), 0);
        u = t * lg2_h;
        v = (p_l - (t - p_h)) * lg2 + t * lg2_l;
        z = u + v;
        w = v - (z - u);
        t = z * z;
        t1 = z - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
        r = Divide(z * t1, (t1 - two) - (w + z * w));
        z = one - (r - z);
        j = High(z);
        j += (int)((uint)(n) << 20);
        if ((j >> 20) <= 0)
        {
            z = Scalbn(z, n);
        }
        else
        {
            int tmp;
            tmp = High(z);
            z = Words(tmp + (int)((uint)(n) << 20), Low(z));
        }
        return s * z;
    }
}
