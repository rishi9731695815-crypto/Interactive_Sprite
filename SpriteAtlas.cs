using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

internal enum PetKind { Doberman, Shiro, Shinchan, ChaseRunner, ChaseChaser, Bear, Rabbit }

internal sealed class SpriteAtlas : IDisposable
{
    internal static readonly Size Canvas = new Size(164, 144);
    internal readonly Bitmap[][] Frames = new Bitmap[8][];
    internal readonly PetKind Kind;
    internal string Name { get { return DisplayName(Kind); } }

    internal static string DisplayName(PetKind kind)
    {
        switch (kind)
        {
            case PetKind.Shinchan: return "Shinchan";
            case PetKind.ChaseRunner: return "Gian chases Nobita";
            case PetKind.ChaseChaser: return "Gian";
            default: return kind.ToString();
        }
    }
    private static readonly int[][] DobermanRows =
    {
        new[] { 100, 267, 150, 276, 400, 527, 655, 787 },
        new[] { 295, 465, 173, 323, 477, 632, 779 },
        new[] { 495, 625, 170, 318, 465, 622, 773 },
        new[] { 665, 799, 149, 266, 379, 488, 595, 713, 822 },
        new[] { 852, 979, 151, 276, 386, 495, 610, 725, 836 },
        new[] { 1018, 1168, 184, 322, 480, 635, 782 },
        new[] { 1212, 1367, 139, 255, 373, 484, 592, 703, 811 },
        new[] { 1404, 1571, 191, 342, 492, 643, 779 }
    };

    // Keep row indices aligned with Pose. Shiro's sleep poses are on the fifth source row.
    private static readonly int[][] ShiroRows =
    {
        new[] { 115, 250, 138, 263, 378, 498, 614, 721, 831 },
        new[] { 300, 445, 159, 310, 454, 609, 766 },
        new[] { 865, 1010, 170, 322, 480, 628, 785 },
        new[] { 506, 637, 133, 250, 361, 486, 603, 716, 828 },
        new[] { 698, 829, 130, 249, 357, 484, 601, 716, 823 },
        new[] { 1045, 1208, 168, 341, 505, 648, 789 },
        new[] { 1255, 1400, 126, 242, 353, 464, 579, 694, 809 },
        new[] { 1450, 1602, 173, 330, 479, 621, 770 }
    };

    private static readonly int[][] ChibiRows =
    {
        new[] { 82, 252, 136, 263, 380, 496, 613, 726, 835 },
        new[] { 295, 459, 160, 318, 474, 618, 775 },
        new[] { 888, 1040, 140, 262, 378, 496, 628, 757 },
        new[] { 498, 669, 140, 253, 375, 491, 605, 714, 831 },
        new[] { 702, 864, 141, 263, 382, 499, 610, 725, 834 },
        new[] { 1065, 1264, 161, 314, 478, 625, 794 },
        new[] { 1288, 1456, 132, 252, 369, 488, 606, 719, 830 },
        new[] { 1487, 1666, 137, 274, 398, 528, 658, 805 }
    };

    private static readonly int[][] BearRows =
    {
        new[] { 89, 245, 140, 273, 405, 536, 667, 800 },
        new[] { 281, 445, 143, 281, 411, 541, 670, 800 },
        new[] { 855, 1009, 172, 326, 480, 628, 781 },
        new[] { 488, 643, 148, 276, 410, 542, 672, 807 },
        new[] { 685, 833, 150, 276, 409, 544, 676, 804 },
        new[] { 1044, 1222, 152, 307, 463, 616, 778 },
        new[] { 1254, 1411, 155, 319, 473, 625, 782 },
        new[] { 1450, 1611, 148, 284, 412, 543, 677, 807 }
    };

    private static readonly int[][] RabbitRows =
    {
        new[] { 55, 219, 132, 250, 368, 481, 595, 706, 817 },
        new[] { 252, 421, 133, 252, 370, 483, 596, 710, 820 },
        new[] { 831, 978, 136, 254, 367, 483, 595, 710, 825 },
        new[] { 450, 621, 132, 252, 371, 482, 595, 710, 824 },
        new[] { 649, 810, 131, 253, 373, 488, 598, 711, 828 },
        new[] { 1006, 1194, 132, 252, 373, 487, 605, 720, 832 },
        new[] { 1214, 1395, 132, 251, 367, 478, 595, 707, 824 },
        new[] { 1430, 1613, 121, 241, 362, 483, 599, 714, 826 }
    };

    private static readonly int[] RunnerIdle = { 55, 220, 132, 248, 363, 476, 590, 703, 817 };
    private static readonly int[] RunnerWalk = { 459, 620, 142, 258, 370, 484, 597, 709, 821 };
    private static readonly int[] RunnerRun = { 847, 1007, 139, 250, 365, 476, 590, 704, 821 };
    private static readonly int[] RunnerFall = { 1246, 1408, 111, 223, 339, 465, 589, 707, 824 };
    private static readonly int[][] RunnerRows =
        { RunnerIdle, RunnerIdle, RunnerFall, RunnerWalk, RunnerRun, RunnerFall, RunnerFall, RunnerFall };

    private static readonly int[] ChaserIdle = { 245, 419, 135, 250, 363, 478, 592, 706, 822 };
    private static readonly int[] ChaserWalk = { 639, 811, 133, 246, 363, 475, 591, 703, 818 };
    private static readonly int[] ChaserRun = { 1020, 1204, 130, 245, 361, 477, 590, 703, 815 };
    private static readonly int[] ChaserGesture = { 1436, 1614, 126, 244, 360, 477, 592, 706, 817 };
    private static readonly int[][] ChaserRows =
        { ChaserIdle, ChaserIdle, ChaserIdle, ChaserWalk, ChaserRun, ChaserWalk, ChaserGesture, ChaserGesture };

    internal SpriteAtlas(PetKind kind)
    {
        Kind = kind;
        int[][] rows;
        string resource;
        switch (kind)
        {
            case PetKind.Shiro: rows = ShiroRows; resource = "ShiroSheet"; break;
            case PetKind.Shinchan: rows = ChibiRows; resource = "ChibiSheet"; break;
            case PetKind.ChaseRunner: rows = RunnerRows; resource = "ChaseSheet"; break;
            case PetKind.ChaseChaser: rows = ChaserRows; resource = "ChaseSheet"; break;
            case PetKind.Bear: rows = BearRows; resource = "BearSheet"; break;
            case PetKind.Rabbit: rows = RabbitRows; resource = "RabbitSheet"; break;
            default: rows = DobermanRows; resource = "SpriteSheet"; break;
        }
        int alphaFloor = kind == PetKind.Doberman ? 24 : kind == PetKind.Rabbit ? 112 : 96;
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        using (var sheet = new Bitmap(stream))
        {
            int[] pixels = ReadPixels(sheet);
            for (int row = 0; row < rows.Length; row++)
            {
                int[] layout = rows[row];
                int top = layout[0], height = layout[1] - top;
                var seams = new List<int[]>();
                seams.Add(new int[height]);
                for (int i = 2; i < layout.Length; i++)
                    seams.Add(FindSeam(pixels, sheet.Width, top, height, layout[i]));
                var end = new int[height];
                for (int y = 0; y < height; y++) end[y] = sheet.Width;
                seams.Add(end);

                int first = 0, count = seams.Count - 1;
                if (kind == PetKind.ChaseRunner && (row == 2 || row == 7))
                {
                    first = row == 2 ? 3 : 6;
                    count = row == 2 ? 3 : 2;
                }
                Frames[row] = new Bitmap[count];
                for (int i = 0; i < count; i++)
                    Frames[row][i] = Extract(pixels, sheet.Width, top, seams[first + i], seams[first + i + 1], alphaFloor);
            }
        }
        PortraitCrop = GetPortraitCrop(Frames[0][0]);
    }

    internal readonly Rectangle PortraitCrop;

    private static Rectangle GetPortraitCrop(Bitmap frame)
    {
        int[] pixels = ReadPixels(frame);
        int left = frame.Width, right = -1, top = frame.Height;
        for (int y = 0; y < frame.Height; y++)
        for (int x = 0; x < frame.Width; x++)
        {
            if ((byte)(pixels[y * frame.Width + x] >> 24) < 160) continue;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
        }
        int width = right - left + 1;
        return new Rectangle(left, top, width, Math.Min(width, frame.Height - top));
    }
    internal static int[] ReadPixels(Bitmap bitmap)
    {
        int width = bitmap.Width, height = bitmap.Height;
        var pixels = new int[width * height];
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * width, width);
        }
        finally { bitmap.UnlockBits(data); }
        return pixels;
    }

    // Allow the cut to bend around tails and noses when adjacent poses share columns.
    private static int[] FindSeam(int[] pixels, int sheetWidth, int top, int height, int center)
    {
        const int radius = 23;
        const int width = 2 * radius + 1;
        int start = center - radius;
        var cost = new int[height, width];
        var previous = new int[height, width];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int offset = (top + y) * sheetWidth + start + x;
            int alpha = Math.Max((byte)(pixels[offset - 1] >> 24), (byte)(pixels[offset] >> 24));
            cost[y, x] = alpha * 4 + Math.Abs(x - radius);
            if (y == 0) continue;
            int best = int.MaxValue;
            for (int p = Math.Max(0, x - 2); p <= Math.Min(width - 1, x + 2); p++)
            {
                int candidate = cost[y - 1, p] + Math.Abs(p - x) * 9;
                if (candidate >= best) continue;
                best = candidate;
                previous[y, x] = p;
            }
            cost[y, x] += best;
        }
        int last = height - 1, column = radius;
        for (int x = 0; x < width; x++)
            if (cost[last, x] < cost[last, column]) column = x;
        var path = new int[height];
        for (int y = last; y >= 0; y--)
        {
            path[y] = start + column;
            column = previous[y, column];
        }
        return path;
    }

    private static Bitmap Extract(int[] pixels, int sheetWidth, int top, int[] left, int[] right, int alphaFloor)
    {
        int minX = sheetWidth, maxX = -1, minY = left.Length, maxY = -1;
        for (int y = 0; y < left.Length; y++)
        for (int x = left[y]; x < right[y]; x++)
        {
            if ((byte)(pixels[(top + y) * sheetWidth + x] >> 24) < alphaFloor) continue;
            minX = Math.Min(x, minX);
            maxX = Math.Max(x, maxX);
            minY = Math.Min(y, minY);
            maxY = Math.Max(y, maxY);
        }
        if (maxX < minX) throw new InvalidOperationException("Empty sprite frame.");
        using (var crop = new Bitmap(maxX - minX + 1, maxY - minY + 1))
        {
            BitmapData data = crop.LockBits(new Rectangle(Point.Empty, crop.Size), ImageLockMode.WriteOnly,
                PixelFormat.Format32bppArgb);
            try
            {
                var row = new int[crop.Width];
                for (int y = minY; y <= maxY; y++)
                {
                    Array.Clear(row, 0, row.Length);
                    int sourceStart = (top + y) * sheetWidth;
                    for (int x = Math.Max(minX, left[y]); x <= Math.Min(maxX, right[y] - 1); x++)
                    {
                        int pixel = pixels[sourceStart + x];
                        if ((byte)(pixel >> 24) >= alphaFloor) row[x - minX] = pixel;
                    }
                    Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, (y - minY) * data.Stride), row.Length);
                }
            }
            finally { crop.UnlockBits(data); }
            int width = (int)Math.Round(crop.Width * .73);
            int height = (int)Math.Round(crop.Height * .73);
            var frame = new Bitmap(Canvas.Width, Canvas.Height, PixelFormat.Format32bppPArgb);
            using (Graphics graphics = Graphics.FromImage(frame))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                graphics.DrawImage(crop, new Rectangle((Canvas.Width - width) / 2,
                    Canvas.Height - height, width, height));
            }
            return frame;
        }
    }

    public void Dispose()
    {
        foreach (Bitmap[] row in Frames)
            if (row != null)
                foreach (Bitmap frame in row)
                    if (frame != null) frame.Dispose();
    }
}






