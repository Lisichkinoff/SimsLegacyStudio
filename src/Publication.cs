using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text;

namespace SimsLegacy
{
    internal static class Publication
    {
        internal static readonly Color Ink = Color.FromArgb(21, 61, 58);
        internal static readonly Color Paper = Color.FromArgb(252, 248, 238);
        internal static readonly Color Gold = Color.FromArgb(221, 183, 119);
        internal static readonly Color Bronze = Color.FromArgb(137, 83, 43);

        internal static void Write(string path, Action<Stream> render)
        {
            string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) render(stream);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static Graphics Surface(Bitmap bitmap, Color background)
        {
            var g = Graphics.FromImage(bitmap);
            g.Clear(background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            return g;
        }

        internal static void Text(Graphics g, string value, RectangleF area, float size, Color color,
            bool serif = false, StringAlignment align = StringAlignment.Center, bool bold = false)
        {
            if (String.IsNullOrWhiteSpace(value)) return;
            using (var format = new StringFormat { Alignment = align, LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.LineLimit })
            using (var brush = new SolidBrush(color))
            {
                for (float current = size; ; current -= 2)
                    using (var font = new Font(serif ? "Georgia" : "Segoe UI", current, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        if (current > 20 && g.MeasureString(value, font, (int)area.Width, format).Height > area.Height) continue;
                        g.DrawString(value, font, brush, area, format);
                        break;
                    }
            }
        }

        internal static void Photo(Graphics g, string data, RectangleF box, bool cover, bool arch = false)
        {
            using (var image = Photos.Read(data, true))
            {
                if (image == null) throw new InvalidDataException("Снимок повреждён. Проверьте фотографии династии.");
                var state = g.Save();
                if (arch)
                    using (var path = new GraphicsPath())
                    {
                        path.AddArc(box.Left, box.Top, box.Width, box.Width, 180, 180);
                        path.AddLine(box.Right, box.Bottom, box.Left, box.Bottom);
                        path.CloseFigure();
                        g.SetClip(path, CombineMode.Intersect);
                    }
                if (cover) Photos.Cover(g, image, box);
                else
                {
                    float scale = Math.Min(box.Width / image.Width, box.Height / image.Height);
                    float w = image.Width * scale, h = image.Height * scale;
                    g.DrawImage(image, box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
                }
                g.Restore(state);
            }
        }
    }

    // One high-resolution JPEG per A4 page. Only the current page needs to be in memory.
    internal sealed class PhotoPdf
    {
        private readonly Stream output;
        private readonly List<long> offsets = new List<long> { 0, 0, 0 };
        private readonly List<int> pages = new List<int>();
        private readonly ImageCodecInfo jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

        internal PhotoPdf(Stream stream)
        {
            output = stream;
            Print("%PDF-1.4\n");
        }

        private void Print(string value)
        {
            byte[] data = Encoding.ASCII.GetBytes(value);
            output.Write(data, 0, data.Length);
        }

        private void ObjectHeader(int id)
        {
            if (id == offsets.Count) offsets.Add(output.Position);
            else offsets[id] = output.Position;
            Print(id + " 0 obj\n");
        }

        internal void Page(Bitmap bitmap)
        {
            int id = offsets.Count;
            pages.Add(id);
            ObjectHeader(id);
            Print("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595.28 841.89] /Resources << /XObject << /Im " +
                (id + 1) + " 0 R >> >> /Contents " + (id + 2) + " 0 R >>\nendobj\n");
            ObjectHeader(id + 1);
            using (var data = new MemoryStream())
            using (var options = new EncoderParameters(1))
            {
                options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                bitmap.Save(data, jpeg, options);
                Print("<< /Type /XObject /Subtype /Image /ColorSpace /DeviceRGB /BitsPerComponent 8 /Width " + bitmap.Width +
                    " /Height " + bitmap.Height + " /Filter /DCTDecode /Length " + data.Length + " >>\nstream\n");
                data.WriteTo(output);
                Print("\nendstream\nendobj\n");
            }
            ObjectHeader(id + 2);
            const string commands = "q 595.28 0 0 841.89 0 0 cm /Im Do Q\n";
            Print("<< /Length " + commands.Length + " >>\nstream\n" + commands + "endstream\nendobj\n");
        }

        internal void Finish()
        {
            ObjectHeader(1);
            Print("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            ObjectHeader(2);
            Print("<< /Type /Pages /Count " + pages.Count + " /Kids [" + String.Join(" ", pages.Select(id => id + " 0 R")) + "] >>\nendobj\n");
            long xref = output.Position;
            Print("xref\n0 " + offsets.Count + "\n0000000000 65535 f \n");
            foreach (long offset in offsets.Skip(1)) Print(offset.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + " 00000 n \n");
            Print("trailer\n<< /Size " + offsets.Count + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
        }
    }
}
