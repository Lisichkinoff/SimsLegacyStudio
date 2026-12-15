using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed class FilePicker : Dialog
    {
        private readonly bool save;
        private static readonly Dictionary<string, string> recent = new Dictionary<string, string>();
        private string current;
        private TextBox address, name;
        private AppList list;
        private AppChoice types;
        private PictureBox preview;
        private Label summary;
        private string[] filters;
        private bool updating;

        internal string Title { set { Text = value; } }
        internal string Filter = "Все файлы|*.*", DefaultExt, InitialDirectory, FileName;
        internal string[] FileNames;
        internal bool Multiselect, FoldersOnly, AddExtension, PreviewImages;

        internal FilePicker(bool save = false) : base("Выбор файла", 758, 595, save ? "Сохранить" : "Открыть")
        {
            this.save = save;
        }

        internal override Task<DialogResult> OpenAsync(Control owner)
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] shortcuts = new[] { docs, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Path.Combine(home, "Downloads"),
                Path.Combine(docs, "Electronic Arts", "The Sims 4", "Screenshots"), home };
            var places = shortcuts.Where(Directory.Exists).Concat(Environment.GetLogicalDrives()).Distinct().ToList();
            var row = new FlowLayoutPanel { Height = 42, WrapContents = false };
            var jump = new AppChoice("Быстрый переход", new[] { "Быстрый переход" }.Concat(places.Select(p =>
                Path.GetFileName(p).Length == 0 ? p : Path.GetFileName(p))).ToArray(), 0) { Width = 235 };
            jump.SelectedIndexChanged += (s, e) =>
            {
                if (jump.SelectedIndex == 0) return;
                Go(places[jump.SelectedIndex - 1]);
                jump.SelectedIndex = 0;
            };
            row.Controls.Add(jump);
            row.Controls.Add(Ui.Button("Вверх", "undo", 96, 36, () =>
            {
                if (current == null) return;
                var parent = Directory.GetParent(current);
                if (parent != null) Go(parent.FullName);
            }));
            filters = Filter.Split('|');
            if (!FoldersOnly)
            {
                types = new AppChoice("Формат", filters.Where((v, i) => i % 2 == 0).ToArray(), 0) { Width = save ? 188 : 320 };
                types.SelectedIndexChanged += (s, e) => Go(current);
                row.Controls.Add(types);
            }
            if (save || FoldersOnly) row.Controls.Add(Ui.Button("Новая папка", "plus", 141, 36, NewFolder));
            Add(row, 4);
            var pathRow = new FlowLayoutPanel { Height = 43, WrapContents = false };
            var field = new AppField("Путь к папке") { Width = 565 };
            address = field.Input;
            address.MaxLength = 4096;
            pathRow.Controls.Add(field);
            pathRow.Controls.Add(Ui.Button("Перейти", "arrow", 111, 36, () => Go(address.Text)));
            address.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(address.Text); }
            };
            Add(pathRow, 5);
            list = new AppList { AccessibleName = "Папки и файлы", ItemHeight = 28, Height = Math.Max(134,
                Math.Min(355, owner.FindForm().ClientSize.Height - (FoldersOnly ? 370 : 448))),
                SelectionMode = Multiselect ? SelectionMode.MultiExtended : SelectionMode.One };
            list.SelectedIndexChanged += (s, e) => SelectionChanged();
            list.DoubleClick += (s, e) => OpenSelection();
            list.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; OpenSelection(); }
                else if (Multiselect && e.Control && e.KeyCode == Keys.A)
                {
                    e.SuppressKeyPress = true;
                    updating = true;
                    list.BeginUpdate();
                    for (int i = 0; i < list.Items.Count; i++) list.SetSelected(i, !((Entry)list.Items[i]).Folder);
                    list.EndUpdate();
                    updating = false;
                    SelectionChanged();
                }
            };
            if (PreviewImages)
            {
                var browser = new Panel { Height = list.Height };
                list.Width = 442;
                preview = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Paper };
                preview.SetBounds(454, 0, 236, list.Height);
                browser.Controls.AddRange(new Control[] { list, preview });
                Add(browser, 5);
            }
            else Add(list, 5);
            summary = Ui.Label("", 13, Theme.Muted);
            summary.Height = 27;
            Add(summary, 4);
            if (FoldersOnly) SaveButton.Text = "Выбрать";
            else
            {
                name = Field("Имя файла", FileName);
                name.MaxLength = 4096;
                name.TextChanged += (s, e) =>
                {
                    if (updating) return;
                    list.ClearSelected();
                    summary.Text = "";
                };
            }
            CanAcceptAsync = AcceptAsync;
            string last;
            if (String.IsNullOrEmpty(InitialDirectory) && recent.TryGetValue(Filter, out last)) InitialDirectory = last;
            Go(Directory.Exists(InitialDirectory) ? InitialDirectory : Directory.Exists(docs) ? docs : home);
            return base.OpenAsync(owner);
        }

        private async void NewFolder()
        {
            if (current == null) return;
            using (var dialog = new Dialog("Новая папка", 520, 265, "Создать"))
            {
                var input = dialog.Field("Название папки", "");
                string path = null;
                dialog.ValidateAndSave = () =>
                {
                    string value = input.Text.Trim();
                    if (value.Length == 0 || value.EndsWith(".") || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        throw new InvalidDataException("Проверьте название папки.");
                    try
                    {
                        path = Path.Combine(current, value);
                        if (Directory.Exists(path)) throw new IOException("Такая папка уже есть.");
                        Directory.CreateDirectory(path);
                    }
                    catch (Exception ex) { throw new InvalidDataException(ex.Message); }
                };
                if (await dialog.OpenAsync(this) == DialogResult.OK) Go(path);
            }
        }

        private sealed class Entry
        {
            internal readonly string Name;
            internal readonly bool Folder;
            internal Entry(string name, bool folder) { Name = name; Folder = folder; }
            public override string ToString() { return Folder ? "[Папка]    " + Name : Name; }
        }

        private bool Matches(string file)
        {
            string[] patterns = filters[types.SelectedIndex * 2 + 1].Split(';');
            return patterns.Any(pattern => pattern == "*.*" || file.EndsWith(pattern.TrimStart('*'), StringComparison.OrdinalIgnoreCase));
        }

        private void Go(string path)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(path)) throw new IOException("Введите путь к папке.");
                var directory = new DirectoryInfo(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
                var entries = directory.GetDirectories().OrderBy(d => d.Name).Select(d => new Entry(d.Name, true)).ToList();
                if (!FoldersOnly)
                    entries.AddRange(directory.EnumerateFiles().Where(f => Matches(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc)
                        .Select(f => new Entry(f.Name, false)));
                updating = true;
                list.BeginUpdate();
                try
                {
                    list.Items.Clear();
                    ClearPreview();
                    list.Items.AddRange(entries.ToArray());
                    if (current != null && !save && name != null) name.Clear();
                    current = address.Text = directory.FullName;
                    address.SelectionStart = address.TextLength;
                    address.ScrollToCaret();
                    Summary();
                }
                finally { list.EndUpdate(); updating = false; }
            }
            catch (Exception ex)
            {
                summary.Text = "Не удалось открыть папку. " + ex.Message;
                address.Text = path;
            }
        }

        private void Summary()
        {
            summary.Text = list.Items.Count == 0 ? "Папка пуста или нет подходящих файлов." :
                Multiselect ? "Для выбора нескольких файлов удерживайте Ctrl или Shift." :
                FoldersOnly ? "Выберите папку в списке или используйте текущую." : "Двойной щелчок открывает папку или файл.";
        }

        private void SelectionChanged()
        {
            if (updating) return;
            ClearPreview();
            var files = list.SelectedItems.Cast<Entry>().Where(f => !f.Folder).ToList();
            if (files.Count == 0) { Summary(); return; }
            updating = true;
            name.Text = files.Count == 1 ? files[0].Name : "";
            summary.Text = "Выбрано файлов " + files.Count;
            updating = false;
            if (preview != null && files.Count == 1)
            {
                try { preview.Image = Photos.Read(Photos.Import(Path.Combine(current, files[0].Name), 480), true); }
                catch (Exception) { summary.Text = "Предпросмотр недоступен."; }
            }
        }

        private void ClearPreview()
        {
            if (preview == null || preview.Image == null) return;
            var old = preview.Image;
            preview.Image = null;
            old.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClearPreview();
            base.Dispose(disposing);
        }

        private void OpenSelection()
        {
            var entry = list.SelectedItem as Entry;
            if (entry == null) return;
            if (entry.Folder) Go(Path.Combine(current, entry.Name));
            else SaveButton.PerformClick();
        }

        private async Task<bool> AcceptAsync()
        {
            try
            {
                if (current == null || address.Text != current) { Go(address.Text); return false; }
                var chosen = list.SelectedItems.Cast<Entry>().ToList();
                var folder = chosen.FirstOrDefault(e => e.Folder);
                if (FoldersOnly)
                {
                    FileName = folder == null ? current : Path.Combine(current, folder.Name);
                    if (!Directory.Exists(FileName)) throw new IOException("Папка больше недоступна.");
                    return true;
                }
                if (folder != null && chosen.Count == 1) { Go(Path.Combine(current, folder.Name)); return false; }
                var files = chosen.Where(e => !e.Folder).Select(e => Path.Combine(current, e.Name)).ToArray();
                if (files.Length == 0)
                {
                    string value = name.Text.Trim().Trim('"');
                    if (value.Length == 0) throw new IOException("Укажите имя файла.");
                    files = new[] { Path.GetFullPath(Path.Combine(current, value)) };
                }
                var path = files[0];
                if (Directory.Exists(path)) { Go(path); return false; }
                if (save)
                {
                    if (AddExtension && !Matches(path))
                        path += types.SelectedIndex == 0 ? "." + DefaultExt.TrimStart('.') : filters[types.SelectedIndex * 2 + 1].Split(';')[0].TrimStart('*');
                    if (!Directory.Exists(Path.GetDirectoryName(path)) || Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        throw new IOException("Проверьте папку и имя файла.");
                    if (File.Exists(path) && await AppNotice.Present(this, "Заменить существующий файл?\n" + path, "Сохранение файла",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;
                    files[0] = path;
                }
                else if (files.Any(f => !Matches(f) || !File.Exists(f)))
                    throw new IOException("Файл не найден или не подходит по формату.");
                FileNames = files;
                FileName = files[0];
                recent[Filter] = Path.GetDirectoryName(FileName);
                return true;
            }
            catch (Exception ex) { throw new InvalidDataException(ex.Message); }
        }
    }
}
