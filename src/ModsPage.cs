using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private void ShowMods() { OpenMods(null); }

        private async void OpenMods(Sim sim)
        {
            string file = Path.Combine(Path.GetDirectoryName(path), "mods.json");
            ModSettings settings;
            try { settings = ModSettings.Load(file); }
            catch (Exception ex) { AppNotice.Show(this, ex.Message, "Настройки модов"); return; }
            using (var page = new ModsPage(this, file, settings))
            {
                var closed = page.OpenAsync(this);
                if (Directory.Exists(settings.Root)) await page.Scan();
                if (sim != null) page.SimParts(sim);
                await closed;
                if (this.page == "home") RefreshTree(false);
            }
        }

        private sealed partial class ModsPage : Dialog
        {
            private readonly MainWindow host;
            private readonly string store;
            private ModSettings settings;
            private ModCatalog catalog;
            private readonly Panel panel = new Panel { BackColor = Theme.White };
            private readonly Label location = Ui.Label("", 13, Theme.Muted);
            private readonly Label summary = Ui.Label("", 13, Theme.Green, false, true);
            private readonly Label caption = Ui.Label("", 13, Theme.Ink, false, true);
            private readonly Label pictureText = Ui.Label("", 13, Theme.Muted);
            private readonly AppField query = new AppField("Поиск по имени, папке, категории или автору");
            private readonly AppChoice filter = new AppChoice("Фильтр", new[] { "Все моды", "Включённые", "Отключённые", "С превью",
                "Дубликаты", "Конфликты", "Ошибки чтения", "Отслеживаемые", "Корзина", "После патча" }, 0);
            private readonly AppChoice order = new AppChoice("Сортировка", new[] { "По имени", "По категории", "По автору", "По папке", "По размеру" }, 0);
            private readonly DataGridView table = new DataGridView();
            private readonly PictureBox image = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Paper };
            private readonly ActionButton choose, scan, online, updates, trial, toggle, trash, edit, details, prev, next, issues;
            private List<ModFile> rows = new List<ModFile>();
            private int picture;
            private bool filling;
            private bool InTrial { get { return settings.Trial != null || (catalog != null && catalog.Files.Any(m => m.Testing)); } }
            private ModFile Selected
            {
                get
                {
                    int i = table.CurrentCell == null ? -1 : table.CurrentCell.RowIndex;
                    return i < 0 || i >= rows.Count ? null : rows[i];
                }
            }

            internal ModsPage(MainWindow window, string file, ModSettings value) : base("Моды", 892, 620, "", null)
            {
                NavigationPage = true;
                host = window;
                store = file;
                settings = value;
                choose = Ui.Button("Папка Mods", "folder", 136, 36, Choose);
                scan = Ui.Button("Сканировать", null, 124, 36, async () => await Scan());
                online = Ui.Button("Найти моды", null, 154, 36, Internet, true);
                updates = Ui.Button("Обновления", "import", 143, 36, Updates);
                trial = Ui.Button("Помощник 50/50", null, 170, 36, Diagnose);
                toggle = Ui.Button("Отключить", null, 124, 36, ToggleSelection);
                trash = Ui.Button("В корзину", null, 130, 36, () => ChangeFile(ModAction.Trash));
                edit = Ui.Button("Карточка", "edit", 128, 36, EditMod);
                details = Ui.Button("Подробности", null, 136, 36, Details);
                issues = Ui.Button("Пропуски", null, 105, 32, () => AppNotice.Show(this, String.Join("\n", catalog.Errors.Take(10)), "Пропущенные пути"));
                prev = Ui.Button("‹", null, 38, 32, () => ShowImage(picture - 1));
                next = Ui.Button("›", null, 38, 32, () => ShowImage(picture + 1));
                prev.AccessibleName = "Предыдущее превью";
                next.AccessibleName = "Следующее превью";
                image.Click += (s, e) => Enlarge();
                pictureText.TextAlign = caption.TextAlign = ContentAlignment.MiddleCenter;
                location.UseMnemonic = caption.UseMnemonic = false;
                var find = Ui.Label("Поиск", 14, Theme.Ink, false, true);
                find.SetBounds(0, 76, 56, 35);
                panel.Controls.AddRange(new Control[] { location, choose, scan, online, updates, trial, query, find, filter, order,
                    table, image, caption, pictureText, prev, next, summary, issues, toggle, trash, edit, details });
                SetupTools();
                SetupTable();
                panel.Resize += (s, e) => ArrangePanel();
                query.Input.TextChanged += (s, e) => Fill();
                filter.SelectedIndexChanged += (s, e) => Fill();
                order.SelectedIndexChanged += (s, e) => Fill();
                SetWorkspace(panel);
                Fill();
            }

            private void ArrangePanel()
            {
                int w = panel.Width, h = panel.Height, side = Math.Max(206, Math.Min(w / 4, 330));
                int x = w - side;
                choose.Location = Point.Empty;
                scan.Location = new Point(144, 0);
                online.Location = new Point(w - online.Width, 0);
                updates.Location = new Point(online.Left - updates.Width - 8, 0);
                trial.Location = new Point(updates.Left - trial.Width - 8, 0);
                location.SetBounds(3, 39, w - 6, 31);
                order.SetBounds(w - 180, 75, 180, 37);
                filter.SetBounds(order.Left - 201, 75, 192, 37);
                query.SetBounds(58, 75, filter.Left - 67, 37);
                table.SetBounds(0, 125, x - 15, h - 212);
                image.SetBounds(x, 125, side, h - 281);
                caption.SetBounds(x, image.Bottom + 2, side, 30);
                prev.Location = new Point(x, caption.Bottom + 3);
                next.Location = new Point(w - 38, prev.Top);
                pictureText.SetBounds(x + 40, prev.Top, side - 80, 32);
                summary.SetBounds(2, table.Bottom + 4, w - 116, 35);
                issues.Location = new Point(w - issues.Width, summary.Top);
                details.Location = new Point(0, h - 36);
                edit.Location = new Point(details.Right + 8, h - 36);
                tools.Location = new Point(edit.Right + 8, h - 36);
                gallery.Location = new Point(tools.Right + 8, h - 36);
                trash.Location = new Point(w - trash.Width, h - 36);
                toggle.Location = new Point(trash.Left - toggle.Width - 8, h - 36);
            }

            private void SetupTable()
            {
                table.VirtualMode = true;
                table.AllowUserToAddRows = table.AllowUserToDeleteRows = table.AllowUserToResizeRows = false;
                table.ReadOnly = true;
                table.RowHeadersVisible = table.EnableHeadersVisualStyles = false;
                table.MultiSelect = true;
                table.SelectionChanged += (s, e) => { if (!filling) SelectionControls(); };
                table.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
                table.BorderStyle = BorderStyle.None;
                table.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
                table.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
                table.BackgroundColor = Theme.Paper;
                table.GridColor = Theme.Line;
                table.RowTemplate.Height = (int)(36 * Interface.Scale);
                table.ColumnHeadersHeight = 34;
                table.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.White, ForeColor = Theme.Ink,
                    SelectionBackColor = Theme.SoftGreen, SelectionForeColor = Theme.Green, Font = Theme.Font(13), Padding = new Padding(4, 0, 0, 0) };
                table.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Paper, ForeColor = Theme.Muted,
                    Font = Theme.Font(13, FontStyle.Bold), Padding = new Padding(4, 0, 0, 0) };
                string[] titles = { "Файл", "Категория", "Автор", "Статус" };
                int[] weights = { 35, 18, 19, 28 };
                for (int i = 0; i < titles.Length; i++)
                    table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Interface.T(titles[i]), FillWeight = weights[i],
                        AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, SortMode = DataGridViewColumnSortMode.NotSortable });
                table.CellValueNeeded += (s, e) =>
                {
                    if (e.RowIndex < 0 || e.RowIndex >= rows.Count) return;
                    var m = rows[e.RowIndex];
                    e.Value = e.ColumnIndex == 0 ? m.Name : e.ColumnIndex == 1 ? Interface.T(m.Category) : e.ColumnIndex == 2 ? Interface.T(m.Author) : Status(m);
                };
                table.ColumnHeaderMouseClick += (s, e) => { if (e.ColumnIndex >= 0 && e.ColumnIndex <= 2) order.SelectedIndex = e.ColumnIndex; };
                table.CurrentCellChanged += (s, e) => { if (!filling) Selection(); };
                table.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Details(); };
            }

            private string Status(ModFile m)
            {
                if (m.Trashed) return m.State;
                var status = new List<string> { Interface.T(m.State) };
                if (m.Warning != null) status.Add("Ошибка");
                if (m.Copies != null) status.Add("Дубль");
                if (m.Conflicts.Count > 0) status.Add("Конфликт?");
                var info = settings.Get(m);
                if (!String.IsNullOrEmpty(info.Source)) status.Add(info.Update);
                return String.Join(" · ", status);
            }

            private bool Matches(ModFile m)
            {
                if (m.Trashed != (filter.SelectedIndex == 8)) return false;
                switch (filter.SelectedIndex)
                {
                    case 1: return m.Active;
                    case 2: return m.Disabled || m.Testing;
                    case 3: return m.PictureCount > 0;
                    case 4: return m.Copies != null;
                    case 5: return m.Conflicts.Count > 0;
                    case 6: return m.Warning != null;
                    case 9: return settings.Log.Pending(m);
                    case 7: return !String.IsNullOrEmpty(settings.Get(m).Source);
                    default: return true;
                }
            }

            private void Fill(string focus = null)
            {
                if (filling) return;
                filling = true;
                if (focus == null && Selected != null) focus = Selected.Relative;
                var all = catalog == null ? new List<ModFile>() : catalog.Files;
                var items = all.Where(Matches);
                string text = query.Input.Text.Trim();
                if (text.Length > 0) items = items.Where(m => (m.Relative + " " + m.Author + " " + m.Category)
                    .IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0);
                rows = items.OrderByDescending(m => order.SelectedIndex == 4 ? m.Length : 0)
                    .ThenBy(m => order.SelectedIndex == 1 ? m.Category : order.SelectedIndex == 2 ? m.Author :
                        order.SelectedIndex == 3 ? m.Relative : "").ThenBy(m => m.Name).ToList();
                table.ClearSelection();
                table.RowCount = rows.Count;
                if (rows.Count > 0)
                {
                    int row = Math.Max(0, rows.FindIndex(m => m.Relative == focus));
                    table.CurrentCell = table[0, row];
                    table.Rows[row].Selected = true;
                }
                table.Invalidate();
                location.Text = settings.Root;
                bool testing = InTrial;
                choose.Enabled = !testing || catalog == null;
                trial.Text = testing ? "Продолжить тест" : "Помощник 50/50";
                trial.Surface = testing ? Theme.SoftGreen : Theme.White;
                trial.Enabled = catalog != null;
                updates.Enabled = catalog != null;
                issues.Visible = catalog != null && catalog.Errors.Count > 0;
                summary.Text = catalog == null ? "Выберите папку с файлами .package и .ts4script" :
                    testing ? "Идёт тест 50/50. Нажмите «Продолжить тест», чтобы вернуть файлы." :
                    "Показано " + rows.Count + "  ·  Дубли " + all.Count(m => m.Copies != null) + "  ·  Возможные конфликты " +
                    all.Count(m => m.Conflicts.Count > 0) + "  ·  Ошибки " + all.Count(m => m.Warning != null) + "  ·  Корзина " + all.Count(m => m.Trashed);
                filling = false;
                Selection();
            }

            private void Selection()
            {
                var m = Selected;
                trash.Text = m != null && m.Trashed ? "Восстановить" : "В корзину";
                trash.ForeColor = m != null && m.Trashed ? Theme.Green : Theme.Danger;
                details.Enabled = m != null;
                SelectionControls();
                ShowImage(0);
            }

            private void ShowImage(int index)
            {
                var m = Selected;
                picture = index;
                var old = image.Image;
                image.Image = m == null ? null : m.Preview(index);
                if (old != null) old.Dispose();
                image.Cursor = image.Image == null ? Cursors.Default : Cursors.Hand;
                caption.Text = m == null ? "Нет выбранного мода" : m.Name;
                pictureText.Text = m == null || m.PictureCount == 0 ? "Нет превью" : image.Image == null ? "Недоступно" :
                    (index + 1) + " из " + m.PictureCount;
                prev.Enabled = index > 0;
                next.Enabled = m != null && index + 1 < m.PictureCount;
            }

            private async void Enlarge()
            {
                if (image.Image == null) return;
                using (var dialog = new Dialog("Превью", 740, 670, "Закрыть", null))
                {
                    dialog.Add(new PictureBox { Image = image.Image, SizeMode = PictureBoxSizeMode.Zoom,
                        Height = Math.Min(460, host.ClientSize.Height - 288), BackColor = Theme.Paper });
                    dialog.Note(Selected.Relative, 42);
                    await dialog.OpenAsync(this);
                }
            }

            private void Details()
            {
                var m = Selected;
                if (m == null) return;
                var lines = new List<string> { m.Relative, m.Category + "  ·  " + m.Author + "  ·  " +
                    (m.Length / 1048576d).ToString("0.##") + " МБ", Status(m) };
                if (m.Warning != null) lines.Add("\nНе удалось прочитать файл. " + m.Warning);
                if (m.Copies != null)
                {
                    lines.Add("\nИдентичные файлы (SHA-256)");
                    lines.AddRange(m.Copies.Where(c => c != m).Take(20).Select(c => c.Relative));
                }
                if (m.Conflicts.Count > 0)
                {
                    lines.Add("\nВозможное пересечение ресурсов или скриптов. Совпадение может быть намеренным.");
                    lines.Add("Пример  " + m.ConflictKey);
                    lines.AddRange(m.Conflicts.Select(c => c.Relative));
                }
                var info = settings.Get(m);
                if (!String.IsNullOrEmpty(info.Source)) lines.Add("\n" + info.Source + "  ·  Установлено " + (String.IsNullOrEmpty(info.Installed) ? "?" : info.Installed)
                    + "  ·  " + info.Update + "  " + info.Checked);
                AppNotice.Show(this, String.Join("\n", lines), "Сведения о моде");
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && toolsMenu != null) toolsMenu.Dispose();
                if (disposing && image.Image != null) { image.Image.Dispose(); image.Image = null; }
                base.Dispose(disposing);
            }
        }
    }
}
