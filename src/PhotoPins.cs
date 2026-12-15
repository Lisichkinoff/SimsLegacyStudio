using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private async Task<bool> PlacePins(Control owner, StudioPhoto draft)
        {
            var members = tree.Sims.OrderByDescending(s => draft.People.Contains(s.Id)).ThenBy(s => s.Name).ToList();
            var names = members.ToDictionary(s => s.Id, s => s.Name);
            using (var dialog = new Dialog("Персонажи на снимке", 935, 830, "Готово"))
            {
                var picture = Photos.Thumbnail(draft.Data, Math.Max(220, dialog.ClientSize.Height - 244));
                if (picture.Image == null) { AppNotice.Show(owner, "Снимок не удалось прочитать."); return false; }
                dialog.Add(picture, 4);
                var toolbar = new FlowLayoutPanel { Height = 42, WrapContents = false };
                var person = new AppChoice("Персонаж", members.Select(s => s.Name).ToArray(), 0) { Width = 395 };
                bool changed = false;
                var remove = Ui.Button("Убрать метку", "close", 165, 36, () =>
                {
                    if (person.SelectedIndex < 0) return;
                    string id = members[person.SelectedIndex].Id;
                    if (draft.Pins.RemoveAll(pin => pin.SimId == id) != 0) changed = true;
                    picture.Invalidate();
                });
                var show = new AppCheckBox { Text = "Показать метки", Checked = true, Width = 185, Height = 36,
                    ForeColor = Theme.Ink, Font = Theme.Font(14) };
                toolbar.Controls.AddRange(new Control[] { person, remove, show });
                dialog.Add(toolbar, 2);
                dialog.Note(members.Count == 0 ? "Для отметок добавьте персонажей в династию." :
                    "Выберите имя и щёлкните по персонажу. Повторный щелчок перенесёт метку. Список участников можно изменить в разделе «Отметки».", 43);

                Func<RectangleF> bounds = () =>
                {
                    var image = picture.Image;
                    float ratio = Math.Min((float)picture.Width / image.Width, (float)picture.Height / image.Height);
                    float w = image.Width * ratio, h = image.Height * ratio;
                    return new RectangleF((picture.Width - w) / 2, (picture.Height - h) / 2, w, h);
                };
                Action refresh = () =>
                {
                    remove.Enabled = person.SelectedIndex >= 0 && draft.Pins.Any(p => p.SimId == members[person.SelectedIndex].Id);
                    picture.Invalidate();
                };
                person.SelectedIndexChanged += (s, e) => refresh();
                show.CheckedChanged += (s, e) => refresh();
                remove.Click += (s, e) => refresh();
                picture.MouseClick += (s, e) =>
                {
                    var box = bounds();
                    if (e.Button != MouseButtons.Left || !box.Contains(e.Location) || person.SelectedIndex < 0) return;
                    string id = members[person.SelectedIndex].Id;
                    if (!draft.People.Contains(id)) draft.People.Add(id);
                    draft.Pins.RemoveAll(pin => pin.SimId == id);
                    draft.Pins.Add(new PhotoPin { SimId = id, X = (e.X - box.Left) / box.Width, Y = (e.Y - box.Top) / box.Height });
                    changed = true;
                    show.Checked = true;
                    refresh();
                };
                picture.Paint += (s, e) =>
                {
                    if (!show.Checked) return;
                    var box = bounds();
                    var g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var font = Theme.Font(14, FontStyle.Bold))
                    foreach (var pin in draft.Pins)
                    {
                        string name;
                        if (!names.TryGetValue(pin.SimId, out name)) continue;
                        float x = box.Left + pin.X * box.Width, y = box.Top + pin.Y * box.Height;
                        float w = Math.Min(270, g.MeasureString(name, font).Width + 18);
                        var tag = new RectangleF(Math.Max(0, Math.Min(picture.Width - w, x - w / 2)),
                            y < 44 ? y + 10 : y - 39, w, 28);
                        Theme.Fill(g, Color.FromArgb(224, 15, 47, 77), tag, 9);
                        Theme.Text(g, name, font, Color.White, tag, StringAlignment.Center);
                        g.FillEllipse(Brushes.White, x - 6, y - 6, 12, 12);
                        g.FillEllipse(Brushes.SeaGreen, x - 4, y - 4, 8, 8);
                    }
                };
                refresh();
                return await dialog.OpenAsync(owner) == DialogResult.OK && changed;
            }
        }
    }
}
