using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace SimsLegacy
{
    internal sealed class Bookmark
    {
        public string Title, Url, Source;
        public override string ToString() { return Source + "   ·   " + Title; }
    }

    internal sealed class ModProfile
    {
        public string Name, Root, Slot;
        public List<string> Enabled;
        public override string ToString()
        {
            return Name + "   ·   " + Enabled.Count + " вкл." + (String.IsNullOrEmpty(Slot) ? "" : "   ·   " + Path.GetFileName(Slot));
        }

        internal static ModProfile Capture(ModCatalog catalog, string name, string slot)
        {
            return new ModProfile { Name = name, Root = catalog.Root, Slot = slot,
                Enabled = catalog.Files.Where(m => m.Active).Select(m => m.Relative).ToList() };
        }

        internal List<ModFile> Changes(ModCatalog catalog, out List<string> missing)
        {
            if (!String.Equals(Root, catalog.Root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Профиль создан для другой папки.");
            var files = catalog.Files.Where(m => !m.Trashed).ToList();
            var active = new HashSet<string>(Enabled, StringComparer.OrdinalIgnoreCase);
            missing = active.Except(files.Select(m => m.Relative), StringComparer.OrdinalIgnoreCase).ToList();
            return files.Where(m => active.Contains(m.Relative) != m.Active).ToList();
        }
    }

    internal sealed class ModLog
    {
        public string Scanned, Patch;
        public int Installed, Conflicts, Updates, Errors;
        public Dictionary<string, string> Known = new Dictionary<string, string>();
        public Dictionary<string, string> Reviewed = new Dictionary<string, string>();
        public List<string> History = new List<string>();

        internal static string Stamp(ModFile m) { return m.Length + "/" + m.Modified; }
        internal bool Pending(ModFile m)
        {
            string stamp;
            return m.Active && (!Reviewed.TryGetValue(m.Relative, out stamp) || stamp != Stamp(m));
        }

        internal void SetPatch(string version)
        {
            if (version == Patch) return;
            Patch = version;
            Reviewed.Clear();
        }

        internal void Summarize(ModCatalog catalog, ModSettings settings)
        {
            Installed = catalog.Files.Count(m => !m.Trashed);
            Conflicts = catalog.Files.Count(m => m.Active && m.Conflicts.Count > 0);
            Updates = catalog.Files.Where(m => !m.Trashed).Select(settings.Get)
                .Where(i => i.Update.StartsWith("Доступна ")).Select(i => i.Source).Distinct().Count();
            Errors = catalog.Errors.Count + catalog.Files.Count(m => m.Warning != null);
        }

        internal void Observe(ModCatalog catalog, ModSettings settings)
        {
            var version = Path.Combine(catalog.Root, "..", "GameVersion.txt");
            try
            {
                if (File.Exists(version) && new FileInfo(version).Length < 4096)
                {
                    var match = Regex.Match(File.ReadAllText(version).Replace("\0", ""), @"\d+\.\d+\.\d+\.\d+");
                    if (match.Success) SetPatch(match.Value);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Summarize(catalog, settings);
            bool initial = Scanned == null;
            Scanned = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
            var seen = new Dictionary<string, string>();
            var changes = new List<string>();
            foreach (var m in catalog.Files.Where(m => !m.Trashed).OrderByDescending(m => m.Modified))
            {
                string old;
                bool known = Known.TryGetValue(m.Relative, out old);
                seen[m.Relative] = Stamp(m);
                if (old == Stamp(m)) continue;
                string when = initial ? new DateTime(m.Modified, DateTimeKind.Utc).ToLocalTime().ToString("dd.MM.yyyy HH:mm") : Scanned;
                changes.Add(when + (initial ? "   ·   Был в папке   ·   " : known ? "   ·   Изменён   ·   " : "   ·   Добавлен   ·   ") + m.Relative);
            }
            if (catalog.Errors.Count == 0) Known = seen;
            else foreach (var pair in seen) Known[pair.Key] = pair.Value;
            History = changes.Concat(History).Take(2000).ToList();
        }
    }

    internal static class ModTools
    {
        internal static IEnumerable<string> Dependencies(ModCatalog catalog, ModSettings settings)
        {
            var active = new HashSet<string>(catalog.Files.Where(m => m.Active && m.Warning == null).Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var mod in catalog.Files.Where(m => m.Active))
            {
                var files = (settings.Get(mod).Requires ?? "").Split(';').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                if (Regex.IsMatch(mod.Name, @"^mc_(woohoo|cas|cheats|clubs|dresser|gedcom|occult|population|pregnancy|tuner|career|cleaner|control)\.ts4script$", RegexOptions.IgnoreCase))
                    files.Add("mc_cmd_center.ts4script");
                foreach (string file in files.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (active.Contains(file)) continue;
                    var match = catalog.Files.FirstOrDefault(m => String.Equals(m.Name, file, StringComparison.OrdinalIgnoreCase));
                    yield return mod.Relative + "   →   " + file + "  (" + (match == null ? "не найден" : match.Active ? "ошибка чтения" : match.State) + ")";
                }
            }
        }

        internal static IEnumerable<string> Analyze(string text, ModCatalog catalog)
        {
            text = WebUtility.HtmlDecode(text).Replace('\\', '/').ToLowerInvariant();
            foreach (var match in Regex.Matches(text, @"\b[a-z_]+(?:error|exception)\b[^\r\n<]{0,180}")
                .Cast<Match>().Select(m => m.Value).Distinct().Take(8)) yield return match;
            var tokens = new HashSet<string>(Regex.Matches(text, @"[\w./-]+").Cast<Match>()
                .SelectMany(m => new[] { m.Value, m.Value.Replace(".", "/") }));
            var paths = new HashSet<string>();
            foreach (var value in tokens)
            {
                string part = Regex.Replace(value, @"\.pyc?$", "");
                paths.Add(part);
                for (int i = part.IndexOf('/'), n = 0; i >= 0 && n < 32; i = part.IndexOf('/', i + 1), n++)
                    paths.Add(part.Substring(i + 1));
            }
            foreach (var mod in catalog.Files.Where(m => m.Active))
            {
                var module = mod.Modules.FirstOrDefault(p => paths.Contains(p));
                if (module != null || text.Contains(mod.Name.ToLowerInvariant()))
                    yield return "Упоминание   ·   " + mod.Relative + (module == null ? "" : "   ·   " + module);
            }
        }

        // FileSerialization.SimData.outfits → OutfitList.outfits → OutfitData.parts → IdList.ids.
        internal static HashSet<ulong> Parts(SaveFields sim)
        {
            return new HashSet<ulong>(sim.Messages(21).SelectMany(l => l.Messages(1))
                .SelectMany(o => o.Messages(5)).SelectMany(parts => parts.Ids(1, true)).Where(id => id != 0));
        }

        internal static HashSet<ulong> ReadParts(string slot, ulong gameId)
        {
            foreach (var buffer in SavePackage.ReadGameData(slot, FileShare.Read))
                foreach (var sim in new SaveFields(buffer).Messages(6))
                    if (sim.Number(1) == gameId) return Parts(sim);
            throw new InvalidDataException("Сим с этим игровым ID не найден. Проверьте слот.");
        }

        internal static Dictionary<ModFile, string> Matches(ModCatalog catalog, HashSet<ulong> parts)
        {
            var matched = catalog.Files.Where(m => !m.Trashed).SelectMany(m =>
                m.Parts.Where(parts.Contains).Select(id => new { Mod = m, Id = id })).ToList();
            var owners = matched.ToLookup(pair => pair.Id);
            return matched.GroupBy(pair => pair.Mod).ToDictionary(g => g.Key, g =>
                String.Join(", ", g.Select(pair => pair.Id.ToString("X16") + (owners[pair.Id].Count() > 1 ? " (?)" : ""))));
        }

        internal static Dictionary<string, string> Organize(ModCatalog catalog, IEnumerable<ModFile> files, bool byAuthor)
        {
            var plan = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var planned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in files)
            {
                string name = (byAuthor ? mod.Author : mod.Category).Trim().TrimEnd('.');
                if (String.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    Regex.IsMatch(name, @"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase))
                    throw new InvalidDataException("Исправьте автора или категорию в карточке. " + mod.Name);
                string folder = Path.Combine(catalog.Root, name);
                string baseFile = Path.Combine(folder, mod.Name);
                if (!String.Equals(folder, Path.GetDirectoryName(mod.PathOnDisk), StringComparison.OrdinalIgnoreCase) &&
                    new[] { "", ModFile.Off, ModFile.Test, ModFile.Bin, ModFile.Off + ModFile.Bin }
                        .Any(suffix => File.Exists(baseFile + suffix)))
                    throw new IOException("В папке уже есть файл с таким именем. " + baseFile);
                if (!planned.Add(baseFile)) throw new IOException("Два файла получат одинаковое имя. " + baseFile);
                CheckPath(catalog.Root, folder);
                foreach (var source in new[] { mod.PathOnDisk, mod.Cover }.Where(p => p != null))
                {
                    CheckPath(catalog.Root, source);
                    if (source == mod.PathOnDisk && (new FileInfo(source).Length != mod.Length ||
                        File.GetLastWriteTimeUtc(source).Ticks != mod.Modified)) throw new IOException("Сначала обновите список.");
                    string target = Path.Combine(folder, Path.GetFileName(source));
                    if (String.Equals(source, target, StringComparison.OrdinalIgnoreCase)) continue;
                    if (File.Exists(target) || Directory.Exists(target) || !targets.Add(target) || plan.ContainsKey(source))
                        throw new IOException("Имя занято или обложка общая. " + target);
                    plan.Add(source, target);
                }
            }
            return plan;
        }

        internal static void CheckPath(string root, string path)
        {
            string stop = Path.GetFullPath(root).TrimEnd('\\');
            for (string next = Path.GetFullPath(path); next != null; next = Path.GetDirectoryName(next))
            {
                if ((File.Exists(next) || Directory.Exists(next)) && (File.GetAttributes(next) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Путь содержит ссылку. " + next);
                if (String.Equals(next, stop, StringComparison.OrdinalIgnoreCase)) return;
            }
            throw new IOException("Путь вне выбранной папки.");
        }
    }
}
