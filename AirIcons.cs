using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace HP2ShiftLight
{
    internal static class AirIcons
    {
        private const int Tile = 128;
        private static readonly Bitmap Sheet = LoadSheet();
        // HP2's PURSUIT_STAR gold and the danger stripe on its SMOKEBOMB texture.
        private static readonly Color AlertGold = Color.FromArgb(234, 187, 28);
        private static readonly Color DangerRed = Color.FromArgb(230, 57, 49);

        private static Bitmap LoadSheet()
        {
            using (Stream data = typeof(AirIcons).Assembly.GetManifestResourceStream("AirIcons.png"))
            using (Image source = Image.FromStream(data))
                return new Bitmap(source);
        }

        private static void Icon(Graphics g, int column, int x, int y, int size)
        {
            Rectangle dest = new Rectangle(x, y, size, size);
            g.DrawImage(Sheet, dest, column * Tile, 0, Tile, Tile, GraphicsUnit.Pixel);
        }

        internal static void Draw(Graphics g, PointF tip, AirWarning air)
        {
            if (air.Preset < 0 || air.Preset > 3) return;
            bool firing = air.Status == "攻击进行中";
            Color signal = firing ? DangerRed : AlertGold;
            using (var outer = new Pen(Color.Black, 3.5f))
            using (var line = new Pen(signal, 1.3f))
            using (var weaponBackground = new SolidBrush(Color.FromArgb(firing ? 55 : 17, signal)))
            using (var edge = HudTheme.Outline(4, 3, 96, 40, 6)) {
                PointF end = new PointF(52, 42);
                g.DrawLine(outer, tip, end);
                g.DrawLine(line, tip, end);
                g.FillEllipse(Brushes.Black, tip.X - 2, tip.Y - 2, 4, 4);
                g.DrawEllipse(line, tip.X - 1.5f, tip.Y - 1.5f, 3, 3);
                g.FillPath(Brushes.Black, edge);
                var clip = g.Save();
                g.SetClip(edge, CombineMode.Intersect);
                g.FillRectangle(weaponBackground, 46, 3, 54, 40);
                g.Restore(clip);
                g.DrawPath(outer, edge);
                g.DrawPath(line, edge);
                g.DrawLine(Pens.Gray, 46, 8, 46, 38);
            }
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            Icon(g, 0, 7, 5, 36);
            switch (air.Preset) {
                case 0: Icon(g, 2, 47, 0, 47); break;
                case 1: Icon(g, 1, 54, 6, 35); break;
                case 2:
                    Icon(g, 1, 48, 9, 29);
                    Icon(g, 1, 70, 9, 29);
                    break;
                case 3: Icon(g, 3, 51, 3, 41); break;
            }
            g.Restore(state);
        }
    }
}
