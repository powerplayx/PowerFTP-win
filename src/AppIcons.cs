using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PowerFTP
{
    public enum AppIcon
    {
        None,
        Upload,
        Download,
        ArrowLeft,
        ArrowRight,
        ArrowUp,
        ArrowDown,
        Refresh,
        Up,
        Root,
        ChevronDown,
        ChevronRight,
        Plus,
        Server,
        Export,
        Import,
        Trash,
        Edit,
        Close,
        Sun,
        Moon,
        Folder,
        FolderPlus,
        File,
        Queue,
        Cancel,
        Check,
        Info,
        Warning,
        Error,
        Success,
        Monitor,
        Globe,
        Drive,
        Settings,
        Palette,
        Layout,
        QrCode
    }

    /// <summary>
    /// Small vector icon set drawn on a 24x24 design grid so buttons and lists stay
    /// crisp and themeable without relying on icon fonts.
    /// </summary>
    public static class AppIcons
    {
        public static void Draw(Graphics g, AppIcon icon, RectangleF bounds, Color color, float stroke)
        {
            if (icon == AppIcon.None || bounds.Width <= 0f || bounds.Height <= 0f) return;
            GraphicsState state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float size = Math.Min(bounds.Width, bounds.Height);
                float scale = size / 24f;
                g.TranslateTransform(bounds.X + (bounds.Width - size) / 2f, bounds.Y + (bounds.Height - size) / 2f);
                g.ScaleTransform(scale, scale);
                using (Pen pen = new Pen(color, stroke))
                using (SolidBrush brush = new SolidBrush(color))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    DrawCore(g, icon, pen, brush);
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static void DrawCore(Graphics g, AppIcon icon, Pen pen, SolidBrush brush)
        {
            switch (icon)
            {
                case AppIcon.Upload:
                    Tray(g, pen);
                    Line(g, pen, 12, 16, 12, 4);
                    Polyline(g, pen, 7, 9, 12, 4, 17, 9);
                    break;
                case AppIcon.Download:
                    Tray(g, pen);
                    Line(g, pen, 12, 4, 12, 16);
                    Polyline(g, pen, 7, 11, 12, 16, 17, 11);
                    break;
                case AppIcon.ArrowRight:
                    Line(g, pen, 4, 12, 20, 12);
                    Polyline(g, pen, 14, 6, 20, 12, 14, 18);
                    break;
                case AppIcon.ArrowLeft:
                    Line(g, pen, 20, 12, 4, 12);
                    Polyline(g, pen, 10, 6, 4, 12, 10, 18);
                    break;
                case AppIcon.ArrowUp:
                    Line(g, pen, 12, 20, 12, 4);
                    Polyline(g, pen, 6, 10, 12, 4, 18, 10);
                    break;
                case AppIcon.ArrowDown:
                    Line(g, pen, 12, 4, 12, 20);
                    Polyline(g, pen, 6, 14, 12, 20, 18, 14);
                    break;
                case AppIcon.Refresh:
                    g.DrawArc(pen, 4, 4, 16, 16, -55f, 288f);
                    ArrowHead(g, pen, 7.4f, 5.45f, 0.82f, -0.57f, 4.2f);
                    break;
                case AppIcon.Up:
                    Line(g, pen, 12, 19, 12, 5);
                    Polyline(g, pen, 6, 11, 12, 5, 18, 11);
                    Line(g, pen, 5, 21, 19, 21);
                    break;
                case AppIcon.Root:
                    Polyline(g, pen, 3, 11.5f, 12, 4, 21, 11.5f);
                    Polyline(g, pen, 5.5f, 10, 5.5f, 20, 18.5f, 20, 18.5f, 10);
                    Line(g, pen, 10, 20, 10, 14.5f);
                    Line(g, pen, 14, 20, 14, 14.5f);
                    break;
                case AppIcon.ChevronDown:
                    Polyline(g, pen, 6, 9, 12, 15, 18, 9);
                    break;
                case AppIcon.ChevronRight:
                    Polyline(g, pen, 9, 6, 15, 12, 9, 18);
                    break;
                case AppIcon.Plus:
                    Line(g, pen, 12, 5, 12, 19);
                    Line(g, pen, 5, 12, 19, 12);
                    break;
                case AppIcon.Server:
                    Ui.DrawRounded(g, new RectangleF(4, 5, 16, 6), 1.5f, Color.Empty, pen.Color, pen.Width);
                    Ui.DrawRounded(g, new RectangleF(4, 13, 16, 6), 1.5f, Color.Empty, pen.Color, pen.Width);
                    g.FillEllipse(brush, 7, 7.1f, 1.8f, 1.8f);
                    g.FillEllipse(brush, 7, 15.1f, 1.8f, 1.8f);
                    Line(g, pen, 11.5f, 8, 17, 8);
                    Line(g, pen, 11.5f, 16, 17, 16);
                    break;
                case AppIcon.Export:
                    Tray(g, pen);
                    Line(g, pen, 12, 17, 12, 4);
                    Polyline(g, pen, 7, 9, 12, 4, 17, 9);
                    break;
                case AppIcon.Import:
                    Tray(g, pen);
                    Line(g, pen, 12, 4, 12, 17);
                    Polyline(g, pen, 7, 12, 12, 17, 17, 12);
                    break;
                case AppIcon.Trash:
                    Line(g, pen, 4, 7, 20, 7);
                    Polyline(g, pen, 9, 7, 9, 4, 15, 4, 15, 7);
                    Polyline(g, pen, 6, 7, 7, 20, 17, 20, 18, 7);
                    Line(g, pen, 10, 11, 10, 17);
                    Line(g, pen, 14, 11, 14, 17);
                    break;
                case AppIcon.Edit:
                    Polyline(g, pen, 4, 20, 5, 15, 16, 4, 20, 8, 9, 19, 4, 20);
                    Line(g, pen, 14, 6, 18, 10);
                    Line(g, pen, 5, 15, 9, 19);
                    break;
                case AppIcon.Close:
                    Line(g, pen, 6, 6, 18, 18);
                    Line(g, pen, 18, 6, 6, 18);
                    break;
                case AppIcon.Sun:
                    g.DrawEllipse(pen, 8.2f, 8.2f, 7.6f, 7.6f);
                    for (int i = 0; i < 8; i++)
                    {
                        double angle = i * Math.PI / 4.0;
                        float dx = (float)Math.Cos(angle);
                        float dy = (float)Math.Sin(angle);
                        Line(g, pen, 12 + dx * 6.8f, 12 + dy * 6.8f, 12 + dx * 10f, 12 + dy * 10f);
                    }
                    break;
                case AppIcon.Moon:
                    using (GraphicsPath outer = new GraphicsPath())
                    using (GraphicsPath cut = new GraphicsPath())
                    using (Region region = new Region())
                    {
                        outer.AddEllipse(3.2f, 3.2f, 17.6f, 17.6f);
                        cut.AddEllipse(9.2f, 1.4f, 15.8f, 15.8f);
                        region.MakeEmpty();
                        region.Union(outer);
                        region.Exclude(cut);
                        g.FillRegion(brush, region);
                    }
                    break;
                case AppIcon.Folder:
                    using (GraphicsPath path = FolderPath(false))
                    {
                        g.FillPath(brush, path);
                    }
                    break;
                case AppIcon.FolderPlus:
                    using (GraphicsPath path = FolderPath(false))
                    {
                        g.DrawPath(pen, path);
                    }
                    Line(g, pen, 12, 11, 12, 17);
                    Line(g, pen, 9, 14, 15, 14);
                    break;
                case AppIcon.File:
                    using (GraphicsPath path = FilePath())
                    {
                        g.DrawPath(pen, path);
                    }
                    Polyline(g, pen, 14, 3, 14, 8, 19, 8);
                    break;
                case AppIcon.Queue:
                    Line(g, pen, 9, 7, 20, 7);
                    Line(g, pen, 9, 12, 20, 12);
                    Line(g, pen, 9, 17, 20, 17);
                    g.FillEllipse(brush, 3.4f, 5.8f, 2.4f, 2.4f);
                    g.FillEllipse(brush, 3.4f, 10.8f, 2.4f, 2.4f);
                    g.FillEllipse(brush, 3.4f, 15.8f, 2.4f, 2.4f);
                    break;
                case AppIcon.Cancel:
                    g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                    Line(g, pen, 9, 9, 15, 15);
                    Line(g, pen, 15, 9, 9, 15);
                    break;
                case AppIcon.Check:
                    Polyline(g, pen, 5, 12.5f, 10, 17.5f, 19, 7);
                    break;
                case AppIcon.Info:
                    g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                    Line(g, pen, 12, 11, 12, 16.5f);
                    g.FillEllipse(brush, 11.1f, 7.1f, 1.8f, 1.8f);
                    break;
                case AppIcon.Warning:
                    Polyline(g, pen, 12, 4, 21, 19.5f, 3, 19.5f, 12, 4);
                    Line(g, pen, 12, 9, 12, 14);
                    g.FillEllipse(brush, 11.1f, 16.1f, 1.8f, 1.8f);
                    break;
                case AppIcon.Error:
                    g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                    Line(g, pen, 12, 7.5f, 12, 13);
                    g.FillEllipse(brush, 11.1f, 15.8f, 1.8f, 1.8f);
                    break;
                case AppIcon.Success:
                    g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                    Polyline(g, pen, 7.5f, 12.3f, 10.7f, 15.5f, 16.6f, 8.7f);
                    break;
                case AppIcon.Monitor:
                    Ui.DrawRounded(g, new RectangleF(3, 4.5f, 18, 11.5f), 1.5f, Color.Empty, pen.Color, pen.Width);
                    Line(g, pen, 12, 16, 12, 20);
                    Line(g, pen, 8, 20, 16, 20);
                    break;
                case AppIcon.Globe:
                    g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                    g.DrawEllipse(pen, 8, 3.5f, 8, 17);
                    Line(g, pen, 3.5f, 12, 20.5f, 12);
                    break;
                case AppIcon.Drive:
                    Ui.DrawRounded(g, new RectangleF(3, 8, 18, 9), 2f, Color.Empty, pen.Color, pen.Width);
                    g.FillEllipse(brush, 6.2f, 11.3f, 2.2f, 2.2f);
                    Line(g, pen, 11, 12.4f, 17.5f, 12.4f);
                    break;
                case AppIcon.Settings:
                    using (GraphicsPath gear = new GraphicsPath())
                    {
                        const int teeth = 8;
                        PointF[] outer = new PointF[teeth * 4];
                        int index = 0;
                        for (int i = 0; i < teeth; i++)
                        {
                            float start = i * 45f;
                            outer[index++] = Polar(12f, 12f, 10f, start - 9f);
                            outer[index++] = Polar(12f, 12f, 10f, start + 9f);
                            outer[index++] = Polar(12f, 12f, 7f, start + 9f);
                            outer[index++] = Polar(12f, 12f, 7f, start + 36f);
                        }
                        gear.FillMode = FillMode.Alternate;
                        gear.AddPolygon(outer);
                        gear.AddEllipse(8.7f, 8.7f, 6.6f, 6.6f);
                        g.FillPath(brush, gear);
                    }
                    break;
                case AppIcon.Palette:
                    g.DrawEllipse(pen, 3.2f, 4.5f, 17.6f, 15f);
                    g.FillEllipse(brush, 7.2f, 9.2f, 2.4f, 2.4f);
                    g.FillEllipse(brush, 11.3f, 6.7f, 2.4f, 2.4f);
                    g.FillEllipse(brush, 15.6f, 9.3f, 2.4f, 2.4f);
                    g.FillEllipse(brush, 7.8f, 14.2f, 2.4f, 2.4f);
                    g.DrawEllipse(pen, 15f, 14.2f, 2.6f, 2.6f);
                    break;
                case AppIcon.Layout:
                    Ui.DrawRounded(g, new RectangleF(3f, 4.5f, 7f, 15f), 1.5f, Color.Empty, pen.Color, pen.Width);
                    Ui.DrawRounded(g, new RectangleF(14f, 4.5f, 7f, 15f), 1.5f, Color.Empty, pen.Color, pen.Width);
                    break;
                case AppIcon.QrCode:
                    g.DrawRectangle(pen, 3f, 3f, 7f, 7f);
                    g.FillRectangle(brush, 5f, 5f, 3f, 3f);
                    g.DrawRectangle(pen, 14f, 3f, 7f, 7f);
                    g.FillRectangle(brush, 16f, 5f, 3f, 3f);
                    g.DrawRectangle(pen, 3f, 14f, 7f, 7f);
                    g.FillRectangle(brush, 5f, 16f, 3f, 3f);
                    g.FillRectangle(brush, 13f, 13f, 2f, 2f);
                    g.FillRectangle(brush, 17f, 13f, 2f, 2f);
                    g.FillRectangle(brush, 21f, 13f, 1.5f, 2f);
                    g.FillRectangle(brush, 13f, 17f, 2f, 2f);
                    g.FillRectangle(brush, 18f, 17f, 2f, 2f);
                    g.FillRectangle(brush, 14f, 21f, 2f, 1.5f);
                    g.FillRectangle(brush, 19f, 20f, 2f, 2f);
                    break;
            }
        }

        private static GraphicsPath FolderPath(bool open)
        {
            GraphicsPath path = new GraphicsPath();
            path.AddLine(3, 7, 3, 5.5f);
            path.AddLine(3, 5.5f, 9, 5.5f);
            path.AddLine(9, 5.5f, 11, 7.5f);
            path.AddLine(11, 7.5f, 21, 7.5f);
            path.AddLine(21, 7.5f, 21, 19);
            path.AddLine(21, 19, 3, 19);
            path.CloseFigure();
            return path;
        }

        private static GraphicsPath FilePath()
        {
            GraphicsPath path = new GraphicsPath();
            path.AddLine(6.5f, 3, 14, 3);
            path.AddLine(14, 3, 19.5f, 8.5f);
            path.AddLine(19.5f, 8.5f, 19.5f, 21);
            path.AddLine(19.5f, 21, 6.5f, 21);
            path.CloseFigure();
            return path;
        }

        private static void Tray(Graphics g, Pen pen)
        {
            Polyline(g, pen, 4, 14, 4, 20, 20, 20, 20, 14);
        }

        private static void Line(Graphics g, Pen pen, float x1, float y1, float x2, float y2)
        {
            g.DrawLine(pen, x1, y1, x2, y2);
        }

        private static PointF Polar(float centerX, float centerY, float radius, float degrees)
        {
            double radians = degrees * Math.PI / 180.0;
            return new PointF(centerX + (float)Math.Cos(radians) * radius,
                centerY + (float)Math.Sin(radians) * radius);
        }

        private static void Polyline(Graphics g, Pen pen, params float[] points)
        {
            PointF[] pts = new PointF[points.Length / 2];
            for (int i = 0; i < pts.Length; i++)
            {
                pts[i] = new PointF(points[i * 2], points[i * 2 + 1]);
            }
            g.DrawLines(pen, pts);
        }

        private static void ArrowHead(Graphics g, Pen pen, float tipX, float tipY, float dirX, float dirY, float size)
        {
            float length = (float)Math.Sqrt(dirX * dirX + dirY * dirY);
            if (length < 0.0001f) return;
            dirX /= length;
            dirY /= length;
            float baseX = tipX - dirX * size;
            float baseY = tipY - dirY * size;
            float perpX = -dirY * size * 0.55f;
            float perpY = dirX * size * 0.55f;
            g.DrawLine(pen, tipX, tipY, baseX + perpX, baseY + perpY);
            g.DrawLine(pen, tipX, tipY, baseX - perpX, baseY - perpY);
        }
    }
}
