// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;

class LayoutTests
{
    static int Main()
    {
        int total = 0;
        foreach (var size in new[]
        {
            new Size(1280, 720),
            new Size(1366, 768),
            new Size(1920, 1080),
            new Size(2560, 1600),
            new Size(3840, 2160),
            new Size(1080, 1920),
            new Size(800, 600)
        }

        )
            foreach (int dpi in new[]
            {
                96,
                120,
                144,
                168,
                192,
                240,
                288
            }

            )
                foreach (int left in new[]
                {
                    0,
                    -3840,
                    1920
                }

                )
                    foreach (int side in new[]
                    {
                        0,
                        1,
                        2,
                        3
                    }

                    )
                    {
                        var r = new Rectangle(left + (side == 2 ? 72 : 0), -200 + (side == 0 ? 72 : 0), size.Width - (side >= 2 ? 72 : 0), size.Height - (side < 2 ? 72 : 0));
                        var p = Placement.Fit(r, dpi);
                        if (!r.Contains(new Rectangle(p.X, p.Y, p.Width, p.Height)))
                            throw new Exception("Out of bounds");
                        if (p.Width < 1 || p.Height < 1 || p.Scale <= 0 || p.Scale > 1)
                            throw new Exception("Scale");
                        double used = 24;
                        int count = 0;
                        while (count < 30 && Placement.Fits(used, 109, p.LogicalHeight))
                        {
                            used += 117;
                            count++;
                        }

                        if (count == 0 || used - 8 > p.LogicalHeight)
                            throw new Exception("Card overflow");
                        if (size.Width == 2560 && dpi == 144 && side == 1 && count != 8)
                            throw new Exception("Stack height");
                        total++;
                    }

        Console.WriteLine("PASS layout cases: " + total);
        return 0;
    }
}