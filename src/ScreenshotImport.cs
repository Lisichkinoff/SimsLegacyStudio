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
        private readonly Timer screenshotTimer = new Timer { Interval = 5000 };
        private bool checkingScreenshots;

        private bool SaveGallery(Dynasty target, List<StudioPhoto> gallery, string message)
        {
            var previous = target.Gallery;
            bool wasDirty = dirty;
            string snapshot = null;
            try
            {
                if (target == tree) snapshot = Storage.Json(target);
                target.Gallery = gallery;
                dirty = true;
                if (!Save()) throw new IOException(tips.GetToolTip(status));
            }
            catch (Exception ex)
            {
                target.Gallery = previous;
                dirty = wasDirty;
                status.Text = "Снимки не сохранены. Проверьте размер библиотеки и свободное место.";
                AppNotice.Show(this, status.Text + "\n" + ex.Message);
                return false;
            }
            if (target == tree)
            {
                Remember(undoStack, snapshot);
                redoStack.Clear();
                RefreshTree(false);
            }
            status.Text = message;
            return true;
        }

        private async Task<bool> StudioWork(string heading, Action work, Control owner = null)
        {
            try { return await RunWithProgress(heading, () => { work(); return true; }, owner); }
            catch (Exception ex)
            {
                AppNotice.Show(owner ?? this, "Не удалось завершить операцию. " + ex.Message);
                return false;
            }
        }

        private async Task<string> PickFolder(Control owner, string current)
        {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string standard = Path.Combine(documents, "Electronic Arts", "The Sims 4", "Screenshots");
            using (var picker = new FilePicker { Title = "Папка со скриншотами", FoldersOnly = true,
                InitialDirectory = Directory.Exists(current) ? current : Directory.Exists(standard) ? standard : documents })
                return await picker.OpenAsync(owner) == DialogResult.OK ? picker.FileName : null;
        }

        private async void FindDuplicates(PhotoCatalog catalog)
        {
            var results = catalog.Sources.Values.Where(names => names.Count > 1).Select(names => String.Join("  =  ", names)).ToList();
            using (var dialog = new Dialog("Одинаковые снимки", 665, 525, "Закрыть", null))
            {
                dialog.Note("В списке показаны совпадения в текущей династии. Можно отдельно сравнить файлы в папке по содержимому. Оригиналы останутся на месте.", 63);
                var list = new TextBox { Multiline = true, ReadOnly = true, Height = 222, ScrollBars = ScrollBars.Vertical,
                    BackColor = Theme.White, ForeColor = Theme.Ink, Font = Theme.Font(14), BorderStyle = BorderStyle.None };
                var note = Ui.Label("", 13, Theme.Muted);
                note.Height = 30;
                Action display = () =>
                {
                    list.Text = String.Join(Environment.NewLine + Environment.NewLine, results);
                    note.Text = results.Count == 0 ? "Совпадений нет" : "Совпадений найдено " + results.Count;
                };
                var scan = Ui.Button("Проверить папку…", "folder", 200, 36, async () =>
                {
                    var folder = await PickFolder(dialog, library.Screenshots == null ? null : library.Screenshots.Folder);
                    if (folder == null) return;
                    List<string> files = null;
                    if (await StudioWork("Сравниваем файлы…", () => files = ScreenshotWatch.Duplicates(folder).ToList(), dialog))
                    {
                        results = files;
                        display();
                        note.Text += "  ·  " + folder;
                    }
                });
                dialog.Add(scan);
                dialog.Add(note);
                dialog.Add(list);
                display();
                await dialog.OpenAsync(this);
            }
        }

        private async void ImportShots()
        {
            string[] paths;
            using (var picker = Ui.ImagePicker())
            {
                picker.Multiselect = true;
                if (await picker.OpenAsync(this) != DialogResult.OK) return;
                paths = picker.FileNames;
            }
            Dynasty target;
            int? number = null;
            using (var dialog = new Dialog("Добавить фотографии", 540, 360, "Добавить"))
            {
                var choice = dialog.Choice("Династия", library.Trees.Select(t => t.Title).ToArray(), library.Trees.IndexOf(tree));
                var generation = dialog.Field("Поколение, если известно", generationFilter > 0 ? generationFilter.ToString() : "");
                dialog.Note("Выбрано файлов " + paths.Length + ". Одинаковые снимки будут пропущены. Исходные файлы останутся в папке.", 46);
                dialog.ValidateAndSave = () => number = ReadGeneration(generation.Text);
                if (await dialog.OpenAsync(this) != DialogResult.OK) return;
                target = library.Trees[choice.SelectedIndex];
            }
            var newPhotos = new List<StudioPhoto>();
            var errors = new List<string>();
            int skipped = 0;
            if (!await StudioWork("Добавляем фотографии…", () =>
            {
                var known = new HashSet<string>(new PhotoCatalog(target).Items.Select(p => p.Data));
                long size = 0;
                foreach (var file in paths)
                {
                    StudioPhoto photo;
                    try { photo = StudioPhoto.Import(file, number); }
                    catch (Exception ex) { errors.Add(Path.GetFileName(file) + " · " + ex.Message); continue; }
                    if (!known.Add(photo.Data)) { skipped++; continue; }
                    size += photo.Data.Length;
                    if (size > Storage.Limit) throw new InvalidDataException("Снимки превышают лимит библиотеки 120 МБ. Выберите меньше файлов.");
                    newPhotos.Add(photo);
                }
            })) return;
            string message = target.Title + " · добавлено " + newPhotos.Count + " · дублей " + skipped;
            if (newPhotos.Count > 0)
            {
                if (target == tree) ResetStudio();
                if (!SaveGallery(target, newPhotos.Concat(target.Gallery).ToList(), message)) return;
            }
            else status.Text = message;
            if (errors.Count != 0) AppNotice.Show(this, message + "\nНе удалось прочитать " + errors.Count + " файлов.\n" + String.Join("\n", errors.Take(4)));
        }

        private async void ConfigureShots()
        {
            var current = library.Screenshots;
            int targetIndex = current == null ? -1 : library.Trees.FindIndex(t => t.Id == current.TreeId);
            var settings = new ScreenshotWatch();
            using (var dialog = new Dialog("Автоимпорт скриншотов", 605, 540))
            {
                var enabled = dialog.Toggle("Добавлять новые снимки из папки", targetIndex >= 0);
                string folder = current == null ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "Electronic Arts", "The Sims 4", "Screenshots") : current.Folder;
                var field = dialog.Field("Папка со скриншотами", folder);
                field.MaxLength = 1024;
                dialog.Add(Ui.Button("Выбрать папку…", "folder", 180, 34, async () =>
                {
                    var selectedFolder = await PickFolder(dialog, field.Text);
                    if (selectedFolder != null) { field.Text = selectedFolder; enabled.Checked = true; }
                }));
                var target = dialog.Choice("Всегда добавлять в династию", library.Trees.Select(t => t.Title).ToArray(),
                    targetIndex >= 0 ? targetIndex : library.Trees.IndexOf(tree));
                var generation = dialog.Field("Поколение, если известно", current == null ? "" : current.Generation.ToString());
                dialog.Note("Проверка каждые 5 секунд, пока приложение открыто. При первом включении файлы, уже лежащие в папке, пропускаются. Для них используйте «Добавить фото».", 70);
                dialog.ValidateAndSave = () =>
                {
                    if (!enabled.Checked) { settings = null; return; }
                    settings.Folder = field.Text.Trim();
                    if (!Directory.Exists(settings.Folder) || !Path.IsPathRooted(settings.Folder))
                        throw new InvalidDataException("Выберите доступную папку со снимками.");
                    settings.TreeId = library.Trees[target.SelectedIndex].Id;
                    settings.Generation = ReadGeneration(generation.Text);
                    try
                    {
                        settings.Seen = current != null && current.Seen != null && String.Equals(current.Folder, settings.Folder, StringComparison.OrdinalIgnoreCase)
                            ? current.Seen : ScreenshotWatch.Files(settings.Folder).Select(ScreenshotWatch.Stamp).ToList();
                    }
                    catch (Exception ex) { throw new InvalidDataException("Не удалось прочитать папку. " + ex.Message); }
                };
                if (await dialog.OpenAsync(this) != DialogResult.OK) return;
            }
            library.Screenshots = settings;
            dirty = true;
            if (Save())
            {
                screenshotTimer.Start();
                status.Text = settings == null ? "Автоимпорт скриншотов выключен" : "Папка подключена";
            }
            else
            {
                library.Screenshots = current;
                AppNotice.Show(this, "Настройки не сохранены. " + tips.GetToolTip(status));
            }
            RefreshTree(false);
        }

        private async void CheckScreenshots()
        {
            var watch = library.Screenshots;
            if (watch == null || checkingScreenshots || !CanApplyAutoImport() || dirty) return;
            var target = library.Trees.FirstOrDefault(t => t.Id == watch.TreeId);
            if (target == null || watch.Seen == null) return;
            checkingScreenshots = true;
            try
            {
                var batch = new List<StudioPhoto>();
                var failed = new List<string>();
                var processed = new List<string>();
                var seen = new HashSet<string>(watch.Seen);
                await Task.Run(() =>
                {
                    foreach (var file in ScreenshotWatch.Files(watch.Folder))
                    {
                        var stamp = ScreenshotWatch.Stamp(file);
                        if (seen.Contains(stamp) || file.LastWriteTimeUtc > DateTime.UtcNow.AddSeconds(-2)) continue;
                        try
                        {
                            var photo = StudioPhoto.Import(file.FullName, watch.Generation);
                            file.Refresh();
                            if (!file.Exists || stamp != ScreenshotWatch.Stamp(file)) continue;
                            batch.Add(photo);
                        }
                        catch (IOException) { continue; }
                        catch (Exception) { failed.Add(file.Name); }
                        processed.Add(stamp);
                        if (processed.Count == 6) break;
                    }
                });
                if (processed.Count == 0 || !CanApplyAutoImport() || dirty || watch != library.Screenshots || !library.Trees.Contains(target)) return;
                var known = new HashSet<string>(new PhotoCatalog(target).Items.Select(p => p.Data));
                var added = batch.Where(p => known.Add(p.Data)).ToList();
                string message = target.Title + " · новых снимков " + added.Count + " · дублей " + (batch.Count - added.Count);
                if (failed.Count > 0) message += " · ошибка чтения " + failed[0];
                var oldSeen = watch.Seen;
                watch.Seen = oldSeen.Concat(processed).ToList();
                bool saved = added.Count > 0 ? SaveGallery(target, added.Concat(target.Gallery).ToList(), message) : Save();
                if (saved) status.Text = message;
                else
                {
                    watch.Seen = oldSeen;
                    screenshotTimer.Stop();
                    status.Text = "Ошибка сохранения. Чтобы повторить, откройте настройки автоимпорта.";
                    if (page == "studio") RefreshTree(false);
                }
            }
            catch (Exception ex)
            {
                if (watch != library.Screenshots || IsDisposed) return;
                status.Text = "Папка скриншотов недоступна";
                tips.SetToolTip(status, ex.Message);
            }
            finally { checkingScreenshots = false; }
        }
    }
}
