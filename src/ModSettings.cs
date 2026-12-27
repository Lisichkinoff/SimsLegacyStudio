using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimsLegacy
{
    internal sealed class ModInfo
    {
        public string Author, Category, Source, Installed, Latest, Checked, Requires;
        internal string Update
        {
            get
            {
                if (String.IsNullOrEmpty(Source)) return "";
                if (String.IsNullOrEmpty(Latest)) return "Не проверено";
                if (String.IsNullOrEmpty(Installed)) return "Вышла " + Latest;
                Version a, b;
                if (Version.TryParse(Installed.TrimStart('v', 'V'), out a) && Version.TryParse(Latest.TrimStart('v', 'V'), out b))
                    return Normalize(b) > Normalize(a) ? "Доступна " + Latest : "Актуально";
                return Installed == Latest ? "Актуально" : "Сверьте с " + Latest;
            }
        }

        private static Version Normalize(Version value)
        {
            return new Version(value.Major, value.Minor, Math.Max(0, value.Build), Math.Max(0, value.Revision));
        }
    }

    internal sealed class ModSettings
    {
        public string Root;
        public Dictionary<string, ModInfo> Metadata = new Dictionary<string, ModInfo>();
        public ModTrial Trial;
        public List<ModProfile> Profiles = new List<ModProfile>();
        public List<Bookmark> Favorites = new List<Bookmark>();
        public Dictionary<string, ModLog> Logs = new Dictionary<string, ModLog>();

        internal string LogKey { get { return Path.GetFullPath(Root).TrimEnd('\\').ToUpperInvariant(); } }

        internal ModLog Log
        {
            get
            {
                string key = LogKey;
                ModLog log;
                if (!Logs.TryGetValue(key, out log)) Logs[key] = log = new ModLog();
                return log;
            }
        }

        internal static ModSettings Load(string path)
        {
            var settings = File.Exists(path) ? Storage.Parse<ModSettings>(File.ReadAllText(path)) : new ModSettings();
            if (settings == null || settings.Metadata == null || settings.Logs == null || settings.Favorites == null || settings.Profiles == null ||
                settings.Profiles.Any(p => p == null || p.Enabled == null || String.IsNullOrWhiteSpace(p.Name)) ||
                settings.Favorites.Any(f => f == null || String.IsNullOrWhiteSpace(f.Url)) ||
                settings.Logs.Values.Any(l => l == null || l.History == null || l.Known == null || l.Reviewed == null))
                throw new InvalidDataException("Проверьте файл " + path);
            if (String.IsNullOrEmpty(settings.Root)) settings.Root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Electronic Arts", "The Sims 4", "Mods");
            return settings;
        }

        internal string Id(ModFile file) { return Path.Combine(Root, file.Relative).ToUpperInvariant(); }

        internal ModInfo Get(ModFile file)
        {
            ModInfo info;
            if (Metadata.TryGetValue(Id(file), out info) && info != null) return info;
            switch (Path.GetFileNameWithoutExtension(file.Name).ToLowerInvariant())
            {
                case "mc_cmd_center": return new ModInfo { Source = "MCCC", Author = "Deaderpool" };
                case "mc_woohoo": return new ModInfo { Source = "MC Woohoo", Author = "Deaderpool" };
                case "sims4communitylib": return new ModInfo { Source = "DeviantGameMods/Sims4CommunityLibrary" };
                default: return new ModInfo();
            }
        }
    }

    internal sealed class ModTrial
    {
        public List<string> Candidates;
        public List<string> Original;
        public int Round;

        internal static ModTrial Start(ModCatalog catalog)
        {
            var files = catalog.Files.Where(m => m.Active).Select(m => m.Relative).OrderBy(n => n).ToList();
            if (files.Count < 2) throw new InvalidDataException("Для проверки нужны хотя бы два включённых файла.");
            return new ModTrial { Candidates = files, Original = files, Round = 1 };
        }

        internal ModTrial Next(bool failed)
        {
            int half = Candidates.Count / 2;
            return new ModTrial { Original = Original, Round = Round + 1,
                Candidates = (failed ? Candidates.Take(half) : Candidates.Skip(half)).ToList() };
        }

        internal IEnumerable<ModFile> Changes(ModCatalog catalog)
        {
            var files = catalog.Files.Where(m => m.Active || m.Testing).ToList();
            var active = new HashSet<string>(Candidates.Take(Candidates.Count / 2));
            if (Original.Count != files.Count || !new HashSet<string>(Original).SetEquals(files.Select(m => m.Relative)))
                throw new InvalidDataException("Состав папки изменился. Завершите проверку и верните файлы.");
            return files.Where(m => m.Active != active.Contains(m.Relative));
        }
    }

    internal enum ModAction { Toggle, Trash, Trial }

    internal static class ModMoves
    {
        internal static void Apply(ModCatalog catalog, IEnumerable<ModFile> selection, ModAction action)
        {
            var plan = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in selection)
            {
                ModTools.CheckPath(catalog.Root, mod.PathOnDisk);
                var file = new FileInfo(mod.PathOnDisk);
                if (!file.Exists || file.Length != mod.Length || file.LastWriteTimeUtc.Ticks != mod.Modified ||
                    (file.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Файл изменился. Обновите список.\n" + mod.Relative);
                if ((mod.Testing && action != ModAction.Trial) ||
                    (action != ModAction.Trash && mod.Trashed) || (action == ModAction.Trial && mod.Disabled))
                    throw new InvalidDataException("Нельзя изменить этот файл.");
                string suffix = action == ModAction.Toggle ? ModFile.Off : action == ModAction.Trash ? ModFile.Bin : ModFile.Test;
                string target = file.FullName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                    ? file.FullName.Substring(0, file.FullName.Length - suffix.Length) : file.FullName + suffix;
                if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Имя уже занято. Файлы сохранены.\n" + target);
                plan.Add(file.FullName, target);
            }

            Execute(plan, null);
        }

        internal static void Execute(Dictionary<string, string> plan, Action commit)
        {
            var done = new Stack<KeyValuePair<string, string>>();
            try
            {
                foreach (var move in plan)
                {
                    File.Move(move.Key, move.Value);
                    done.Push(move);
                }
                if (commit != null) commit();
            }
            catch (Exception e)
            {
                var errors = new List<string> { e.Message };
                foreach (var move in done)
                {
                    try { File.Move(move.Value, move.Key); }
                    catch (Exception rollback) { errors.Add("Не удалось вернуть " + move.Value + "\n" + rollback.Message); }
                }
                throw new IOException(String.Join("\n", errors), e);
            }
        }
    }
}
