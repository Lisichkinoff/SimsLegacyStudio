using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed class GameBackup
    {
        public string Root, Slot, Created;
        public Dictionary<string, string> Files = new Dictionary<string, string>();
        internal string Folder;
        private static readonly Regex SlotName = new Regex(@"\ASlot_[a-f0-9]{8}\.save\z", RegexOptions.IgnoreCase);

        public override string ToString()
        {
            return Created + "   ·   " + (Slot ?? "Mods") + "   ·   файлов " + Files.Count;
        }

        private static IEnumerable<string> Walk(string root)
        {
            foreach (var item in Directory.EnumerateFileSystemEntries(root))
            {
                var attributes = File.GetAttributes(item);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Ссылка в папке. " + item);
                if ((attributes & FileAttributes.Directory) == 0) yield return item;
                else foreach (string child in Walk(item)) yield return child;
            }
        }

        private static string Digest(string file)
        {
            using (var stream = File.OpenRead(file))
            using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(stream));
        }

        private static string Child(string root, string name)
        {
            if (String.IsNullOrEmpty(name) || Path.IsPathRooted(name) || name.Contains('/') ||
                name.Split('\\').Any(s => s.Length == 0 || s.EndsWith(".") || s.EndsWith(" ") || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                throw new InvalidDataException("Недопустимый путь в копии.");
            string file = Path.Combine(root, name);
            ModTools.CheckPath(root, file);
            return file;
        }

        internal static int CopySlots(string vault, string root)
        {
            var slots = Directory.EnumerateFiles(root).Select(Path.GetFileName).Where(n => SlotName.IsMatch(n)).ToArray();
            if (slots.Length == 0) throw new InvalidDataException("В папке нет файлов Slot_XXXXXXXX.save.");
            foreach (string slot in slots) Create(vault, root, slot);
            return slots.Length;
        }

        internal static GameBackup Create(string vault, string root, string slot)
        {
            root = Path.GetFullPath(root).TrimEnd('\\');
            if (root.Length < 4 || (slot != null && !SlotName.IsMatch(slot)) ||
                (Path.GetFullPath(vault) + "\\").StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Проверьте папку игры или имя слота.");
            ModTools.CheckPath(root, root);
            string folder = Path.Combine(vault, Guid.NewGuid().ToString("N"));
            string data = Path.Combine(folder, "data");
            ModTools.CheckPath(vault, data);
            Directory.CreateDirectory(data);
            var copy = new GameBackup { Root = root, Slot = slot, Folder = folder, Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
            var files = slot == null ? Walk(root) : new[] { Child(root, slot) };
            foreach (string file in files)
            {
                string name = file.Substring(root.Length + 1);
                string target = Child(data, name);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target);
                string hash = Digest(target);
                if (hash != Digest(file)) throw new IOException("Во время копирования файл изменился. " + name);
                copy.Files.Add(name, hash);
            }
            if (copy.Files.Count == 0) throw new InvalidDataException("В папке нет файлов.");
            Storage.Write(Path.Combine(folder, "index.json"), Storage.Json(copy));
            return copy;
        }

        internal static IEnumerable<GameBackup> List(string vault, string root, bool mods)
        {
            if (!Directory.Exists(vault)) yield break;
            foreach (var folder in Directory.EnumerateDirectories(vault))
            {
                var index = Path.Combine(folder, "index.json");
                if (!File.Exists(index)) continue;
                var copy = Storage.Parse<GameBackup>(File.ReadAllText(index));
                if (copy == null || copy.Files == null || copy.Files.Count == 0 || (copy.Slot == null) != mods ||
                    (mods && !String.Equals(copy.Root, Path.GetFullPath(root).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) continue;
                copy.Folder = folder;
                yield return copy;
            }
        }

        internal void Restore(string vault, string destination)
        {
            string root = Path.GetFullPath(destination).TrimEnd('\\');
            if ((Path.GetFullPath(vault) + "\\").StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) ||
                root.Length < 4 || (Slot != null && (!SlotName.IsMatch(Slot) || Files.Count != 1 || !Files.ContainsKey(Slot))) ||
                (Slot == null && !String.Equals(root, Root, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Проверьте назначение копии.");
            string data = Path.Combine(Folder, "data");
            ModTools.CheckPath(vault, data);
            ModTools.CheckPath(root, root);
            foreach (var pair in Files)
                if (Digest(Child(data, pair.Key)) != pair.Value) throw new InvalidDataException("Повреждён файл " + pair.Key);
            if (Slot != null)
            {
                Directory.CreateDirectory(root);
                string target = Child(root, Slot);
                if (File.Exists(target)) Create(vault, root, Slot);
                Publication.Write(target, stream =>
                {
                    using (var input = File.OpenRead(Child(data, Slot))) input.CopyTo(stream);
                });
                return;
            }

            // Keep a verified copy of the current set, then stage the replacement beside Mods.
            if (Directory.Exists(root) && Walk(root).Any()) Create(vault, root, null);
            string token = Guid.NewGuid().ToString("N");
            string staging = root + ".new-" + token, previous = root + ".old-" + token;
            Directory.CreateDirectory(staging);
            foreach (var pair in Files)
            {
                var target = Child(staging, pair.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(Child(data, pair.Key), target);
                if (Digest(target) != pair.Value) throw new IOException("Ошибка проверки " + pair.Key);
            }
            bool exists = Directory.Exists(root);
            if (exists) Directory.Move(root, previous);
            try { Directory.Move(staging, root); }
            catch
            {
                if (exists) Directory.Move(previous, root);
                throw;
            }
            // Retain the original folder as an extra fallback, including any empty directories.
        }
    }

    internal sealed partial class MainWindow
    {
        private async Task<bool> GameCopies(Control owner, string mods)
        {
            bool isMods = mods != null;
            string vault = Path.Combine(Path.GetDirectoryName(path), "game-backups");
            string saves = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Electronic Arts", "The Sims 4", "saves");
            using (var dialog = new Dialog(isMods ? "Резервные копии Mods" : "Сохранения игры", 730, 595, "Закрыть", null))
            {
                dialog.Note(isMods ? "В копию войдут все файлы выбранной папки, включая настройки и отключённые моды. Закройте игру.\n" + mods :
                    "Выберите файл Slot_XXXXXXXX.save. Восстановление заменяет только выбранный слот в указанной папке. Текущий файл будет скопирован.", 68);
                var list = new AppList { Height = 162 };
                dialog.Add(list);
                var label = Ui.Label("", 13, Theme.Muted);
                label.Height = 45;
                dialog.Add(label);
                list.SelectedIndexChanged += (s, e) => { if (list.SelectedIndex >= 0) label.Text = ((GameBackup)list.SelectedItem).Root; };
                Action refresh = () =>
                {
                    list.Items.Clear();
                    try
                    {
                        list.Items.AddRange(GameBackup.List(vault, mods, isMods).OrderByDescending(c => c.Created).ToArray());
                        if (list.Items.Count > 0) list.SelectedIndex = 0;
                        else label.Text = "Копий пока нет.";
                    }
                    catch (Exception ex) { label.Text = ex.Message; }
                };
                refresh();
                dialog.Add(Ui.Button(isMods ? "Создать копию Mods" : "Скопировать слот…", "plus", 235, 36, async () =>
                {
                    string slot = isMods ? null : await SelectGameSave(true);
                    if (!isMods && slot == null) return;
                    try
                    {
                        ModsPage.CheckGame();
                        await RunWithProgress("Создание и проверка копии", () => GameBackup.Create(vault,
                            isMods ? mods : Path.GetDirectoryName(slot), isMods ? null : Path.GetFileName(slot)), dialog);
                        refresh();
                    }
                    catch (Exception ex) { AppNotice.Show(dialog, ex.Message); }
                }, true));
                if (!isMods)
                    dialog.Add(Ui.Button("Скопировать все слоты из папки…", "folder", 290, 36, async () =>
                    {
                        using (var picker = new FilePicker { Title = "Папка сохранений", FoldersOnly = true, InitialDirectory = saves })
                        {
                            if (await picker.OpenAsync(dialog) != DialogResult.OK) return;
                            try
                            {
                                ModsPage.CheckGame();
                                string folder = picker.FileName;
                                int total = await RunWithProgress("Копирование слотов", () => GameBackup.CopySlots(vault, folder), dialog);
                                refresh();
                                label.Text = "Скопировано слотов · " + total;
                            }
                            catch (Exception ex) { refresh(); AppNotice.Show(dialog, ex.Message); }
                        }
                    }));
                bool restored = false;
                dialog.Add(Ui.Button("Восстановить выбранную копию", "restore", 280, 36, async () =>
                {
                    var copy = list.SelectedItem as GameBackup;
                    if (copy == null) return;
                    string target = mods;
                    if (!isMods)
                    {
                        using (var picker = new FilePicker { Title = "Папка сохранений", FoldersOnly = true,
                            InitialDirectory = Directory.Exists(copy.Root) ? copy.Root : saves })
                        {
                            if (await picker.OpenAsync(dialog) != DialogResult.OK) return;
                            target = picker.FileName;
                        }
                    }
                    string prompt = isMods ? "Заменить всю папку? Текущий набор будет скопирован, а прежняя папка останется рядом с суффиксом .old-…\n" + target :
                        "Восстановить слот? Текущий файл будет скопирован.\n" + Path.Combine(target, copy.Slot);
                    if (await AppNotice.Present(dialog, prompt + "\n\n" + copy, dialog.Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    try
                    {
                        ModsPage.CheckGame();
                        await RunWithProgress("Проверка и восстановление", () => { copy.Restore(vault, target); return true; }, dialog);
                        restored = true;
                        dialog.Finish(DialogResult.OK);
                        status.Text = "Копия восстановлена";
                    }
                    catch (Exception ex) { AppNotice.Show(dialog, ex.Message); }
                }));
                await dialog.OpenAsync(owner);
                return restored;
            }
        }
    }
}
