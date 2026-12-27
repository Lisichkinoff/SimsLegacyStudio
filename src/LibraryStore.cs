using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SimsLegacy
{
    // One library per process. Only opaque SHA-256 keys can address the local image store.
    internal static class LibraryStore
    {
        private const string Prefix = "photo:";
        private static string photos;
        private static readonly Regex Key = new Regex(@"\A[a-f0-9]{64}\z");

        internal static void Configure(string path)
        {
            photos = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "photos");
        }

        private static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private static string FileName(string value)
        {
            string key = value.Substring(Prefix.Length);
            if (!Key.IsMatch(key)) throw new InvalidDataException("Повреждён идентификатор снимка.");
            return key + ".jpg";
        }

        internal static bool IsPhoto(string value) { return value != null && value.StartsWith(Prefix, StringComparison.Ordinal); }

        internal static byte[] Bytes(string value)
        {
            if (!IsPhoto(value)) return Convert.FromBase64String(value);
            string file = Path.Combine(photos, FileName(value));
            if (new FileInfo(file).Length > 5 * 1024 * 1024) throw new InvalidDataException("Слишком большой снимок.");
            return File.ReadAllBytes(file);
        }

        internal static string Identity(string data)
        {
            if (IsPhoto(data) || String.IsNullOrEmpty(data)) return data;
            try { return Prefix + Hash(Convert.FromBase64String(data)); }
            catch (FormatException) { return data; }
        }

        internal static string Store(string data)
        {
            if (IsPhoto(data) || String.IsNullOrEmpty(data)) return data;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(data); }
            catch (FormatException) { return data; } // Preserve broken legacy entries for manual repair.
            return Put(bytes);
        }

        private static string Put(byte[] bytes)
        {
            if (bytes.Length > 5 * 1024 * 1024) throw new InvalidDataException("Слишком большой снимок.");
            string id = Prefix + Hash(bytes);
            Directory.CreateDirectory(photos);
            string file = Path.Combine(photos, FileName(id));
            if (!File.Exists(file) || new FileInfo(file).Length != bytes.Length || Hash(Bytes(id)) != id.Substring(Prefix.Length))
                Publication.Write(file, s => s.Write(bytes, 0, bytes.Length));
            return id;
        }

        private static void Map(Dynasty tree, Func<string, string> convert)
        {
            tree.Backdrop = convert(tree.Backdrop);
            foreach (var sim in tree.Sims.Concat(tree.DeletedCards.Select(d => d.Card)))
                for (int i = 0; i < sim.Photos.Count; i++) sim.Photos[i] = convert(sim.Photos[i]);
            foreach (var entry in tree.Chronicle) entry.Screenshot = convert(entry.Screenshot);
            foreach (var photo in tree.Gallery) photo.Data = convert(photo.Data);
        }

        internal static void Prepare(Dynasty tree)
        {
            Map(tree, Store);
            var active = tree.Gallery.Select(p => p.Data).Concat(tree.Chronicle.OrderByDescending(c => c.Date).Select(c => c.Screenshot))
                .Concat(tree.Sims.SelectMany(s => s.Photos)).Where(IsPhoto).Distinct().ToList();
            var previous = tree.RecentPhotos ?? new List<string>();
            tree.RecentPhotos = active.Except(previous).Concat(previous.Intersect(active)).ToList();
        }

        // Publish immutable revisions first. Only the final atomic manifest swap changes the live library.
        internal static void Save(string path, Library library)
        {
            string folder = Path.GetFullPath(path) + ".trees";
            Directory.CreateDirectory(folder);
            var revisions = new List<string>();
            foreach (var tree in library.Trees)
            {
                string key = tree.Revision;
                if (key == null || !File.Exists(Path.Combine(folder, key + ".json")))
                {
                    Prepare(tree);
                    string json = Storage.Json(tree);
                    key = Hash(Encoding.UTF8.GetBytes(json));
                    Storage.Write(Path.Combine(folder, key + ".json"), json);
                }
                revisions.Add(key);
            }
            var manifest = library.Manifest(revisions);
            if (library.LegacySource && File.Exists(path) && !File.Exists(path + ".pre-1.10"))
                File.Copy(path, path + ".pre-1.10");
            Storage.Write(path, Storage.Json(manifest));
            for (int i = 0; i < revisions.Count; i++) library.Trees[i].Revision = revisions[i];
            // Remove only versions superseded by this successful commit.
            if (library.Revisions != null)
                foreach (string old in library.Revisions.Except(revisions))
                    if (old != null && Key.IsMatch(old))
                        try { File.Delete(Path.Combine(folder, old + ".json")); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
            library.LegacySource = false;
            library.Revisions = revisions;
        }

        internal static Library Load(string path, bool local)
        {
            using (var file = File.OpenRead(path))
            {
                if (file.ReadByte() == 'P')
                {
                    using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
                    {
                        var restored = Storage.Parse<Library>(Encoding.UTF8.GetString(ReadEntry(zip, "library.json", 3 * Storage.Limit)));
                        Storage.ValidateLibrary(restored);
                        restored.Revisions = null;
                        ImportImages(restored.Trees, zip);
                        return restored;
                    }
                }
            }
            var library = Storage.Parse<Library>(ReadJson(path));
            if (library != null && library.Revisions != null)
            {
                if (!local) throw new InvalidDataException("Выберите полную копию библиотеки с фотографиями.");
                library.Trees = new List<Dynasty>();
                foreach (string key in library.Revisions)
                {
                    if (key == null || !Key.IsMatch(key)) throw new InvalidDataException("Неверная версия династии.");
                    string json = ReadJson(path + ".trees\\" + key + ".json");
                    if (Hash(Encoding.UTF8.GetBytes(json)) != key) throw new InvalidDataException("Файл династии повреждён.");
                    var tree = Storage.Parse<Dynasty>(json);
                    if (tree != null) tree.Revision = key;
                    library.Trees.Add(tree);
                }
            }
            Storage.ValidateLibrary(library);
            if (library.Revisions == null) ImportImages(library.Trees, null);
            library.LegacySource = local && library.Revisions == null;
            return library;
        }

        private static string ReadJson(string path)
        {
            if (new FileInfo(path).Length > 3L * Storage.Limit) throw new InvalidDataException("Файл слишком большой.");
            return File.ReadAllText(path);
        }

        private static byte[] ReadEntry(ZipArchive zip, string name, int limit)
        {
            var entry = zip.GetEntry(name);
            if (entry == null || entry.Length > limit) throw new InvalidDataException("Проверьте содержимое архива. " + name);
            using (var source = entry.Open())
            using (var reader = new BinaryReader(source))
            {
                var bytes = reader.ReadBytes((int)entry.Length);
                if (bytes.Length != entry.Length || source.ReadByte() != -1) throw new InvalidDataException("Повреждён архив.");
                return bytes;
            }
        }

        private static void ImportImages(IEnumerable<Dynasty> trees, ZipArchive zip)
        {
            var loaded = new HashSet<string>();
            foreach (var tree in trees)
                Map(tree, id =>
                {
                    if (!IsPhoto(id) || !loaded.Add(id)) return id;
                    if (zip == null) throw new InvalidDataException("В файле отсутствуют фотографии.");
                    var bytes = ReadEntry(zip, "photos/" + FileName(id), 5 * 1024 * 1024);
                    if (Prefix + Hash(bytes) != id) throw new InvalidDataException("Повреждён снимок.");
                    return Put(bytes);
                });
        }

        internal static Dynasty ReadProject(string path)
        {
            using (var file = File.OpenRead(path))
            {
                bool portable = file.ReadByte() == 'P';
                using (var zip = portable ? new ZipArchive(file, ZipArchiveMode.Read) : null)
                {
                    var tree = Storage.Parse<Dynasty>(portable ?
                        Encoding.UTF8.GetString(ReadEntry(zip, "project.json", 3 * Storage.Limit)) : ReadJson(path));
                    Storage.Validate(tree);
                    ImportImages(new[] { tree }, zip);
                    return tree;
                }
            }
        }

        internal static void Export(string path, Library library, Dynasty project = null)
        {
            var trees = project == null ? library.Trees : new List<Dynasty> { project.ForExport() };
            var ids = new HashSet<string>();
            foreach (var tree in trees)
                Map(tree, value => {
                    string id = Store(value);
                    if (IsPhoto(id)) ids.Add(id);
                    return id;
                });
            string json = project == null ? Storage.Json(library.Manifest(null, trees)) : Storage.Json(trees[0]);
            Publication.Write(path, file =>
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
                {
                    using (var writer = new StreamWriter(zip.CreateEntry(project == null ? "library.json" : "project.json").Open()))
                        writer.Write(json);
                    foreach (string id in ids)
                    {
                        byte[] bytes = Bytes(id);
                        if (Prefix + Hash(bytes) != id) throw new InvalidDataException("Повреждён снимок " + id);
                        using (var output = zip.CreateEntry("photos/" + FileName(id), CompressionLevel.NoCompression).Open())
                            output.Write(bytes, 0, bytes.Length);
                    }
                }
            });
        }

        internal static byte[] Snapshot(Dynasty tree)
        {
            using (var buffer = new MemoryStream())
            {
                using (var stream = new DeflateStream(buffer, CompressionMode.Compress, true))
                using (var writer = new StreamWriter(stream)) writer.Write(Storage.Json(tree));
                return buffer.ToArray();
            }
        }

        internal static Dynasty Restore(byte[] bytes)
        {
            using (var stream = new DeflateStream(new MemoryStream(bytes), CompressionMode.Decompress))
            using (var reader = new StreamReader(stream)) return Storage.Parse<Dynasty>(reader.ReadToEnd());
        }
    }
}
