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
        private async void Compose(List<StudioPhoto> photos)
        {
            if (photos.Count > 9) { AppNotice.Show(this, "Выберите до девяти снимков для одного изображения."); return; }
            var options = new List<string> { "Коллаж  ·  1800 × 1800", "Пост  ·  квадрат 1080 × 1080",
                "Пост  ·  портрет 1080 × 1350", "История  ·  1080 × 1920" };
            if (photos.Count <= 6) options.Add("Комикс  ·  до шести кадров");
            var actors = tree.Sims.OrderBy(s => s.Name).ToList();
            var voices = new[] { "Без имени" }.Concat(actors.Select(s => s.Name)).ToArray();
            var speakers = photos.Select(p => actors.FindIndex(s => p.People.Contains(s.Id)) + 1).ToArray();
            var lines = photos.Select(p => "").ToArray();
            using (var dialog = new Dialog("Коллаж, публикация или комикс", 690, 820, "В PNG"))
            using (var debounce = new Timer { Interval = 240 })
            {
                var layout = dialog.Choice("Шаблон", options.ToArray(), 0);
                var preview = new PictureBox { Height = Math.Max(188, Math.Min(310, dialog.ClientSize.Height - 515)),
                    SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.White };
                dialog.Add(preview);
                var fit = dialog.Toggle("Показывать снимки целиком без обрезки", false);
                var titleField = dialog.Field("Заголовок", tree.Title);
                titleField.MaxLength = 90;
                var panel = new FlowLayoutPanel { Height = 41, WrapContents = false };
                var frame = new AppChoice("Кадр", photos.Select((p, i) => "Кадр " + (i + 1) + " · " + p.Title).ToArray(), 0) { Width = 297 };
                var speaker = new AppChoice("Говорит", voices, speakers[0]) { Width = 302 };
                panel.Controls.AddRange(new Control[] { frame, speaker });
                dialog.Add(panel, 5);
                var caption = dialog.Field("Подпись к публикации или реплика выбранного кадра", "", 2);
                caption.MaxLength = 110;
                dialog.Note(photos.Count > 6 ? "Для комикса выберите от одного до шести снимков." :
                    "В комиксе выберите кадр и персонажа, затем введите реплику. Порядок кадров совпадает с порядком выбора фото.", 44);
                int active = 0;
                string subtitleText = "";
                bool changing = false;
                Action refresh = () =>
                {
                    debounce.Stop();
                    var old = preview.Image;
                    preview.Image = null;
                    if (old != null) old.Dispose();
                    preview.Image = StudioArtwork.Render(photos, layout.SelectedIndex, titleField.Text.Trim(), subtitleText,
                        speakers.Select(i => i == 0 ? "" : voices[i]).ToArray(), lines, fit.Checked);
                };
                Action schedule = () => { debounce.Stop(); debounce.Start(); };
                Action load = () =>
                {
                    changing = true;
                    panel.Visible = layout.SelectedIndex == 4;
                    active = frame.SelectedIndex;
                    speaker.SelectedIndex = speakers[active];
                    caption.Text = layout.SelectedIndex == 4 ? lines[active] : subtitleText;
                    changing = false;
                    schedule();
                };
                layout.SelectedIndexChanged += (s, e) => load();
                frame.SelectedIndexChanged += (s, e) => load();
                speaker.SelectedIndexChanged += (s, e) =>
                {
                    if (!changing) { speakers[active] = speaker.SelectedIndex; schedule(); }
                };
                titleField.TextChanged += (s, e) => schedule();
                fit.CheckedChanged += (s, e) => schedule();
                caption.TextChanged += (s, e) =>
                {
                    if (changing) return;
                    if (layout.SelectedIndex == 4) lines[active] = caption.Text;
                    else subtitleText = caption.Text;
                    schedule();
                };
                debounce.Tick += (s, e) =>
                {
                    try { refresh(); }
                    catch (Exception ex) { AppNotice.Show(dialog, ex.Message); }
                };
                load();
                dialog.ValidateAndSave = () =>
                {
                    try { refresh(); }
                    catch (Exception ex) { throw new InvalidDataException(ex.Message); }
                };
                dialog.CanAcceptAsync = async () =>
                {
                    using (var picker = new FilePicker(true) { Title = "Сохранить изображение", Filter = "Изображение PNG|*.png", DefaultExt = "png",
                        FileName = SafeName(tree.Title + " — " + options[layout.SelectedIndex].Split('·')[0].Trim()) })
                    {
                        if (await picker.OpenAsync(dialog) != DialogResult.OK) return false;
                        try { Publication.Write(picker.FileName, stream => preview.Image.Save(stream, ImageFormat.Png)); }
                        catch (Exception ex) { throw new InvalidDataException("Не удалось создать изображение. " + ex.Message); }
                        status.Text = "Изображение сохранено";
                        return true;
                    }
                };
                try { await dialog.OpenAsync(this); }
                finally { if (preview.Image != null) preview.Image.Dispose(); }
            }
        }
    }

    internal static class StudioArtwork
    {
        internal static Bitmap Render(List<StudioPhoto> photos, int layout, string title, string subtitle, string[] speakers, string[] lines, bool fit = false)
        {
            bool comic = layout == 4, collage = layout == 0;
            int n = photos.Count;
            int columns = comic ? (n <= 3 ? 1 : 2) : n <= 2 ? 1 : n <= 4 ? 2 : 3;
            if (layout == 3 && n > 2 && n <= 6) columns = 2;
            int rows = (n + columns - 1) / columns;
            int w = comic ? 1600 : collage ? 1800 : 1080;
            int h = comic ? 210 + rows * (columns == 1 ? 840 : 705) : collage ? 1800 : layout == 1 ? 1080 : layout == 2 ? 1350 : 1920;
            var bitmap = new Bitmap(w, h);
            try
            {
                var ink = comic ? Color.FromArgb(31, 29, 42) : Publication.Ink;
                var paper = comic ? Color.FromArgb(255, 215, 83) : Publication.Paper;
                bool dark = layout == 2 || layout == 3;
                using (var g = Publication.Surface(bitmap, dark ? ink : paper))
                {
                    int margin = comic ? 38 : collage ? 65 : 42;
                    int gap = comic ? 25 : 16;
                    int top = String.IsNullOrWhiteSpace(title) ? margin : comic ? 158 : collage ? 203 : layout == 3 ? 247 : 155;
                    int foot = comic || String.IsNullOrWhiteSpace(subtitle) ? margin : collage ? 180 : layout == 3 ? 295 : 157;
                    if (layout == 3)
                    {
                        top = Math.Max(185, top);
                        foot = Math.Max(185, foot);
                    }
                    var textInk = dark ? paper : ink;
                    Publication.Text(g, title, new Rectangle(margin, 9, w - margin * 2, top - 19), collage ? 93 : 75,
                        textInk, !comic, StringAlignment.Center, comic);
                    if (!comic)
                    {
                        Publication.Text(g, subtitle, new Rectangle(margin, h - foot + 10, w - margin * 2, foot - 26),
                            collage ? 50 : 40, textInk);
                        using (var frame = new Pen(dark ? Publication.Gold : Publication.Bronze, 3))
                            g.DrawRectangle(frame, margin - 14, top - 14, w - 2 * margin + 28, h - top - foot + 28);
                    }
                    int rowHeight = (h - top - foot - (rows - 1) * gap) / rows;
                    for (int i = 0; i < n; i++)
                    {
                        int row = i / columns, column = i % columns;
                        int count = Math.Min(columns, n - row * columns);
                        int width = (w - 2 * margin - (count - 1) * gap) / count;
                        var box = new Rectangle(margin + column * (width + gap), top + row * (rowHeight + gap), width, rowHeight);
                        if (fit) Theme.Fill(g, dark || comic ? Color.FromArgb(14, 33, 37) : Color.FromArgb(239, 232, 214), box, 0);
                        Publication.Photo(g, photos[i].Data, box, !fit);
                        if (!comic) continue;
                        using (var border = new Pen(ink, 10)) g.DrawRectangle(border, box);
                        if (!String.IsNullOrWhiteSpace(lines[i])) Bubble(g, box, speakers[i], lines[i], i % 2 == 1, ink);
                    }
                }
                return bitmap;
            }
            catch { bitmap.Dispose(); throw; }
        }

        private static void Bubble(Graphics g, Rectangle panel, string name, string text, bool right, Color ink)
        {
            int w = Math.Min(panel.Width - 75, 920);
            var box = new Rectangle(right ? panel.Right - w - 35 : panel.Left + 35, panel.Bottom - 254, w, 216);
            int x = right ? box.Right - 130 : box.Left + 130;
            var tip = new Point(x + (right ? -55 : 55), box.Top - 65);
            var a = new Point(x - 35, box.Top + 4);
            var b = new Point(x + 35, box.Top + 4);
            using (var path = Theme.Rounded(box, 46))
            using (var pen = new Pen(ink, 7))
            {
                g.FillPath(Brushes.White, path);
                g.DrawPath(pen, path);
                g.FillPolygon(Brushes.White, new[] { a, tip, b });
                g.DrawLines(pen, new[] { a, tip, b });
            }
            int label = String.IsNullOrEmpty(name) ? 0 : 54;
            if (label != 0) Publication.Text(g, name, new Rectangle(box.Left + 26, box.Top + 8, w - 52, label), 32,
                Color.FromArgb(157, 41, 52), false, StringAlignment.Center, true);
            Publication.Text(g, String.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)),
                new Rectangle(box.Left + 28, box.Top + 9 + label, w - 56, box.Height - label - 22), 45, ink, false, StringAlignment.Center, true);
        }
    }
}
