using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private DateTime? dailyBackupDate;
        private string dailyBackupError;
        private const string BackupFilter = "Резервная копия Sims Legacy|*.simslegacy-backup";

        private void TryDailyBackup()
        {
            var now = DateTime.Now;
            if (dailyBackupDate == now.Date) return;
            try
            {
                backups.CreateDaily(now, library);
                dailyBackupDate = now.Date;
                if (dailyBackupError != null && tips.GetToolTip(status) == dailyBackupError) tips.SetToolTip(status, null);
                dailyBackupError = null;
            }
            catch (Exception ex)
            {
                dailyBackupError = "Не удалось создать ежедневную копию. " + ex.Message;
                tips.SetToolTip(status, dailyBackupError);
            }
        }

        private bool BackupBefore(string kind)
        {
            try
            {
                backups.Create(kind, library);
                return true;
            }
            catch (Exception ex)
            {
                AppNotice.Show(this, "Не удалось создать резервную копию. " + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private async void ShowBackups()
        {
            if (importing) return;
            using (var dialog = new Dialog("Резервные копии", 650, 527, "Закрыть", null))
            {
                dialog.Caption("Локальные копии всей библиотеки");
                var copies = new AppList { Height = 156, AccessibleName = "Резервные копии библиотеки" };
                dialog.Add(copies, 6);
                var message = Ui.Label("", 13, Theme.Muted);
                message.Height = 32;
                dialog.Add(message, 7);
                var local = new FlowLayoutPanel { Height = 41, WrapContents = false };
                var restore = Ui.Button("Восстановить выбранную", "undo", 216, 35, async () =>
                {
                    var copy = copies.SelectedItem as LibraryBackups.Copy;
                    if (copy != null && await RestoreLibrary(dialog, copy.Path, copy.ToString())) dialog.Finish(DialogResult.OK);
                });
                Action refresh = () =>
                {
                    copies.Items.Clear();
                    try
                    {
                        copies.Items.AddRange(backups.List());
                        if (copies.Items.Count > 0) copies.SelectedIndex = 0;
                        message.Text = copies.Items.Count == 0 ? dailyBackupError ?? "Резервных копий пока нет." :
                            dailyBackupError ?? "Хранятся 7 ежедневных и 10 копий перед операциями. Ручные сохраняются без срока.";
                    }
                    catch (Exception ex) { message.Text = "Не удалось открыть список копий. " + ex.Message; }
                    restore.Enabled = copies.SelectedIndex >= 0;
                };
                copies.SelectedIndexChanged += (s, e) => restore.Enabled = copies.SelectedIndex >= 0;
                local.Controls.Add(Ui.Button("Создать копию", "plus", 152, 35, () =>
                {
                    try
                    {
                        backups.Create("manual", library);
                        status.Text = "Резервная копия создана";
                        refresh();
                    }
                    catch (Exception ex) { AppNotice.Show(dialog, "Не удалось создать резервную копию. " + ex.Message); }
                }, true));
                local.Controls.Add(restore);
                dialog.Add(local, 5);
                var files = new FlowLayoutPanel { Height = 41, WrapContents = false };
                files.Controls.Add(Ui.Button("Сохранить копию в файл…", "export", 215, 35, () => ExportLibraryBackup(dialog)));
                files.Controls.Add(Ui.Button("Восстановить из файла…", "folder", 212, 35, async () =>
                {
                    using (var picker = new FilePicker() { Title = "Выбрать резервную копию", Filter = BackupFilter + "|Библиотека JSON|*.json;*.pre-1.10" })
                        if (await picker.OpenAsync(dialog) == DialogResult.OK && await RestoreLibrary(dialog, picker.FileName, Path.GetFileName(picker.FileName)))
                            dialog.Finish(DialogResult.OK);
                }));
                dialog.Add(files, 5);
                dialog.Add(Ui.Button("Удалённые карточки…", "people", 200, 35, () => ShowDeletedCards(dialog)));
                dialog.Add(Ui.Button("Сохранения игры…", "gem", 200, 35, async () => await GameCopies(dialog, null)));
                refresh();
                await dialog.OpenAsync(this);
            }
        }

        private async void ExportLibraryBackup(Control owner)
        {
            using (var picker = new FilePicker(true) { Title = "Сохранить копию библиотеки", Filter = BackupFilter,
                DefaultExt = LibraryBackups.Extension.TrimStart('.'), AddExtension = true,
                FileName = "SimsLegacyStudio-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") })
            {
                if (await picker.OpenAsync(owner) != DialogResult.OK) return;
                try
                {
                    if (String.Equals(Path.GetFullPath(picker.FileName), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Выберите имя, отличное от файла открытой библиотеки.");
                    LibraryStore.Export(picker.FileName, library);
                    status.Text = "Файл резервной копии сохранён";
                }
                catch (Exception ex) { AppNotice.Show(owner, "Не удалось сохранить резервную копию. " + ex.Message); }
            }
        }

        private async Task<bool> RestoreLibrary(Control owner, string file, string label)
        {
            if (importing) return false;
            Library restored;
            try
            {
                restored = LibraryStore.Load(file, false);
                if (restored.Trees.Count == 0) throw new InvalidDataException("В копии нет ни одной династии.");
                if (await AppNotice.Present(owner, "Восстановить всю библиотеку из выбранной копии? Текущая библиотека будет сохранена отдельно.\n\n" + label,
                    "Восстановление библиотеки", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;
                backups.Create("restore", library);
                LibraryStore.Save(path, restored);
            }
            catch (Exception ex)
            {
                AppNotice.Show(owner, "Не удалось восстановить библиотеку. " + ex.Message);
                return false;
            }

            library = restored;
            tree = library.Trees.FirstOrDefault(item => item.Id == library.Active) ?? library.Trees[0];
            dirty = false;
            undoStack.Clear(); redoStack.Clear(); selected = null; chronicleSelection = null;
            autoImportWarning = false; lastSaveStamp = null;
            ApplyLibraryTheme();
            RefreshTree(true);
            TryDailyBackup();
            UpdateAutoImportTimer();
            status.Text = "Библиотека восстановлена";
            return true;
        }

        private async void ShowDeletedCards(Control owner)
        {
            using (var dialog = new Dialog("Удалённые карточки", 650, 462, "Закрыть", null))
            {
                dialog.Note("Выберите карточку сима или питомца. Связи с доступными карточками вернутся вместе с ней.", 38);
                var list = new AppList { Height = 174, AccessibleName = "Удалённые карточки симов и питомцев" };
                dialog.Add(list, 8);
                var message = Ui.Label("", 13, Theme.Muted);
                message.Height = 28;
                dialog.Add(message, 4);
                Action refresh = null;
                var restore = Ui.Button("Восстановить карточку", "undo", 204, 35, () =>
                {
                    if (list.SelectedIndex < 0) return;
                    var item = (TrashItem)list.SelectedItem;
                    if (CardTrash.HasLiveCopy(item.Tree, item.Deleted))
                    {
                        AppNotice.Show(dialog, "Этот персонаж уже есть в династии. Если нужна прежняя карточка, сначала переместите текущую в удалённые.");
                        return;
                    }
                    int restoredLinks = 0;
                    if (item.Tree == tree)
                        Change(() => restoredLinks = CardTrash.Restore(item.Tree, item.Deleted), true, "Карточка восстановлена");
                    else
                    {
                        restoredLinks = CardTrash.Restore(item.Tree, item.Deleted);
                        item.Tree.Revision = null;
                        dirty = true;
                        if (Save()) status.Text = "Карточка восстановлена";
                        RefreshTree(false);
                    }
                    refresh();
                    message.Text = dirty ? "Карточка возвращена. Изменения пока не удалось сохранить на диске." :
                        "Карточка восстановлена. Связей восстановлено: " + restoredLinks + ".";
                }, true);
                list.SelectedIndexChanged += (s, e) => restore.Enabled = list.SelectedIndex >= 0;
                dialog.Add(restore);
                refresh = () =>
                {
                    list.Items.Clear();
                    var items = library.Trees.SelectMany(item => item.DeletedCards.Select(deleted => new TrashItem(item, deleted)))
                        .OrderByDescending(item => item.Deleted.DeletedAtUtc).ToArray();
                    list.Items.AddRange(items);
                    if (items.Length > 0) list.SelectedIndex = 0;
                    message.Text = items.Length == 0 ? "Удалённых карточек нет." : "";
                    restore.Enabled = list.SelectedIndex >= 0;
                };
                refresh();
                await dialog.OpenAsync(owner);
            }
        }

        private sealed class TrashItem
        {
            internal readonly Dynasty Tree;
            internal readonly DeletedCard Deleted;

            internal TrashItem(Dynasty tree, DeletedCard deleted) { Tree = tree; Deleted = deleted; }

            public override string ToString()
            {
                return Deleted.Card.Name + "  ·  " + Tree.Title + "  ·  " + Deleted.DeletedAtUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
            }
        }
    }
}
