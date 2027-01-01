// Arithmetic from caldril-vm/third_party/ieee754. See LICENSE.
// Copyright (C) 1993 by Sun Microsystems, Inc. All rights reserved.
// Copyright 2016 the V8 project authors. All rights reserved.

namespace Caldril.Hil.Run;

internal static partial class Ieee754
{
    internal static double Cos(double x)
    {
        double[] y = new double[2];
        double z = 0.0;
        int n, ix;
        ix = High(x);
        ix &= 0x7FFFFFFF;
        if (ix <= 0x3FE921FB)
        {
            return KernelCos(x, z);
        }
        else if (ix >= 0x7FF00000)
        {
            return x - x;
        }
        else
        {
            n = Reduce(x, y);
            switch (n & 3)
            {
                case 0:
                    return KernelCos(y[0], y[1]);
                case 1:
                    return -KernelSin(y[0], y[1], 1);
                case 2:
                    return -KernelCos(y[0], y[1]);
                default:
                    return KernelSin(y[0], y[1], 1);
            }
        }
    }

    internal static double Sin(double x)
    {
        double[] y = new double[2];
        double z = 0.0;
        int n, ix;
        ix = High(x);
        ix &= 0x7FFFFFFF;
        if (ix <= 0x3FE921FB)
        {
            return KernelSin(x, z, 0);
        }
        else if (ix >= 0x7FF00000)
        {
            return x - x;
        }
        else
        {
            n = Reduce(x, y);
            switch (n & 3)
            {
                case 0:
                    return KernelSin(y[0], y[1], 1);
                case 1:
                    return KernelCos(y[0], y[1]);
                case 2:
                    return -KernelSin(y[0], y[1], 1);
                default:
                    return -KernelCos(y[0], y[1]);
            }
        }
    }

    internal static double Tan(double x)
    {
        double[] y = new double[2];
        double z = 0.0;
        int n, ix;
        ix = High(x);
        ix &= 0x7FFFFFFF;
        if (ix <= 0x3FE921FB)
        {
            return KernelTan(x, z, 1);
        }
        else if (ix >= 0x7FF00000)
        {
            return x - x;
        }
        else
        {
            n = Reduce(x, y);
            return KernelTan(y[0], y[1], 1 - ((n & 1) << 1));
        }
    }

    internal static double Cosh(double x)
    {
        const double KCOSH_OVERFLOW = 710.4758600739439;
        const double one = 1.0, half = 0.5;
        double huge = 1.0e+300;
        int ix;
        ix = High(x);
        ix &= 0x7FFFFFFF;
        if (ix < 0x3FD62E43)
        {
            double t = Expm1(Math.Abs(x));
            double w = one + t;
            if (ix < 0x3C800000) return w;
            return one + (t * t) / (w + w);
        }
        if (ix < 0x40360000)
        {
            double t = Exp(Math.Abs(x));
            return half * t + half / t;
        }
        if (ix < 0x40862E42) return half * Exp(Math.Abs(x));
        if (Math.Abs(x) <= KCOSH_OVERFLOW)
        {
            double w = Exp(half * Math.Abs(x));
            double t = half * w;
            return t * w;
        }
        if (ix >= 0x7FF00000) return x * x;
        return huge * huge;
    }

    internal static double Sinh(double x)
    {
        const double KSINH_OVERFLOW = 710.4758600739439,
                    TWO_M28 =
                    3.725290298461914e-9,
                LOG_MAXD = 709.7822265625;
        const double shuge = 1.0e307;
        double h = (x < 0) ? -0.5 : 0.5;
        double ax = Math.Abs(x);
        if (ax < 22)
        {
            if (ax < TWO_M28) return x;
            double t = Expm1(ax);
            if (ax < 1)
            {
                return h * (2 * t - t * t / (t + 1));
            }
            return h * (t + t / (t + 1));
        }
        if (ax < LOG_MAXD) return h * Exp(ax);
        if (ax <= KSINH_OVERFLOW)
        {
            double w = Exp(0.5 * ax);
            double t = h * w;
            return t * w;
        }
        return x * shuge;
    }

    internal static double Tanh(double x)
    {
        double tiny = 1.0e-300;
        const double one = 1.0, two = 2.0, huge = 1.0e300;
        double t, z;
        int jx, ix;
        jx = High(x);
        ix = jx & 0x7FFFFFFF;
        if (ix >= 0x7FF00000)
        {
            if (jx >= 0)
                return one / x + one;
            else
                return one / x - one;
        }
        if (ix < 0x40360000)
        {
            if (ix < 0x3E300000)
            {
                if (huge + x > one) return x;
            }
            if (ix >= 0x3FF00000)
            {
                t = Expm1(two * Math.Abs(x));
                z = one - two / (t + two);
            }
            else
            {
                t = Expm1(-two * Math.Abs(x));
                z = -t / (t + two);
            }
        }
        else
        {
            z = one - tiny;
        }
        return (jx >= 0) ? z : -z;
    }
}
