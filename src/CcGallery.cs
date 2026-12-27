using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private sealed partial class ModsPage
        {
            internal async void SimParts(Sim sim = null)
            {
                if (catalog == null) return;
                ulong id;
                if (sim == null)
                {
                    var sims = host.tree.Sims.Where(m => !m.IsAnimal() && UInt64.TryParse(m.GameId, out id)).OrderBy(m => m.Name).ToList();
                    if (sims.Count == 0) { AppNotice.Show(this, "Сначала импортируйте симов из сохранения в текущую династию."); return; }
                    using (var d = new Dialog("CC конкретного сима", 610, 520, "Выбрать слот"))
                    {
                        d.Note("Выберите сима из текущей династии, затем сохранение с его нарядами. Поиск использует игровой ID.", 56);
                        var list = new AppList { Height = 218 };
                        list.Items.AddRange(sims.Select(m => m.Name + "   ·   " + m.GameId).ToArray());
                        list.SelectedIndex = 0;
                        d.Add(list);
                        if (await d.OpenAsync(this) != DialogResult.OK || list.SelectedIndex < 0) return;
                        sim = sims[list.SelectedIndex];
                    }
                }
                if (!UInt64.TryParse(sim.GameId, out id) || id == 0) { AppNotice.Show(this, "Нет игрового ID."); return; }
                var file = await host.SelectGameSave(false);
                if (file == null) return;
                try
                {
                    var parts = await host.RunWithProgress("Чтение нарядов", () => ModTools.ReadParts(file, id), this);
                    if (parts.Count == 0) { AppNotice.Show(this, "Нет доступных данных нарядов у этого сима."); return; }
                    Gallery(ModTools.Matches(catalog, parts), sim.Name);
                }
                catch (Exception ex) { AppNotice.Show(this, ex.Message); }
            }

            private async void Gallery(Dictionary<ModFile, string> matches, string name = "")
            {
                using (var hints = Ui.Hints())
                using (var d = new Dialog(matches == null ? "CC-галерея" : "Наряды · " + name, 915, 650, "", null))
                {
                    var content = new Panel { BackColor = Theme.White };
                    var category = new AppChoice("Категория CC", new[] { "Все категории", "Одежда", "Причёски", "Мебель", "Другое CAS" }, 0);
                    var hint = Ui.Label(matches == null ? Interface.T("Нажмите на карточку, чтобы перейти к файлу.") :
                        "Совпадения по ID деталей CAS. (?) — несколько пакетов. Возможны замены ресурсов игры.", 13, Theme.Muted);
                    var grid = new TableLayoutPanel { ColumnCount = 4, RowCount = 2, BackColor = Theme.White };
                    for (int i = 0; i < 4; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
                    for (int i = 0; i < 2; i++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
                    var note = Ui.Label("", 14, Theme.Muted);
                    int start = 0;
                    Action render = null;
                    var left = Ui.Button("‹", null, 48, 34, () => { start -= 8; render(); });
                    var right = Ui.Button("›", null, 48, 34, () => { start += 8; render(); });
                    content.Controls.AddRange(new Control[] { category, hint, grid, note, left, right });
                    content.Resize += (s, e) =>
                    {
                        int w = content.Width, h = content.Height;
                        category.SetBounds(0, 0, 212, 38);
                        hint.SetBounds(226, 0, w - 230, 41);
                        grid.SetBounds(0, 46, w, h - 92);
                        note.SetBounds(5, h - 36, w - 125, 35);
                        left.Location = new Point(w - 106, h - 36);
                        right.Location = new Point(w - 48, h - 36);
                    };
                    d.SetWorkspace(content);
                    ModFile focus = null;
                    render = () =>
                    {
                        var files = (matches == null ? catalog.Files.Where(m => !m.Trashed && m.Name.EndsWith(".package", StringComparison.OrdinalIgnoreCase))
                            : matches.Keys.AsEnumerable()).Where(m => category.SelectedIndex == 0 || m.Category == category.Text)
                            .OrderByDescending(m => m.PictureCount > 0).ThenBy(m => m.Name).ToList();
                        grid.SuspendLayout();
                        foreach (Control old in grid.Controls.Cast<Control>().ToArray()) old.Dispose();
                        foreach (var file in files.Skip(start).Take(8))
                        {
                            var tile = new RoundedPanel(15) { Dock = DockStyle.Fill, BackColor = Theme.Paper, Margin = new Padding(5), Cursor = Cursors.Hand };
                            var cover = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill, Image = file.Preview(0) };
                            cover.Disposed += (s, e) => { if (cover.Image != null) cover.Image.Dispose(); };
                            var label = Ui.Label(file.Name, 13, Theme.Ink, false, true);
                            label.UseMnemonic = false;
                            label.Dock = DockStyle.Bottom;
                            label.Height = 25;
                            label.TextAlign = ContentAlignment.MiddleCenter;
                            var state = Ui.Label(Interface.T(file.Category) + " · " + Interface.T(file.State), 12, Theme.Green);
                            state.Height = 24;
                            state.Dock = DockStyle.Bottom;
                            state.TextAlign = ContentAlignment.MiddleCenter;
                            tile.Controls.AddRange(new Control[] { cover, label, state });
                            cover.Paint += (s, e) =>
                            {
                                if (cover.Image == null) Theme.Text(e.Graphics, Interface.T("Нет превью"), state.Font, Theme.Muted, cover.ClientRectangle, StringAlignment.Center);
                            };
                            foreach (Control control in new Control[] { tile, label, cover, state })
                            {
                                hints.SetToolTip(control, file.Relative + (matches == null ? "" : "\nCASP · " + matches[file]));
                                control.Click += (s, e) => { focus = file; d.Finish(DialogResult.OK); };
                            }
                            grid.Controls.Add(tile);
                        }
                        grid.ResumeLayout();
                        left.Enabled = start > 0;
                        right.Enabled = start + 8 < files.Count;
                        note.Text = files.Count == 0 ? "Совпадений нет. Проверьте категорию, слот и папку Mods." :
                            (start + 1) + "–" + Math.Min(start + 8, files.Count) + " из " + files.Count;
                    };
                    category.SelectedIndexChanged += (s, e) => { start = 0; render(); };
                    render();
                    await d.OpenAsync(this);
                    if (focus != null)
                    {
                        query.Input.Clear();
                        filter.SelectedIndex = 0;
                        Fill(focus.Relative);
                        if (matches != null) AppNotice.Show(this, focus.Relative + "\n" + matches[focus] +
                            "\n(?) — идентификатор найден в нескольких пакетах.", "Детали CAS");
                    }
                }
            }
        }
    }
}
