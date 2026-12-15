using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private async void ExportBook(List<StudioPhoto> selection, string album)
        {
            using (var picker = new FilePicker(true) { Filter = "Документ PDF|*.pdf", DefaultExt = "pdf", AddExtension = true,
                Title = selection == null ? "Семейная книга" : "Фотоальбом",
                FileName = SafeName((album ?? tree.Title) + (selection == null ? " — семейная книга" : " — альбом")) })
            {
                if (await picker.OpenAsync(this) != DialogResult.OK) return;
                var path = picker.FileName;
                if (await StudioWork("Собираем страницы…", () => FamilyBook.Save(path, tree, selection, album)))
                    status.Text = "PDF сохранён · " + Path.GetFileName(path);
            }
        }
    }

    internal sealed class FamilyBook : IDisposable
    {
        private const int W = 1488, H = 2104, Left = 108, Width = W - 2 * Left, Bottom = 1930;
        private static readonly Color Ink = Publication.Ink, Paper = Publication.Paper, Bronze = Publication.Bronze, Gold = Publication.Gold;
        private readonly Bitmap sheet = new Bitmap(W, H, PixelFormat.Format24bppRgb);
        private readonly Graphics g;
        private readonly PhotoPdf pdf;
        private readonly Dynasty tree;
        private int y, number;
        private string section;

        private FamilyBook(Stream stream, Dynasty dynasty)
        {
            tree = dynasty;
            pdf = new PhotoPdf(stream);
            g = Publication.Surface(sheet, Ink);
        }

        internal static void Save(string path, Dynasty tree, List<StudioPhoto> selection = null, string album = null)
        {
            Publication.Write(path, stream =>
            {
                using (var book = new FamilyBook(stream, tree))
                {
                    if (selection == null) book.History();
                    else
                    {
                        book.Cover(album ?? tree.Title, "С Е М Е Й Н Ы Й   А Л Ь Б О М", selection);
                        book.Gallery(selection, album ?? tree.Title);
                    }
                    book.Flush();
                    book.pdf.Finish();
                }
            });
        }

        public void Dispose() { g.Dispose(); sheet.Dispose(); }

        private void Rule(int top, Color color, int margin = Left)
        {
            using (var pen = new Pen(color, 2)) g.DrawLine(pen, margin, top, W - margin, top);
        }

        private void Ornament(int center, int top)
        {
            using (var pen = new Pen(Gold, 4))
            using (var brush = new SolidBrush(Gold))
            {
                g.DrawPolygon(pen, new[] { new Point(center, top - 48), new Point(center + 28, top),
                    new Point(center, top + 48), new Point(center - 28, top) });
                g.FillEllipse(brush, center - 7, top - 7, 14, 14);
                foreach (int side in new[] { -1, 1 })
                {
                    g.DrawLine(pen, center + side * 44, top, center + side * 160, top);
                    g.FillEllipse(brush, center + side * 175 - 4, top - 4, 8, 8);
                }
            }
        }

        private void Cover(string title, string kind, List<StudioPhoto> photos)
        {
            using (var pen = new Pen(Gold, 3))
            {
                g.DrawRectangle(pen, 54, 54, W - 108, H - 108);
                pen.Width = 1;
                g.DrawRectangle(pen, 68, 68, W - 136, H - 136);
            }
            Ornament(W / 2, 240);
            Publication.Text(g, kind, new Rectangle(Left, 342, Width, 78), 34, Gold, false, StringAlignment.Center, true);
            Publication.Text(g, title, new Rectangle(Left, 456, Width, 325), 110, Paper, true);
            int n = Math.Min(photos.Count, 3);
            if (n == 0) Publication.Text(g, title.Substring(0, 1), new Rectangle(Left, 850, Width, 715), 482, Gold, true);
            if (n == 1) Publication.Photo(g, photos[0].Data, new Rectangle(152, 837, W - 304, 768), false);
            if (n >= 2)
            {
                int w = n == 3 ? 375 : 555, start = (W - n * w - 24 * (n - 1)) / 2;
                for (int i = 0; i < n; i++)
                {
                    bool middle = n == 3 && i == 1;
                    var frame = new Rectangle(start + i * (w + 24), middle ? 845 : 935, w, middle ? 756 : 666);
                    Publication.Photo(g, photos[i].Data, frame, true, true);
                }
            }
            Rule(1720, Gold, 530);
            Publication.Text(g, String.IsNullOrWhiteSpace(tree.Author) ? (title == tree.Title ? "" : tree.Title) : tree.Author,
                new Rectangle(Left, 1750, Width, 142), 48, Paper, true);
        }

        private void Flush()
        {
            g.Flush();
            pdf.Page(sheet);
            number++;
        }

        private void Page(string chapter)
        {
            Flush();
            if (chapter != null) section = chapter;
            g.Clear(Paper);
            Publication.Text(g, tree.Title, new Rectangle(Left, 65, Width * 2 / 3, 54), 28, Bronze, false, StringAlignment.Near, true);
            Publication.Text(g, section, new Rectangle(Left + Width * 2 / 3, 65, Width / 3, 54), 26, Bronze, false, StringAlignment.Far);
            Rule(140, Gold);
            Rule(1960, Gold);
            Publication.Text(g, number.ToString("D2"), new Rectangle(Left, 1970, Width, 80), 32, Ink, true);
            y = 185;
            if (chapter != null)
            {
                Publication.Text(g, chapter, new Rectangle(Left, y, Width, 116), 79, Ink, true, StringAlignment.Near);
                y += 163;
            }
        }

        private static string Join(params string[] values)
        {
            return String.Join("   ·   ", values.Where(v => !String.IsNullOrWhiteSpace(v)));
        }

        // Measure with the same format as DrawString so a long biography continues on
        // the next page without clipping a line or repeating a paragraph.
        private void Paragraph(string text, int left, int size, Color ink)
        {
            if (String.IsNullOrWhiteSpace(text)) return;
            using (var font = Theme.Font(size))
            using (var brush = new SolidBrush(ink))
            using (var format = new StringFormat { FormatFlags = StringFormatFlags.LineLimit, Trimming = StringTrimming.Word })
            {
                while (!String.IsNullOrEmpty(text))
                {
                    if (y + size * 2 > Bottom) { Page(null); left = Left; }
                    var box = new RectangleF(left, y, W - Left - left, Bottom - y);
                    int fitted, lines;
                    var measured = g.MeasureString(text, font, box.Size, format, out fitted, out lines);
                    if (fitted == 0) throw new InvalidDataException("Не удалось разместить текст на странице.");
                    g.DrawString(text.Substring(0, fitted), font, brush, box, format);
                    y += (int)Math.Ceiling(measured.Height) + 15;
                    text = text.Substring(fitted).TrimStart();
                    if (text.Length != 0) { Page(null); left = Left; }
                }
            }
        }

        private void Entry(string title, string details, string body, string data, bool eventPhoto)
        {
            int height = data == null ? 0 : eventPhoto ? 330 : 255;
            if (y + Math.Max(height, 235) > Bottom) Page(null);
            int top = y, page = number, left = Left;
            if (!String.IsNullOrEmpty(data))
            {
                int w = eventPhoto ? 490 : 236;
                Publication.Photo(g, data, new Rectangle(Left, y, w, height), !eventPhoto, !eventPhoto);
                left += w + 44;
            }
            Publication.Text(g, title, new Rectangle(left, y, W - Left - left, 79), 50, Ink, true, StringAlignment.Near);
            y += 84;
            Paragraph(details, left, 29, Bronze);
            Paragraph(body, left, 35, Ink);
            if (number == page) y = Math.Max(y, top + height);
            y += 32;
            if (y < Bottom) Rule(y, Gold);
            y += 31;
        }

        private void History()
        {
            var catalog = new PhotoCatalog(tree);
            Cover(tree.Title, "С Е М Е Й Н А Я   К Н И Г А", catalog.Items);
            var shown = new HashSet<string>();
            if (!String.IsNullOrWhiteSpace(tree.About) || tree.Sims.Count > 0)
            {
                Page("История семьи");
                Paragraph(tree.About, Left, 38, Ink);
                y += 32;
                foreach (var group in tree.Sims.GroupBy(sim => catalog.Levels[sim.Id]).OrderBy(group => group.Key))
                {
                    if (y + 400 > Bottom) Page(null);
                    Publication.Text(g, "П О К О Л Е Н И Е    " + (group.Key + 1), new Rectangle(Left, y, Width, 60), 28,
                        Bronze, false, StringAlignment.Near, true);
                    y += 88;
                    foreach (var sim in group)
                    {
                        var portrait = PhotoCatalog.Portraits(sim).FirstOrDefault();
                        if (portrait != null) shown.Add(portrait);
                        Entry(sim.Name, Join(sim.Role, sim.Species, sim.Age, sim.Birthplace, sim.Career, sim.Traits), sim.Bio, portrait, false);
                    }
                }
            }
            if (tree.Chronicle.Count > 0)
            {
                Page("Хроника семьи");
                var names = tree.Sims.ToDictionary(s => s.Id, s => s.Name);
                foreach (var item in tree.Chronicle.OrderBy(e => String.IsNullOrEmpty(e.Date)).ThenBy(e => e.Date, StringComparer.Ordinal))
                {
                    var who = String.Join(", ", item.Participants.Select(p => names.ContainsKey(p.SimId) ? names[p.SimId] : p.Name));
                    if (!String.IsNullOrEmpty(item.Screenshot)) shown.Add(item.Screenshot);
                    Entry(item.Title, Join(item.DisplayDate, item.Category, item.Generation.HasValue ? "Поколение " + item.Generation : null, who),
                        item.Description, item.Screenshot, true);
                }
            }
            var pinned = new HashSet<string>(tree.Gallery.Select(p => p.Data));
            Gallery(catalog.Items.Where(p => !shown.Contains(p.Data) || pinned.Contains(p.Data)).OrderBy(p => p.Generation ?? Int32.MaxValue).ToList(),
                "Семейный альбом");
        }

        private void Gallery(List<StudioPhoto> photos, string chapter)
        {
            for (int i = 0; i < photos.Count; i += 4)
            {
                Page(i == 0 ? chapter : null);
                int n = Math.Min(4, photos.Count - i);
                int rows = n == 1 ? 1 : 2;
                int h = (Bottom - y) / rows;
                for (int j = 0; j < n; j++)
                {
                    var photo = photos[i + j];
                    bool wide = n <= 2 || (n == 3 && j == 2);
                    int w = wide ? Width : (Width - 40) / 2;
                    int x = Left + (wide ? 0 : j % 2 * (w + 40));
                    int top = y + (n <= 2 ? j : j / 2) * h;
                    var frame = new Rectangle(x, top, w, h - 177);
                    Theme.Fill(g, Color.FromArgb(239, 232, 214), frame, 0);
                    Publication.Photo(g, photo.Data, Rectangle.Inflate(frame, -12, -12), false);
                    Publication.Text(g, photo.Title, new Rectangle(x, frame.Bottom + 8, w, 62), 37, Ink, true);
                    var names = photo.Names(tree);
                    Publication.Text(g, Join(photo.Generation.HasValue ? "Поколение " + photo.Generation : null, names == photo.Title ? null : names),
                        new Rectangle(x, frame.Bottom + 68, w, 68), 26, Bronze);
                }
            }
        }
    }
}
