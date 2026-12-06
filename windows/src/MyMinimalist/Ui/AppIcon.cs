using System.Drawing;
using System.Drawing.Drawing2D;

namespace MyMinimalist.Ui;

/// <summary>A black dot with a calm white dash: "not now". Drawn at run time, so there's no image file to ship.</summary>
internal static class AppIcon
{
    private static Icon? icon;

    public static Icon Get() => icon ??= Draw(64);

    private static Icon Draw(int size)
    {
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            g.FillEllipse(Brushes.Black, 2, 2, size - 4, size - 4);
            using var pen = new Pen(Color.White, size / 9f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, size * 0.3f, size * 0.5f, size * 0.7f, size * 0.5f);
        }
        return Icon.FromHandle(bitmap.GetHicon());
    }
}
