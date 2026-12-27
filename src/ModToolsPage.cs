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
        private sealed partial class ModsPage
        {
            private ActionButton tools, gallery;

            private void SetupTools()
            {
                tools = Ui.Button("Инструменты", "tune", 146, 36, Tools);
                gallery = Ui.Button("CC-галерея", "photo", 132, 36, () => Gallery(null));
                panel.Controls.AddRange(new Control[] { tools, gallery });
            }

            private List<ModFile> SelectionFiles()
            {
                return table.SelectedRows.Cast<DataGridViewRow>().Where(r => r.Index >= 0 && r.Index < rows.Count)
                    .Select(r => rows[r.Index]).ToList();
            }

            private void SelectionControls()
            {
                int n = table.Rows.GetRowCount(DataGridViewElementStates.Selected);
                gallery.Enabled = catalog != null;
                if (n > 1)
                {
                    toggle.Text = "Группа · " + n;
                    edit.Enabled = trash.Enabled = false;
                    toggle.Enabled = !InTrial && filter.SelectedIndex != 8;
                }
                else
                {
                    var m = Selected;
                    if (table.CurrentCell != null && !table.CurrentCell.Selected) m = null;
                    toggle.Text = m != null && m.Disabled ? "Включить" : "Отключить";
                    toggle.Enabled = n > 0 && m != null && !m.Trashed && !InTrial;
                    edit.Enabled = n > 0 && m != null && !m.Trashed;
                    trash.Enabled = n > 0 && m != null && !InTrial;
                }
            }

            private async void ToggleSelection()
            {
                var files = SelectionFiles();
                if (files.Count == 0 || InTrial || files.Any(m => m.Trashed)) return;
                if (files.Count == 1) { await ApplySet(files, "Изменение мода", false); return; }
                using (var d = new Dialog("Групповая операция", 610, 445, "Применить"))
                {
                    var action = d.Choice("Выбрано файлов · " + files.Count, new[] { "Включить", "Отключить" }, 0);
                    var list = new AppList { Height = 146 };
                    list.Items.AddRange(files.Select(m => m.Relative).ToArray());
                    d.Add(list);
                    if (await d.OpenAsync(this) == DialogResult.OK)
                        await ApplySet(files.Where(m => m.Active != (action.SelectedIndex == 0)).ToList(), d.Text, false);
                }
            }

            private async Task ApplySet(List<ModFile> changes, string title, bool reset)
            {
                if (changes.Count == 0) { summary.Text = "Набор уже соответствует выбору."; return; }
                try
                {
                    CheckGame();
                    await host.RunWithProgress(title, () => { ModMoves.Apply(catalog, changes, ModAction.Toggle); return true; }, this);
                }
                catch (Exception ex) { AppNotice.Show(this, ex.Message, title); return; }
                if (reset) { query.Input.Clear(); filter.SelectedIndex = 0; }
                await Scan(changes[0].Relative, true);
            }

            private AppMenu toolsMenu;

            private void Tools()
            {
                if (toolsMenu != null) return;
                var menu = toolsMenu = new AppMenu();
                menu.Closed += (s, e) =>
                {
                    toolsMenu = null;
                    if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(menu.Dispose));
                    else menu.Dispose();
                };
                bool ready = catalog != null, unlocked = ready && !InTrial;
                menu.Items.Add("Профили модов…", null, (s, e) => Profiles()).Enabled = unlocked;
                menu.Items.Add("Избранное…", null, (s, e) => Favorites());
                menu.Items.Add("Резервные копии Mods…", null, async (s, e) =>
                {
                    if (await host.GameCopies(this, settings.Root)) await Scan();
                }).Enabled = !InTrial;
                menu.Items.Add("Разложить выбранные по папкам…", null, (s, e) => Organize()).Enabled =
                    unlocked && filter.SelectedIndex != 8 && SelectionFiles().Count > 0;
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("CC конкретного сима…", null, (s, e) => SimParts()).Enabled = ready;
                menu.Items.Add("Проверить зависимости…", null, (s, e) => Report("Зависимости",
                    "Проверяются модули MCCC и обязательные файлы из карточек включённых модов. Укажите имена библиотек в «Карточке».",
                    ModTools.Dependencies(catalog, settings))).Enabled = ready;
                menu.Items.Add("Разобрать LastException…", null, (s, e) => ExceptionLog()).Enabled = ready;
                menu.Items.Add("Проверка после патча…", null, (s, e) => Patch()).Enabled = unlocked;
                menu.Items.Add("История установки…", null, (s, e) => Report("История установки",
                    "Изменения между сканированиями. Для исходного списка указано время изменения файла. Хранятся последние 2 000 записей.",
                    settings.Log.History)).Enabled = ready;
                menu.Show(tools, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
            }

            private async void Report(string title, string hint, IEnumerable<string> lines)
            {
                using (var d = new Dialog(title, 780, 560, "Закрыть", null))
                {
                    d.Note(hint, 54);
                    string body = String.Join(Environment.NewLine, lines);
                    d.Add(new TextBox { Multiline = true, ReadOnly = true, Height = 268, ScrollBars = ScrollBars.Vertical,
                        BackColor = Theme.Paper, ForeColor = Theme.Ink, BorderStyle = BorderStyle.None, Font = Theme.Font(14),
                        Text = body.Length == 0 ? "Совпадений нет." : body });
                    await d.OpenAsync(this);
                }
            }

            private bool Favorite(ModOnline.Hit hit, bool change)
            {
                var found = settings.Favorites.FirstOrDefault(b => b.Url == hit.Url);
                if (!change) return found != null;
                var copy = settings.Favorites.ToList();
                if (found != null) settings.Favorites.Remove(found);
                else settings.Favorites.Insert(0, new Bookmark { Title = hit.Title, Url = hit.Url, Source = hit.Source });
                try { SaveSettings(); }
                catch { settings.Favorites = copy; throw; }
                return found == null;
            }

            private async void Favorites()
            {
                using (var d = new Dialog("Избранное", 700, 540, "Закрыть", null))
                {
                    d.Note("Сохраните ссылку кнопкой «В избранное» в карточке найденного мода.", 34);
                    var list = new AppList { Height = 180 };
                    list.Items.AddRange(settings.Favorites.ToArray());
                    d.Add(list);
                    d.Add(Ui.Button("Открыть на сайте", "export", 196, 36, () =>
                    {
                        if (list.SelectedIndex >= 0) OpenLink(d, ((Bookmark)list.SelectedItem).Url);
                    }));
                    d.Add(Ui.Button("Убрать из избранного", "close", 212, 36, () =>
                    {
                        var item = list.SelectedItem as Bookmark;
                        if (item == null) return;
                        try { Favorite(new ModOnline.Hit { Url = item.Url }, true); list.Items.Remove(item); }
                        catch (Exception ex) { AppNotice.Show(d, ex.Message); }
                    }));
                    await d.OpenAsync(this);
                }
            }

            private async void Profiles()
            {
                using (var d = new Dialog("Профили модов", 710, 650, "Применить"))
                {
                    d.Note("Сохраните включённые файлы под новым именем. При применении файлы вне профиля отключатся. По слоту можно найти связанный профиль.", 54);
                    var list = new AppList { Height = 120 };
                    list.Items.AddRange(settings.Profiles.Where(p => String.Equals(p.Root, catalog.Root, StringComparison.OrdinalIgnoreCase)).ToArray());
                    d.Add(list);
                    if (list.Items.Count > 0) list.SelectedIndex = 0;
                    d.Add(Ui.Button("Найти профиль по слоту…", "search", 240, 36, async () =>
                    {
                        string save = await host.SelectGameSave(true);
                        if (save == null) return;
                        var linked = list.Items.Cast<ModProfile>().FirstOrDefault(p =>
                            String.Equals(p.Slot, save, StringComparison.OrdinalIgnoreCase));
                        if (linked == null) AppNotice.Show(d, "У этого слота пока нет профиля.");
                        else list.SelectedItem = linked;
                    }));
                    var name = d.Field("Название нового профиля", "");
                    string slot = null;
                    var pick = new ActionButton("Связать со слотом…", "folder") { Height = 36 };
                    pick.Click += async (s, e) =>
                    {
                        string file = await host.SelectGameSave(true);
                        if (file != null) { slot = file; pick.Text = Path.GetFileName(file); }
                    };
                    d.Add(pick);
                    d.Add(Ui.Button("Сохранить текущий набор", "plus", 254, 36, () =>
                    {
                        string title = name.Text.Trim();
                        if (title.Length == 0 || list.Items.Cast<ModProfile>().Any(p => p.Name.Equals(title, StringComparison.CurrentCultureIgnoreCase)))
                        { AppNotice.Show(d, "Укажите новое название профиля."); return; }
                        var profile = ModProfile.Capture(catalog, title, slot);
                        settings.Profiles.Add(profile);
                        try { SaveSettings(); list.Items.Add(profile); list.SelectedItem = profile; name.Clear(); }
                        catch (Exception ex) { settings.Profiles.Remove(profile); AppNotice.Show(d, ex.Message); }
                    }));
                    d.Add(Ui.Button("Удалить выбранный профиль", "close", 254, 36, async () =>
                    {
                        var item = list.SelectedItem as ModProfile;
                        if (item == null || await AppNotice.Present(d, "Удалить профиль «" + item.Name + "»?", d.Text,
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        settings.Profiles.Remove(item);
                        try { SaveSettings(); list.Items.Remove(item); }
                        catch (Exception ex) { settings.Profiles.Add(item); AppNotice.Show(d, ex.Message); }
                    }));
                    d.ValidateAndSave = () => { if (list.SelectedIndex < 0) throw new InvalidDataException("Выберите профиль."); };
                    if (await d.OpenAsync(this) != DialogResult.OK) return;
                    List<string> missing;
                    var profileChoice = (ModProfile)list.SelectedItem;
                    var changes = profileChoice.Changes(catalog, out missing);
                    string hint = "Включить " + changes.Count(m => !m.Active) + "   ·   Отключить " + changes.Count(m => m.Active) +
                        "\nОтсутствуют в папке или в корзине · " + missing.Count + "\n" + String.Join("\n", missing.Take(5)) +
                        "\nПрименить доступную часть профиля «" + profileChoice.Name + "»?";
                    if (await AppNotice.Present(this, hint, d.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        await ApplySet(changes, "Применение профиля", true);
                }
            }

            private async void Patch()
            {
                var log = settings.Log;
                using (var d = new Dialog("Проверка после патча", 700, 555, "К списку"))
                {
                    var version = d.Field("Версия из GameVersion.txt или вручную", log.Patch);
                    d.Note("Новый номер сбрасывает отметки. Уточните совместимость у авторов. После проверки выделите файлы в таблице и вернитесь сюда.", 53);
                    var selected = SelectionFiles().Where(m => m.Active).ToList();
                    var mark = d.Toggle("Подтверждаю совместимость выбранных файлов · " + selected.Count, false);
                    mark.Enabled = selected.Count != 0;
                    var list = new AppList { Height = 142 };
                    list.Items.AddRange(catalog.Files.Where(log.Pending).Select(m => m.Relative).ToArray());
                    d.Add(list);
                    d.ValidateAndSave = () =>
                    {
                        if (String.IsNullOrWhiteSpace(version.Text)) throw new InvalidDataException("Введите номер патча.");
                        var old = Storage.Json(log);
                        log.SetPatch(version.Text.Trim());
                        if (mark.Checked) foreach (var m in selected) log.Reviewed[m.Relative] = ModLog.Stamp(m);
                        try { SaveSettings(); }
                        catch (Exception ex)
                        {
                            settings.Logs[settings.LogKey] = Storage.Parse<ModLog>(old);
                            throw new InvalidDataException(ex.Message);
                        }
                    };
                    if (await d.OpenAsync(this) != DialogResult.OK) return;
                    query.Input.Clear();
                    filter.SelectedIndex = 9;
                    Fill();
                }
            }

            private async void ExceptionLog()
            {
                using (var picker = new FilePicker { Title = "Открыть LastException", Filter = "Отчёты игры|*.txt;*.log;*.xml",
                    InitialDirectory = Path.GetDirectoryName(settings.Root) })
                {
                    if (await picker.OpenAsync(this) != DialogResult.OK) return;
                    try
                    {
                        string file = picker.FileName;
                        var lines = await host.RunWithProgress("Разбор LastException", () =>
                        {
                            if (new FileInfo(file).Length > 8 * 1024 * 1024) throw new InvalidDataException("Отчёт больше 8 МБ.");
                            return ModTools.Analyze(File.ReadAllText(file), catalog).ToList();
                        }, this);
                        Report("LastException", "Исключения и совпадения с именами файлов и модулей. Упоминание не доказывает причину ошибки. Проверьте зависимости и используйте 50/50.", lines);
                    }
                    catch (Exception ex) { AppNotice.Show(this, ex.Message); }
                }
            }

            private async void Organize()
            {
                var files = SelectionFiles();
                if (InTrial || files.Any(m => m.Trashed || m.Testing)) return;
                using (var d = new Dialog("Распределение по папкам", 700, 560, "Перенести"))
                {
                    var mode = d.Choice("Создать папки в Mods", new[] { "По категории", "По автору" }, 0);
                    d.Note("Проверьте пути. Будут перенесены выбранные файлы и обложки. Моды с общей конфигурацией лучше оставить в исходной папке. Сначала сделайте копию Mods.", 64);
                    var list = new AppList { Height = 170 };
                    d.Add(list);
                    Action fill = () =>
                    {
                        list.Items.Clear();
                        list.Items.AddRange(files.Select(m => m.Relative + "   →   " + (mode.SelectedIndex == 0 ? m.Category : m.Author) + "\\" + m.Name).ToArray());
                    };
                    fill();
                    mode.SelectedIndexChanged += (s, e) => fill();
                    if (await d.OpenAsync(this) != DialogResult.OK) return;
                    var before = Storage.Json(settings);
                    try
                    {
                        CheckGame();
                        var plan = ModTools.Organize(catalog, files, mode.SelectedIndex == 1);
                        foreach (var folder in plan.Values.Select(Path.GetDirectoryName).Distinct()) Directory.CreateDirectory(folder);
                        ModMoves.Execute(plan, () =>
                        {
                            foreach (var m in files.Where(m => plan.ContainsKey(m.PathOnDisk)))
                            {
                                var target = ModFile.Identify(catalog.Root, plan[m.PathOnDisk]);
                                var key = settings.Id(m);
                                var info = settings.Get(m);
                                info.Category = m.Category;
                                info.Author = m.Author;
                                settings.Metadata.Remove(key);
                                settings.Metadata[settings.Id(target)] = info;
                                foreach (var p in settings.Profiles.Where(p => p.Root == catalog.Root))
                                    p.Enabled = p.Enabled.Select(x => x == m.Relative ? target.Relative : x).ToList();
                            }
                            SaveSettings();
                        });
                    }
                    catch (Exception ex)
                    {
                        settings = Storage.Parse<ModSettings>(before);
                        AppNotice.Show(this, ex.Message, d.Text);
                        return;
                    }
                    await Scan();
                }
            }
        }
    }
}
