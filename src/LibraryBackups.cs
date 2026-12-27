using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SimsLegacy
{
    internal sealed class LibraryBackups
    {
        internal const string Extension = ".simslegacy-backup";
        private const string StampFormat = "yyyyMMdd-HHmmssfff";
        private static readonly Regex BackupName = new Regex(
            @"\A(\d{8}-\d{9})-[a-f0-9]{32}-(daily|manual|import|delete|restore)\.simslegacy-backup\z");
        private readonly string folder;

        internal LibraryBackups(string libraryPath)
        {
            folder = Path.Combine(Path.GetDirectoryName(libraryPath), "backups");
        }

        internal sealed class Copy
        {
            internal readonly string Path, Kind;
            internal readonly DateTime Created;

            internal Copy(string path, string kind, DateTime created)
            {
                Path = path; Kind = kind; Created = created;
            }

            public override string ToString()
            {
                string label;
                switch (Kind)
                {
                    case "daily": label = "Ежедневная"; break;
                    case "manual": label = "Ручная"; break;
                    case "import": label = "Перед импортом"; break;
                    case "delete": label = "Перед удалением династии"; break;
                    default: label = "Перед восстановлением"; break;
                }
                return Created.ToString("dd.MM.yyyy  HH:mm:ss", CultureInfo.InvariantCulture) + "  ·  " + label;
            }
        }

        internal Copy[] List()
        {
            if (!Directory.Exists(folder)) return new Copy[0];
            var copies = new List<Copy>();
            foreach (string file in Directory.EnumerateFiles(folder, "*" + Extension))
            {
                var name = BackupName.Match(Path.GetFileName(file));
                DateTime created;
                if (name.Success && DateTime.TryParseExact(name.Groups[1].Value, StampFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out created)) copies.Add(new Copy(file, name.Groups[2].Value, created));
            }
            return copies.OrderByDescending(copy => copy.Created).ToArray();
        }

        internal void CreateDaily(DateTime now, Library snapshot)
        {
            if (!List().Any(copy => copy.Kind == "daily" && copy.Created.Date == now.Date))
                Create("daily", snapshot, now);
        }

        internal void Create(string kind, Library snapshot)
        {
            Create(kind, snapshot, DateTime.Now);
        }

        private void Create(string kind, Library snapshot, DateTime now)
        {
            Directory.CreateDirectory(folder);
            string name = now.ToString(StampFormat, CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + "-" + kind;
            LibraryStore.Export(Path.Combine(folder, name + Extension), snapshot);
            if (kind == "manual") return;
            try
            {
                bool daily = kind == "daily";
                foreach (var old in List().Where(copy => copy.Kind != "manual" && (copy.Kind == "daily") == daily).Skip(daily ? 7 : 10))
                    File.Delete(old.Path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static class CardTrash
    {
        internal static void Delete(Dynasty tree, Sim sim)
        {
            tree.DeletedCards.Add(new DeletedCard { Card = sim, DeletedAtUtc = DateTime.UtcNow,
                Links = tree.Links.Where(link => Family.Touches(link, sim.Id)).ToList() });
            tree.Sims.Remove(sim);
            tree.Links.RemoveAll(link => Family.Touches(link, sim.Id));
            foreach (var participant in tree.Chronicle.SelectMany(entry => entry.Participants).Where(p => p.SimId == sim.Id))
                participant.Name = sim.Name;
        }

        internal static bool HasLiveCopy(Dynasty tree, DeletedCard deleted)
        {
            var card = deleted.Card;
            return tree.Sims.Any(sim => sim.Id == card.Id || (!String.IsNullOrWhiteSpace(card.GameId) &&
                sim.GameId == card.GameId && sim.IsAnimal() == card.IsAnimal()));
        }

        internal static int Restore(Dynasty tree, DeletedCard deleted)
        {
            tree.DeletedCards.Remove(deleted);
            tree.Sims.Add(deleted.Card);
            var members = Family.Members(tree.Sims);
            var pending = tree.DeletedCards.ToDictionary(item => item.Card.Id);
            int restored = 0;
            foreach (var link in deleted.Links)
            {
                if (Family.CanLink(tree.Links, link.From, link.To, link.Kind, members))
                {
                    tree.Links.Add(link);
                    restored++;
                }
                else
                {
                    DeletedCard other;
                    if (pending.TryGetValue(Family.Other(link, deleted.Card.Id), out other) &&
                        !other.Links.Any(existing => existing.From == link.From && existing.To == link.To && existing.Kind == link.Kind))
                        other.Links.Add(link);
                }
            }
            return restored;
        }
    }
}
