using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private sealed partial class ModsPage
        {
            internal void OpenTool(string title)
            {
                tools.PerformClick();
                Application.DoEvents();
                var menu = toolsMenu;
                var item = menu.Items.Cast<ToolStripItem>().Single(i => i.Text == title);
                menu.Close();
                item.PerformClick();
                Application.DoEvents();
            }

            internal void AttachFavorite(ModSearchPage search) { search.Favorite = Favorite; }
        }

        internal void TestExpansion(string folder)
        {
            string photos = Path.Combine(folder, "photos");
            var first = tree.Gallery.First();
            var data = first.Data;
            StudioSmoke.Require(LibraryStore.IsPhoto(data) && Photos.Read(data) != null &&
                Directory.GetFiles(photos).Length == 2, "content addressed images and deduplication");
            string oldKey = library.Trees[1].Revision;
            string unchanged = Path.Combine(path + ".trees", oldKey + ".json");
            var stamp = File.GetLastWriteTimeUtc(unchanged);
            string title = tree.Title;
            Change(() => tree.Title = "Changed");
            StudioSmoke.Require(Storage.ReadLibrary(path).Trees[0].Title == "Changed" &&
                File.GetLastWriteTimeUtc(unchanged) == stamp && !File.ReadAllText(path).Contains("Changed"), "incremental save");
            History(false);
            StudioSmoke.Require(tree.Title == title && tree.Gallery[0].Data == data && redoStack.Last().Length < 10000, "compressed undo without image data");
            History(true);
            StudioSmoke.Require(tree.Title == "Changed", "compressed redo");
            History(false);
            string project = Path.Combine(folder, "test.simslegacy");
            string archive = Path.Combine(folder, "test.simslegacy-backup");
            LibraryStore.Export(project, library, tree);
            LibraryStore.Export(archive, library);
            var elsewhere = Directory.CreateDirectory(Path.Combine(folder, "second")).FullName;
            LibraryStore.Configure(Path.Combine(elsewhere, "library.json"));
            try
            {
                var copy = LibraryStore.ReadProject(project);
                StudioSmoke.Require(copy.Gallery[0].Data == data && LibraryStore.Bytes(data).Length > 50 &&
                    Directory.GetFiles(Path.Combine(elsewhere, "photos")).Length == 1, "portable project contains deduplicated photos");
                var backup = LibraryStore.Load(archive, false);
                StudioSmoke.Require(backup.Trees.Count == 2 && Directory.GetFiles(Path.Combine(elsewhere, "photos")).Length == 2, "portable library backup");
                var legacy = LibraryStore.ReadProject("sample.simslegacy");
                StudioSmoke.Require(!LibraryStore.IsPhoto(legacy.Gallery[0].Data), "old project readable");
                string legacyPath = Path.Combine(elsewhere, "old.json");
                Storage.Write(legacyPath, Storage.Json(new Library { Trees = new List<Dynasty> { legacy } }));
                var loaded = Storage.ReadLibrary(legacyPath);
                LibraryStore.Save(legacyPath, loaded);
                StudioSmoke.Require(File.Exists(legacyPath + ".pre-1.10") && Storage.ReadLibrary(legacyPath).Trees[0].Gallery[0].Data == data, "legacy library migration");
            }
            finally { LibraryStore.Configure(path); }

            var audit = Dynasty.Example();
            audit.Sims[0].GameId = audit.Sims[1].GameId = "42";
            audit.Sims[0].Age = "";
            audit.Links.Add(new Link { Kind = "sibling", From = audit.Sims[0].Id, To = audit.Sims[2].Id });
            StudioSmoke.Require(TreeAudit.Check(audit, library).Count() >= 4, "duplicates, missing fields, conflicting relationship");
            TestGameCopies(folder);
            TestTools(folder);
        }

        private static void TestGameCopies(string folder)
        {
            string vault = Path.Combine(folder, "vault");
            string saves = Directory.CreateDirectory(Path.Combine(folder, "saves")).FullName;
            string name = "Slot_0000000a.save";
            string slot = Path.Combine(saves, name), other = Path.Combine(saves, "Slot_0000000b.save");
            File.WriteAllText(slot, "old");
            File.WriteAllText(other, "keep");
            StudioSmoke.Require(GameBackup.CopySlots(vault, saves) == 2, "copy all slots");
            File.WriteAllText(slot, "new");
            var copy = GameBackup.List(vault, null, false).Single(c => c.Slot == name);
            copy.Restore(vault, saves);
            StudioSmoke.Require(File.ReadAllText(slot) == "old" && File.ReadAllText(other) == "keep" &&
                GameBackup.List(vault, null, false).Count() == 3, "restore a single slot with safety copy");
            File.WriteAllText(Path.Combine(copy.Folder, "data", name), "bad");
            bool blocked = false;
            try { copy.Restore(vault, saves); } catch (InvalidDataException) { blocked = true; }
            StudioSmoke.Require(blocked && File.ReadAllText(slot) == "old", "reject corrupt slot");
            var root = Directory.CreateDirectory(Path.Combine(folder, "copyMods")).FullName;
            string original = Path.Combine(root, "A.package");
            File.WriteAllText(original, "a");
            var mods = GameBackup.Create(vault, root, null);
            File.Move(original, original + ".disabled");
            File.WriteAllText(Path.Combine(root, "extra.package"), "b");
            mods.Restore(vault, root);
            StudioSmoke.Require(Directory.GetFiles(root).Single() == original &&
                GameBackup.List(vault, root, true).Count() == 2, "restore exact Mods set with safety copy");
            mods.Files.Add(@"..\outside", "invalid");
            blocked = false;
            try { mods.Restore(vault, root); } catch (InvalidDataException) { blocked = true; }
            StudioSmoke.Require(blocked && File.Exists(original), "reject traversal before replacement");
        }

        private static void Resource(string file, uint type, ulong id, byte[] payload)
        {
            using (var stream = File.Create(file))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(0x46504244);
                writer.Write(2);
                stream.Position = 36;
                writer.Write(1);
                writer.Write(96 + payload.Length);
                writer.Write(32);
                stream.Position = 96;
                writer.Write(payload);
                writer.Write(0);
                writer.Write(type);
                writer.Write(0);
                writer.Write((uint)(id >> 32));
                writer.Write((uint)id);
                writer.Write(96);
                writer.Write(payload.Length);
                writer.Write(payload.Length);
            }
        }

        private static void TestTools(string folder)
        {
            string root = Directory.CreateDirectory(Path.Combine(folder, "tools")).FullName;
            var settings = new ModSettings { Root = root };
            string slot = Path.Combine(folder, "parts.save");
            ulong id = 0xabcdef0123456789;
            byte[] sim = new byte[] { 8, 77, 170, 1, 16, 10, 14, 8, 3, 42, 10, 10, 8 }.Concat(BitConverter.GetBytes(id)).ToArray();
            Resource(slot, 13, 1, new byte[] { 50, (byte)sim.Length }.Concat(sim).ToArray());
            string dress = Path.Combine(root, "[A] Dress.package");
            Resource(dress, 0x034aeecb, id, new byte[100]);
            Resource(Path.Combine(root, "Other.package"), 0x034aeecb, id, new byte[100]);
            Resource(Path.Combine(root, "Ignore.package"), 0x319e4f1d, id, new byte[100]);
            var catalog = ModCatalog.Scan(root, settings);
            var matches = ModTools.Matches(catalog, ModTools.ReadParts(slot, 77));
            StudioSmoke.Require(matches.Count == 2 && matches.Values.All(s => s.Contains("(?)")), "match packed 64-bit outfit parts only to CASP, flag ambiguity");
            bool missingSim = false;
            try { ModTools.ReadParts(slot, 78); } catch (InvalidDataException) { missingSim = true; }
            StudioSmoke.Require(missingSim, "never substitute another Sim");
            var mod = catalog.Files.Single(m => m.PathOnDisk == dress);
            settings.Metadata[settings.Id(mod)] = new ModInfo { Requires = "Other.package; Missing.ts4script" };
            StudioSmoke.Require(ModTools.Dependencies(catalog, settings).Single().Contains("Missing"), "declared dependency");
            mod.Modules = new[] { "unique/module" };
            StudioSmoke.Require(ModTools.Analyze("TypeError: test\nFile \"C:\\Mods\\unique\\module.py\", line 10", catalog)
                .Any(l => l.Contains("Dress")), "traceback module hint");
            settings.Log.Observe(catalog, settings);
            settings.Log.SetPatch("1.2");
            settings.Log.Reviewed[mod.Relative] = ModLog.Stamp(mod);
            StudioSmoke.Require(!settings.Log.Pending(mod), "review tracked by file");
            settings.Log.SetPatch("1.3");
            StudioSmoke.Require(settings.Log.Pending(mod), "patch reset");
            var profile = ModProfile.Capture(catalog, "one", slot);
            ModMoves.Apply(catalog, catalog.Files.Take(2), ModAction.Toggle);
            catalog = ModCatalog.Scan(root, settings);
            List<string> missing;
            var changes = profile.Changes(catalog, out missing);
            StudioSmoke.Require(changes.Count == 2 && missing.Count == 0, "bulk toggle and profile plan");
            ModMoves.Apply(catalog, changes, ModAction.Toggle);
            catalog = ModCatalog.Scan(root, settings);
            settings.Log.Observe(catalog, settings);
            StudioSmoke.Require(settings.Log.History.Count == 3 && catalog.Files.All(m => m.Active), "toggles do not count as installations");
            mod = catalog.Files.Single(m => m.PathOnDisk == dress);
            var plan = ModTools.Organize(catalog, new[] { mod }, true);
            Directory.CreateDirectory(Path.GetDirectoryName(plan[dress]));
            try { ModMoves.Execute(plan, () => { throw new IOException("rollback"); }); } catch (IOException) { }
            StudioSmoke.Require(File.Exists(dress) && !File.Exists(plan[dress]), "organizer rollback");
            ModMoves.Execute(plan, null);
            StudioSmoke.Require(File.Exists(Path.Combine(root, "A", Path.GetFileName(dress))), "organize by author");
        }
    }
}
