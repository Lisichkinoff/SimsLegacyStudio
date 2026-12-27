using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace SimsLegacy
{
    public sealed class PhotoPin
    {
        public string SimId { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
    }

    public sealed class StudioPhoto
    {
        public string Title { get; set; }
        public string Data { get; set; }
        public int? Generation { get; set; }
        public List<string> People { get; set; }
        public List<PhotoPin> Pins { get; set; }
        public List<string> Albums { get; set; }

        public StudioPhoto()
        {
            People = new List<string>();
            Pins = new List<PhotoPin>();
            Albums = new List<string>();
        }

        internal static List<string> Clean(List<string> items)
        {
            return (items ?? new List<string>()).Where(s => !String.IsNullOrWhiteSpace(s)).Distinct().ToList();
        }

        internal StudioPhoto Copy()
        {
            return new StudioPhoto { Title = Title, Generation = Generation, Data = Data,
                People = People.ToList(), Albums = Albums.ToList(), Pins = Pins.ToList() };
        }

        internal string Names(Dynasty tree)
        {
            return String.Join(", ", tree.Sims.Where(s => People.Contains(s.Id)).Select(s => s.Name));
        }

        internal static StudioPhoto Import(string path, int? generation)
        {
            var data = Photos.Import(path, 1600);
            if (data.Length > 5 * 1024 * 1024) throw new InvalidDataException("Слишком большой снимок.");
            var title = Path.GetFileNameWithoutExtension(path).Trim();
            return new StudioPhoto { Title = title.Length == 0 ? "Снимок" : title, Data = LibraryStore.Store(data), Generation = generation };
        }
    }

    // Existing portraits and events are live sources. Editing one in the studio pins an
    // independent copy so that removing a card later does not break a family album.
    internal sealed class PhotoCatalog
    {
        internal readonly List<StudioPhoto> Items = new List<StudioPhoto>();
        internal readonly Dictionary<string, int> Levels;
        internal readonly Dictionary<string, List<string>> Sources = new Dictionary<string, List<string>>();
        private readonly Dictionary<string, StudioPhoto> index = new Dictionary<string, StudioPhoto>();

        internal PhotoCatalog(Dynasty tree)
        {
            Levels = new TreeLayout(tree, false).Levels;
            foreach (var level in new TreeLayout(tree, true).Levels) Levels.Add(level.Key, level.Value);
            foreach (var photo in tree.Gallery) Add(tree, photo, "Фотостудия · " + photo.Title);
            foreach (var entry in tree.Chronicle.Where(e => !String.IsNullOrEmpty(e.Screenshot)))
                Add(tree, new StudioPhoto { Title = entry.Title, Data = entry.Screenshot, Generation = entry.Generation,
                    People = entry.Participants.Select(p => p.SimId).ToList() }, "Хроника · " + entry.Title);
            foreach (var sim in tree.Sims)
            {
                foreach (var data in Portraits(sim))
                    Add(tree, new StudioPhoto { Title = sim.Name, Data = data, Generation = Levels[sim.Id] + 1,
                        People = new List<string> { sim.Id } }, "Карточка · " + sim.Name);
            }
        }

        internal static IEnumerable<string> Portraits(Sim sim)
        {
            if (sim.Photos.Count != 0) return sim.Photos.Where(s => !String.IsNullOrEmpty(s));
            if (sim.Portrait >= 0 && sim.Portrait <= 8)
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("portrait-" + sim.Portrait + ".jpg"))
                using (var buffer = new MemoryStream())
                {
                    if (stream != null)
                    {
                        stream.CopyTo(buffer);
                        return new[] { Convert.ToBase64String(buffer.ToArray()) };
                    }
                }
            return Enumerable.Empty<string>();
        }

        private void Add(Dynasty tree, StudioPhoto photo, string source)
        {
            StudioPhoto existing;
            string key = LibraryStore.Identity(photo.Data);
            if (index.TryGetValue(key, out existing))
            {
                if (!tree.Gallery.Contains(existing))
                    existing.People = existing.People.Union(photo.People).ToList();
            }
            else
            {
                index.Add(key, photo);
                Items.Add(photo);
                Sources.Add(photo.Data, new List<string>());
            }
            Sources[index[key].Data].Add(source);
        }
    }

    public sealed class ScreenshotWatch
    {
        public string Folder { get; set; }
        public string TreeId { get; set; }
        public int? Generation { get; set; }
        public List<string> Seen { get; set; }

        internal static IEnumerable<FileInfo> Files(string folder)
        {
            string[] formats = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };
            return new DirectoryInfo(folder).EnumerateFiles().Where(f => formats.Contains(f.Extension, StringComparer.OrdinalIgnoreCase));
        }

        internal static string Stamp(FileInfo file)
        {
            return file.Name + "|" + file.LastWriteTimeUtc.Ticks + "|" + file.Length;
        }

        internal static IEnumerable<string> Duplicates(string folder)
        {
            // Different lengths cannot match. Avoid opening those files entirely.
            using (var hash = SHA256.Create())
            {
                foreach (var group in Files(folder).GroupBy(f => f.Length).Where(g => g.Count() > 1))
                {
                    var first = new Dictionary<string, string>();
                    foreach (var file in group)
                    {
                        string key, name;
                        using (var stream = file.OpenRead()) key = Convert.ToBase64String(hash.ComputeHash(stream));
                        if (first.TryGetValue(key, out name)) yield return name + "  =  " + file.Name;
                        else first.Add(key, file.Name);
                    }
                }
            }
        }
    }
}
