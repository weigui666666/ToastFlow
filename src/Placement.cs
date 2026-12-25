// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;

internal sealed class Placement
{
    public int X, Y, Width, Height;
    public double Scale, LogicalHeight;
    public static Placement Fit(Rectangle work, double dpi)
    {
        if (work.Width <= 0 || work.Height <= 0 || dpi <= 0)
            throw new ArgumentException("Invalid display bounds");
        double unit = dpi / 96.0;
        double scale = Math.Min(1, Math.Min(work.Width / (unit * 396), work.Height / (unit * 160)));
        int right = (int)Math.Round(4 * unit * scale), bottom = (int)Math.Round(1.33 * unit * scale);
        int width = Math.Min(work.Width - right, (int)Math.Round(388 * unit * scale));
        int height = Math.Min(work.Height - bottom * 2, (int)Math.Round(4110 * unit * scale));
        return new Placement
        {
            X = work.Right - right - width,
            Y = work.Bottom - bottom - height,
            Width = width,
            Height = height,
            Scale = scale,
            LogicalHeight = height / (unit * scale)
        };
    }

    public static bool Fits(double used, double next, double available)
    {
        return used + next <= available;
    }
}