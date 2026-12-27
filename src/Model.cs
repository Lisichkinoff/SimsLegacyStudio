using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace SimsLegacy
{
    public sealed class Sim
    {
        public string Id { get; set; }
        public string GameId { get; set; }
        public string Name { get; set; }
        public string Species { get; set; }
        public string Age { get; set; }
        public string Role { get; set; }
        public string Traits { get; set; }
        public string Career { get; set; }
        public string Aspiration { get; set; }
        public string Birthplace { get; set; }
        public string Education { get; set; }
        public string Bio { get; set; }
        public bool Deceased { get; set; }
        public int Portrait { get; set; }
        public List<string> Photos { get; set; }
        public string LinkedTree { get; set; }
        public float OffsetX { get; set; }
        public float OffsetY { get; set; }

        public Sim()
        {
            Id = Guid.NewGuid().ToString("N");
            Portrait = -1;
            Photos = new List<string>();
        }

        public bool IsAnimal() { return !String.IsNullOrWhiteSpace(Species); }
    }

    public sealed class Link
    {
        public string From { get; set; }
        public string To { get; set; }
        public string Kind { get; set; }
    }

    public sealed class ChronicleEntry
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Category { get; set; }
        public string Date { get; set; }
        public int? Generation { get; set; }
        public string Description { get; set; }
        public string Screenshot { get; set; }
        public List<ChronicleParticipant> Participants { get; set; }

        public ChronicleEntry()
        {
            Id = Guid.NewGuid().ToString("N");
            Participants = new List<ChronicleParticipant>();
        }

        internal const string DateFormat = "yyyy-MM-dd";
        internal const string DisplayDateFormat = "dd.MM.yyyy";

        internal static bool TryDate(string value, string format, out DateTime date)
        {
            return DateTime.TryParseExact(value, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }

        internal string DisplayDate
        {
            get
            {
                DateTime date;
                return TryDate(Date, DateFormat, out date) ? date.ToString(DisplayDateFormat, CultureInfo.InvariantCulture) : "Без даты";
            }
        }

        public override string ToString() { return DisplayDate + "  ·  " + Title; }
    }

    public sealed class ChronicleParticipant
    {
        public string SimId { get; set; }
        public string Name { get; set; }
    }

    public sealed class DeletedCard
    {
        public Sim Card { get; set; }
        public List<Link> Links { get; set; }
        public DateTime DeletedAtUtc { get; set; }
    }

    public sealed class Dynasty
    {
        public string Id { get; set; }
        internal string Revision;
        public List<string> RecentPhotos { get; set; }
        public string Title { get; set; }
        public string About { get; set; }
        public string Author { get; set; }
        public string Background { get; set; }
        public string Accent { get; set; }
        public string Backdrop { get; set; }
        public int Layout { get; set; }
        public bool Grid { get; set; }
        public bool Labels { get; set; }
        public List<Sim> Sims { get; set; }
        public List<Link> Links { get; set; }
        public List<ChronicleEntry> Chronicle { get; set; }
        public List<StudioPhoto> Gallery { get; set; }
        public List<DeletedCard> DeletedCards { get; set; }

        public Dynasty()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = "Новая династия";
            Background = "#EAF7FE";
            Accent = "#2B7EAB";
            Grid = true;
            Labels = true;
            Sims = new List<Sim>();
            Links = new List<Link>();
            Chronicle = new List<ChronicleEntry>();
            Gallery = new List<StudioPhoto>();
            DeletedCards = new List<DeletedCard>();
        }

        internal Dynasty ForExport()
        {
            var copy = (Dynasty)MemberwiseClone();
            copy.DeletedCards = new List<DeletedCard>();
            return copy;
        }

        public static Dynasty Example()
        {
            var tree = new Dynasty {
                Title = "Династия Лэндфорд", Author = "Sims Legacy",
                About = "Семья из Виллоу Крик. Всё началось с небольшого дома, сада и мечты Агаты собрать за одним столом несколько поколений."
            };
            string[] names = { "Агата Лэндфорд", "Томас Лэндфорд", "Эмма Лэндфорд", "Лукас Рид", "Оливия Лэндфорд", "Нора Рид", "Софи Рид", "Ноа Рид" };
            int[] portraits = { 0, 1, 2, 3, 4, 5, 6, 7 };
            string[] ages = { "Пожилая", "Пожилой", "Взрослая", "Взрослый", "Молодая", "Молодая", "Подросток", "Ребёнок" };
            for (int i = 0; i < names.Length; i++)
                tree.Sims.Add(new Sim { Name = names[i], Portrait = portraits[i], Age = ages[i], Birthplace = "Виллоу Крик" });
            tree.Sims[0].Role = "Основательница";
            tree.Sims[2].Role = "Наследница";
            tree.Sims[2].Traits = "Творческая, Семейная, Любит природу";
            tree.Sims[2].Career = "Художница";
            tree.Sims[2].Aspiration = "Выдающийся художник";
            tree.Sims[2].Education = "Бритчестерский университет";
            tree.Sims[2].Bio = "Эмма выросла в Виллоу Крик. Она превратила старую семейную оранжерею в мастерскую и пишет портреты близких.";
            Action<int, int, string> add = (a, b, kind) => tree.Links.Add(new Link { From = tree.Sims[a].Id, To = tree.Sims[b].Id, Kind = kind });
            add(0, 1, "partner"); add(0, 2, "parent"); add(1, 2, "parent");
            add(0, 4, "parent"); add(1, 4, "parent");
            add(2, 3, "partner"); add(4, 5, "partner");
            add(2, 6, "parent"); add(3, 6, "parent"); add(2, 7, "parent"); add(3, 7, "parent");
            return tree;
        }
    }

    public sealed class Library
    {
        public List<Dynasty> Trees { get; set; }
        internal bool LegacySource;
        public List<string> Revisions { get; set; }
        internal Library Manifest(List<string> keys, List<Dynasty> trees = null)
        {
            var copy = (Library)MemberwiseClone();
            copy.Revisions = keys;
            copy.Trees = trees;
            return copy;
        }
        public string Active { get; set; }
        public bool Lavender { get; set; }
        public bool CompactMenu { get; set; }
        public bool English { get; set; }
        public int UiScale { get; set; }
        public bool DarkTheme { get; set; }
        public AutoImportSettings AutoImport { get; set; }
        public ScreenshotWatch Screenshots { get; set; }
    }

    public sealed class AutoImportSettings
    {
        public bool Enabled { get; set; }
        public string FilePath { get; set; }
        public string TreeId { get; set; }
        public ulong HouseholdId { get; set; }
        public string HouseholdName { get; set; }
        public bool IncludeRelatives { get; set; }
        public List<string> SeenGameIds { get; set; }
    }

    internal static class Storage
    {
        internal const int Limit = 120 * 1024 * 1024;

        private static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = Limit };
        }

        public static string Json<T>(T value) { return Serializer().Serialize(value); }
        public static T Parse<T>(string value) { return Serializer().Deserialize<T>(value); }

        public static Library ReadLibrary(string path)
        {
            return LibraryStore.Load(path, true);
        }

        internal static void ValidateLibrary(Library library)
        {
            if (library == null || library.Trees == null) throw new InvalidDataException("В файле нет библиотеки династий.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tree in library.Trees)
            {
                Validate(tree);
                if (String.IsNullOrWhiteSpace(tree.Id) || !ids.Add(tree.Id))
                    throw new InvalidDataException("В библиотеке найден неверный или повторяющийся идентификатор династии.");
            }
        }

        public static void Write(string path, string json)
        {
            var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temporary, json);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        public static void Validate(Dynasty tree)
        {
            if (tree == null || String.IsNullOrWhiteSpace(tree.Title) || tree.Sims == null || tree.Links == null)
                throw new InvalidDataException("В файле нет данных династии.");
            var ids = new HashSet<string>();
            foreach (var sim in tree.Sims)
            {
                if (!ValidCard(sim) || !ids.Add(sim.Id))
                    throw new InvalidDataException("В файле найдена некорректная карточка сима.");
            }
            var members = Family.Members(tree.Sims);
            var valid = new List<Link>();
            foreach (var link in tree.Links)
                if (link != null && Family.CanLink(valid, link.From, link.To, link.Kind, members))
                    valid.Add(link);
            tree.Links = valid;
            if (tree.Layout < 0 || tree.Layout > 2) tree.Layout = 0;

            if (tree.Chronicle == null) tree.Chronicle = new List<ChronicleEntry>();
            var eventIds = new HashSet<string>();
            foreach (var entry in tree.Chronicle)
            {
                DateTime date;
                if (entry == null || String.IsNullOrWhiteSpace(entry.Id) || !eventIds.Add(entry.Id) ||
                    String.IsNullOrWhiteSpace(entry.Title) || (entry.Generation.HasValue && entry.Generation.Value < 1) ||
                    (!String.IsNullOrEmpty(entry.Date) && !ChronicleEntry.TryDate(entry.Date, ChronicleEntry.DateFormat, out date)))
                    throw new InvalidDataException("В файле найдена некорректная запись хроники.");
                if (entry.Participants == null) entry.Participants = new List<ChronicleParticipant>();
                var participants = new HashSet<string>();
                entry.Participants.RemoveAll(p => p == null || String.IsNullOrWhiteSpace(p.SimId) || !participants.Add(p.SimId));
            }

            if (tree.Gallery == null) tree.Gallery = new List<StudioPhoto>();
            foreach (var photo in tree.Gallery)
            {
                if (photo == null || String.IsNullOrWhiteSpace(photo.Data) || photo.Data.Length > 5 * 1024 * 1024 ||
                    String.IsNullOrWhiteSpace(photo.Title) || photo.Generation < 1)
                    throw new InvalidDataException("В файле найдена некорректная фотография.");
                photo.People = StudioPhoto.Clean(photo.People);
                photo.Albums = StudioPhoto.Clean(photo.Albums);
                if (photo.Pins == null) photo.Pins = new List<PhotoPin>();
                photo.Pins.RemoveAll(pin => pin == null || !photo.People.Contains(pin.SimId) ||
                    !(pin.X >= 0 && pin.X <= 1 && pin.Y >= 0 && pin.Y <= 1));
            }

            if (tree.DeletedCards == null) tree.DeletedCards = new List<DeletedCard>();
            foreach (var deleted in tree.DeletedCards)
            {
                if (deleted == null || !ValidCard(deleted.Card) || !ids.Add(deleted.Card.Id))
                    throw new InvalidDataException("В файле найдена некорректная удалённая карточка.");
                if (deleted.Links == null) deleted.Links = new List<Link>();
                deleted.Links.RemoveAll(l => l == null || String.IsNullOrWhiteSpace(l.From) || String.IsNullOrWhiteSpace(l.To) ||
                    l.From == l.To || !Family.Touches(l, deleted.Card.Id));
            }
        }

        private static bool ValidCard(Sim sim)
        {
            if (sim == null || String.IsNullOrWhiteSpace(sim.Id) || String.IsNullOrWhiteSpace(sim.Name) ||
                Single.IsNaN(sim.OffsetX) || Single.IsNaN(sim.OffsetY) ||
                Math.Abs(sim.OffsetX) > 100000 || Math.Abs(sim.OffsetY) > 100000) return false;
            if (sim.Photos == null) sim.Photos = new List<string>();
            return true;
        }
    }

    internal sealed class RelationType
    {
        public readonly string Kind, Label, Icon;
        public readonly bool Reverse;

        public RelationType(string kind, string label, string icon, bool reverse = false)
        {
            Kind = kind; Label = label; Icon = icon; Reverse = reverse;
        }

        public Link Create(string source, string target)
        {
            return new Link { From = Reverse ? target : source, To = Reverse ? source : target, Kind = Kind };
        }
    }

    internal static class Family
    {
        private static readonly RelationType Parent = new RelationType("parent", "Родитель", "tree", true);
        private static readonly RelationType Child = new RelationType("parent", "Ребёнок", "person");
        private static readonly RelationType Sibling = new RelationType("sibling", "Брат / сестра", "people");
        private static readonly RelationType Owner = new RelationType("owner", "Хозяин", "person", true);
        private static readonly RelationType Pet = new RelationType("owner", "Питомец", "paw");
        private static readonly RelationType[] Social = {
            new RelationType("partner", "Партнёр", "heart"),
            new RelationType("spouse", "Супруг / супруга", "link"),
            new RelationType("engaged", "Помолвлены", "ring"),
            new RelationType("ex", "Бывший партнёр", "heartbreak"),
            new RelationType("divorced", "В разводе", "unlink"),
            new RelationType("widowed", "Вдовство", "memorial"),
            new RelationType("friend", "Друзья", "people"),
            new RelationType("flirt", "Флирт", "spark"),
            new RelationType("other", "Другая связь", "dots")
        };

        public static RelationType[] PickerTypes(bool animal)
        {
            if (animal) return new[] { Parent, Child, Sibling, Owner };
            return new[] { Parent, Child, Sibling }.Concat(Social).Concat(new[] { Pet }).ToArray();
        }

        public static string Other(Link link, string selected) { return link.From == selected ? link.To : link.From; }
        public static bool Touches(Link link, string id) { return link.From == id || link.To == id; }
        public static bool IsFormer(string kind) { return kind == "ex" || kind == "divorced" || kind == "widowed"; }
        public static bool IsCouple(string kind) { return IsFormer(kind) || kind == "partner" || kind == "spouse" || kind == "engaged"; }
        public static bool IsRomantic(string kind) { return IsCouple(kind) || kind == "flirt"; }

        public static RelationType Type(Link link, string selected)
        {
            if (link.Kind == "parent") return link.From == selected ? Child : Parent;
            if (link.Kind == "owner") return link.From == selected ? Pet : Owner;
            if (link.Kind == "sibling") return Sibling;
            return Social.First(t => t.Kind == link.Kind);
        }

        public static Dictionary<string, bool> Members(IEnumerable<Sim> sims)
        {
            return sims.ToDictionary(s => s.Id, s => s.IsAnimal());
        }

        public static bool CanLink(List<Link> links, string from, string to, string kind, Dictionary<string, bool> members)
        {
            bool fromAnimal, toAnimal;
            if (String.IsNullOrEmpty(from) || String.IsNullOrEmpty(to) || from == to ||
                !members.TryGetValue(from, out fromAnimal) || !members.TryGetValue(to, out toAnimal)) return false;
            if (kind == "owner")
            {
                if (fromAnimal || !toAnimal) return false;
            }
            else if (fromAnimal != toAnimal || (kind != "parent" && kind != "sibling" &&
                (fromAnimal || !Social.Any(type => type.Kind == kind)))) return false;

            bool symmetric = kind != "parent" && kind != "owner";
            if (links.Any(l => (l.Kind == kind || (IsRomantic(kind) && IsRomantic(l.Kind))) &&
                ((l.From == from && l.To == to) || (symmetric && l.From == to && l.To == from)))) return false;
            if (kind != "parent") return true;
            var seen = new HashSet<string>();
            var stack = new Stack<string>();
            stack.Push(to);
            var children = links.Where(l => l.Kind == "parent").ToLookup(l => l.From, l => l.To);
            while (stack.Count > 0)
            {
                string next = stack.Pop();
                if (next == from) return false;
                if (seen.Add(next))
                    foreach (var child in children[next]) stack.Push(child);
            }
            return true;
        }

    }
}
