using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SimsLegacy
{
    internal sealed class ModFile
    {
        internal const string Off = ".disabled", Test = ".sls-test", Bin = ".sls-trash";
        internal string PathOnDisk, Relative, Hash, Author, Category, Warning, ConflictKey;
        internal long Length, Modified;
        internal string DetectedCategory;
        internal bool Disabled, Testing, Trashed;
        internal bool Active { get { return !Disabled && !Testing && !Trashed; } }
        internal string Name { get { return Path.GetFileName(Relative); } }
        internal string State { get { return Trashed ? "Корзина" : Testing ? "Тест" : Disabled ? "Отключён" : "Включён"; } }
        internal readonly List<SavePackage.Entry> Pictures = new List<SavePackage.Entry>();
        internal string Cover;
        internal ulong[] Parts = new ulong[0];
        internal string[] Modules = new string[0];
        internal int PictureCount { get { return Pictures.Count + (Cover == null ? 0 : 1); } }
        internal List<ModFile> Copies;
        internal readonly HashSet<ModFile> Conflicts = new HashSet<ModFile>();

        internal static ModFile Identify(string root, string file)
        {
            var mod = new ModFile { PathOnDisk = file };
            string name = file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar);
            mod.Trashed = Strip(ref name, Bin);
            mod.Testing = !mod.Trashed && Strip(ref name, Test);
            mod.Disabled = !mod.Testing && Strip(ref name, Off);
            var ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext != ".package" && ext != ".ts4script") return null;
            mod.Relative = name;
            string stem = Path.GetFileNameWithoutExtension(name);
            var match = Regex.Match(stem, @"^(?:\[([^\]]+)\]|\(([^)]+)\)|([^_]+?)(?:\s+-\s+|_))");
            mod.Author = match.Success ? match.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value.Trim() : "Неизвестен";
            mod.Category = ext == ".ts4script" ? "Скрипты" :
                Regex.IsMatch(name, "(?<!c)hair|прич[её]с|волос", RegexOptions.IgnoreCase) ? "Причёски" :
                Regex.IsMatch(name, "dress|shirt|pants|skirt|outfit|shoes|clothes|clothing|одежд|плать|обув", RegexOptions.IgnoreCase) ? "Одежда" :
                Regex.IsMatch(name, "furniture|sofa|chair|table|мебель|диван|стул", RegexOptions.IgnoreCase) ? "Мебель" : "Другое";
            return mod;
        }

        private static bool Strip(ref string value, string suffix)
        {
            if (!value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return false;
            value = value.Substring(0, value.Length - suffix.Length);
            return true;
        }

        internal Bitmap Preview(int index)
        {
            if (index < 0 || index >= PictureCount) return null;
            const int limit = 16 * 1024 * 1024;
            try
            {
                bool external = Cover != null && index == 0;
                using (var file = File.OpenRead(external ? Cover : PathOnDisk))
                using (var reader = new BinaryReader(file))
                {
                    if (external && file.Length > limit) return null;
                    var bytes = external ? reader.ReadBytes((int)file.Length) : Pictures[index - (Cover == null ? 0 : 1)].Read(reader, limit);
                    if (bytes.Length < 8 || !((bytes[0] == 137 && bytes[1] == 80) || (bytes[0] == 255 && bytes[1] == 216))) return null;
                    using (var buffer = new MemoryStream(bytes))
                    using (var image = Image.FromStream(buffer, false, false))
                    {
                        if ((long)image.Width * image.Height > 32000000) return null;
                        double scale = Math.Min(1, 1200.0 / Math.Max(image.Width, image.Height));
                        return new Bitmap(image, Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
                    }
                }
            }
            catch (Exception) { return null; }
        }
    }

    internal sealed class ModCatalog
    {
        internal readonly List<ModFile> Files = new List<ModFile>();
        internal readonly List<string> Errors = new List<string>();
        internal readonly string Root;
        private ModCatalog(string root) { Root = Path.GetFullPath(root); }

        // DBPF identity is the full type, group and 64-bit instance, independent of compression.
        private struct Key : IEquatable<Key>
        {
            internal uint Type, Group;
            internal ulong Instance;
            internal string Script;
            public bool Equals(Key other)
            {
                return Type == other.Type && Group == other.Group && Instance == other.Instance && Script == other.Script;
            }
            public override int GetHashCode() { return (int)(Type ^ Group) ^ Instance.GetHashCode() ^ (Script ?? "").GetHashCode(); }
            public override string ToString() { return Script ?? String.Format("{0:X8}:{1:X8}:{2:X16}", Type, Group, Instance); }
        }

        // Reuse parsed indices only after local edits. Explicit scans always reread files.
        private readonly Dictionary<string, Key[]> indices = new Dictionary<string, Key[]>();
        private int cachedKeys;

        private Key[] Inspect(ModFile mod, bool hash, ModCatalog previous, Dictionary<string, ModFile> oldFiles)
        {
            ModFile old;
            Key[] keys;
            if (previous != null && previous.indices.TryGetValue(mod.PathOnDisk, out keys) &&
                oldFiles.TryGetValue(mod.PathOnDisk, out old) && old.Length == mod.Length && old.Modified == mod.Modified &&
                (!hash || old.Hash != null))
            {
                mod.Pictures.AddRange(old.Pictures);
                mod.Category = old.DetectedCategory;
                mod.Hash = old.Hash;
                return keys;
            }
            using (var file = File.OpenRead(mod.PathOnDisk))
            {
                if (hash)
                {
                    using (var sha = SHA256.Create()) mod.Hash = Convert.ToBase64String(sha.ComputeHash(file));
                    file.Position = 0;
                }
                var found = new HashSet<Key>();
                if (mod.Name.EndsWith(".ts4script", StringComparison.OrdinalIgnoreCase)) Script(file, found);
                else Package(file, mod, found);
                return found.ToArray();
            }
        }

        internal static ModCatalog Scan(string root, ModSettings settings, ModCatalog previous = null,
            CancellationToken cancel = default(CancellationToken), Action<int, int> progress = null)
        {
            var catalog = new ModCatalog(root);
            if (!Directory.Exists(catalog.Root)) throw new DirectoryNotFoundException("Папка модов недоступна.");
            catalog.Collect(catalog.Root, cancel);
            var oldFiles = previous == null ? null : previous.Files.ToDictionary(m => m.PathOnDisk);
            int count = 0;
            var owners = new Dictionary<Key, ModFile>();
            var shared = new Dictionary<Key, List<ModFile>>();
            var hashes = new Dictionary<long, int>();
            foreach (var group in catalog.Files.Where(m => !m.Trashed).GroupBy(m => m.Length))
                hashes[group.Key] = group.Count();

            foreach (var mod in catalog.Files)
            {
                cancel.ThrowIfCancellationRequested();
                if (progress != null && ++count % 50 == 0) progress(count, catalog.Files.Count);
                if (!mod.Trashed)
                {
                    Key[] keys = null;
                    try { keys = catalog.Inspect(mod, hashes[mod.Length] > 1, previous, oldFiles); }
                    catch (Exception e) { mod.Warning = e.Message; }
                    if (keys != null)
                    {
                        mod.Parts = keys.Where(k => k.Type == 0x034aeecb).Select(k => k.Instance).Distinct().ToArray();
                        mod.Modules = keys.Where(k => k.Script != null).Select(k => k.Script).ToArray();
                    }
                    if (keys != null && catalog.cachedKeys + keys.Length <= 1000000)
                    {
                        catalog.indices.Add(mod.PathOnDisk, keys);
                        catalog.cachedKeys += keys.Length;
                    }
                    if (mod.Active && keys != null)
                        foreach (var key in keys)
                        {
                            ModFile first;
                            if (!owners.TryGetValue(key, out first)) { owners.Add(key, mod); continue; }
                            List<ModFile> others;
                            if (!shared.TryGetValue(key, out others)) shared[key] = others = new List<ModFile> { first };
                            foreach (var other in others)
                            {
                                if (mod.Hash != null && mod.Hash == other.Hash) continue;
                                if (mod.Conflicts.Count < 100) mod.Conflicts.Add(other);
                                if (other.Conflicts.Count < 100) other.Conflicts.Add(mod);
                                if (mod.ConflictKey == null) mod.ConflictKey = key.ToString();
                                if (other.ConflictKey == null) other.ConflictKey = key.ToString();
                            }
                            if (others.Count < 100) others.Add(mod);
                        }
                }
                mod.DetectedCategory = mod.Category;
                ModInfo info = settings.Get(mod);
                if (!String.IsNullOrWhiteSpace(info.Author)) mod.Author = info.Author;
                if (!String.IsNullOrWhiteSpace(info.Category)) mod.Category = info.Category;
            }
            foreach (var group in catalog.Files.Where(m => m.Hash != null).GroupBy(m => m.Hash))
            {
                var copies = group.ToList();
                if (copies.Count > 1) foreach (var mod in copies) mod.Copies = copies;
            }
            return catalog;
        }

        private void Collect(string directory, CancellationToken cancel)
        {
            string[] paths;
            try { paths = Directory.GetFileSystemEntries(directory); }
            catch (Exception ex) { Errors.Add(ex.Message); return; }
            var images = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var items = new List<ModFile>();
            foreach (var path in paths)
            {
                cancel.ThrowIfCancellationRequested();
                try
                {
                    var file = new FileInfo(path);
                    if ((file.Attributes & FileAttributes.ReparsePoint) != 0) { Errors.Add("Пропущена ссылка " + path); continue; }
                    if ((file.Attributes & FileAttributes.Directory) != 0) { Collect(path, cancel); continue; }
                    if (Regex.IsMatch(path, @"\.(png|jpe?g)$", RegexOptions.IgnoreCase))
                        images[Path.GetFileNameWithoutExtension(path)] = path;
                    var mod = ModFile.Identify(Root, path);
                    if (mod == null) continue;
                    mod.Length = file.Length;
                    mod.Modified = file.LastWriteTimeUtc.Ticks;
                    items.Add(mod);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { Errors.Add(ex.Message); }
            }
            foreach (var mod in items)
            {
                string stem = Path.GetFileNameWithoutExtension(mod.Name);
                if (!images.TryGetValue(stem, out mod.Cover)) images.TryGetValue(stem + ".preview", out mod.Cover);
                Files.Add(mod);
            }
        }

        private static void Script(Stream file, HashSet<Key> keys)
        {
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read, true))
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/').ToLowerInvariant();
                    if (name.EndsWith(".pyc") || name.EndsWith(".py"))
                        keys.Add(new Key { Script = name.Substring(0, name.LastIndexOf('.')) });
                }
            if (keys.Count == 0) throw new InvalidDataException("В архиве нет модулей Python.");
        }

        private static void Package(Stream file, ModFile mod, HashSet<Key> keys)
        {
            using (var reader = new BinaryReader(file, Encoding.UTF8, true))
            {
                bool cas = false, furniture = false;
                string clothing = null;
                int attempts = 0;
                foreach (var item in SavePackage.Index(reader))
                {
                    if (item.Position < 96 || (long)item.Position + item.Packed > file.Length)
                        throw new InvalidDataException("Ресурс выходит за пределы пакета.");
                    bool objectImage = item.Type == 0x3c2a8647;
                    bool casImage = item.Type == 0x3c1af1f2 || item.Type == 0x5b282d45 || item.Type == 0xcd9de247;
                    if (objectImage || casImage)
                    {
                        mod.Pictures.Add(item);
                        cas |= casImage;
                        furniture |= objectImage;
                        continue;
                    }
                    if (item.Type == 0x034aeecb)
                    {
                        cas = true;
                        if (clothing == null && attempts++ < 3)
                        {
                            try { clothing = BodyCategory(item.Read(reader, 1024 * 1024)); }
                            catch (InvalidDataException) { }
                            catch (EndOfStreamException) { }
                        }
                    }
                    furniture |= item.Type == 0x319e4f1d || item.Type == 0xc0db5ae7;
                    if (item.Instance != 0) keys.Add(new Key { Type = item.Type, Group = item.Group, Instance = item.Instance });
                }
                if (clothing != null) mod.Category = clothing;
                else if (furniture) mod.Category = "Мебель";
                else if (cas && mod.Category == "Другое") mod.Category = "Другое CAS";
            }
        }

        // Read only the variable-length CASP header through BodyType.
        internal static string BodyCategory(byte[] bytes)
        {
            using (var r = new BinaryReader(new MemoryStream(bytes), Encoding.BigEndianUnicode))
            {
                uint version = r.ReadUInt32();
                if (version < 25 || version > 51) return null;
                var s = r.BaseStream;
                s.Position = 12;
                int name = r.ReadByte();
                if (name >= 128) name = (name & 127) + (r.ReadByte() << 7);
                s.Position += name + 15 + (version >= 39 ? 1 : 0) + (version >= 50 ? 2 : 0);
                uint exclusions = version >= 51 ? r.ReadUInt32() : version >= 41 ? 2u : 1u;
                if (exclusions > 100) return null;
                s.Position += exclusions * 8 + (version > 36 ? 8 : 4);
                uint tags = r.ReadUInt32();
                if (tags > 10000) return null;
                s.Position += tags * (version >= 37 ? 6 : 4) + (version >= 43 ? 17 : 13);
                uint body = r.ReadUInt32();
                return body == 2 ? "Причёски" : body >= 5 && body <= 8 ? "Одежда" : null;
            }
        }
    }
}
