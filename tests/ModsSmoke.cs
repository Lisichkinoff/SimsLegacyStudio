using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private static void PackageFixture(string path, uint group, byte value, byte[] png)
        {
            using (var stream = File.Create(path))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(0x46504244);
                writer.Write(2);
                stream.Position = 36;
                writer.Write(2);
                writer.Write(97 + png.Length);
                writer.Write(60);
                stream.Position = 96;
                writer.Write(value);
                writer.Write(png);
                writer.Write(6);
                writer.Write(group);
                writer.Write(10);
                foreach (uint type in new uint[] { 13, 0x3c1af1f2 })
                {
                    uint size = type == 13 ? 1u : (uint)png.Length;
                    writer.Write(type);
                    writer.Write(1234);
                    writer.Write(type == 13 ? 96 : 97);
                    writer.Write(size | 0x80000000);
                    writer.Write(size);
                    writer.Write(0x10000);
                }
            }
        }

        private void WaitForMods()
        {
            var limit = DateTime.UtcNow.AddSeconds(8);
            do
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            while (activePage != null && activePage.Busy && DateTime.UtcNow < limit);
            Application.DoEvents();
            StudioSmoke.Require(activePage is ModsPage, "mod manager ready " + activePage.Text);
        }

        private void TestMods(string folder)
        {
            var root = Directory.CreateDirectory(Path.Combine(folder, "Mods")).FullName;
            var nested = Directory.CreateDirectory(Path.Combine(root, "CC")).FullName;
            var settings = new ModSettings { Root = root };
            string file = Path.Combine(root, "[Лена] Hair.package");
            byte[] png;
            using (var memory = new MemoryStream())
            using (var bitmap = new Bitmap(Photos.Portrait(tree.Sims[0])))
            {
                bitmap.Save(memory, ImageFormat.Png);
                png = memory.ToArray();
            }
            PackageFixture(file, 3, 5, png);
            File.Copy(file, Path.Combine(nested, "Копия.package"));
            PackageFixture(Path.Combine(root, "Автор_Dress.package"), 3, 6, png);
            PackageFixture(Path.Combine(nested, "Table.package"), 4, 5, png);
            File.WriteAllBytes(Path.Combine(nested, "Table.preview.png"), png);
            File.WriteAllText(Path.Combine(root, "Broken.package.disabled"), "broken");
            foreach (string name in new[] { "mc_cmd_center", "Second" })
                using (var zip = new ZipArchive(File.Create(Path.Combine(root, name + ".ts4script")), ZipArchiveMode.Create))
                    using (var writer = new StreamWriter(zip.CreateEntry("common/module.pyc").Open())) writer.Write(name);
            var catalog = ModCatalog.Scan(root, settings);
            Func<string, ModFile> get = n => catalog.Files.Single(m => m.Name == n);
            var hair = get(Path.GetFileName(file));
            var cas = new byte[100];
            cas[0] = 51;
            cas[31] = 2;
            cas[59] = 1;
            cas[86] = 2;
            StudioSmoke.Require(ModCatalog.BodyCategory(cas) == "Причёски", "CASP hair with exclusion and tag lists");
            cas[86] = 6;
            StudioSmoke.Require(ModCatalog.BodyCategory(cas) == "Одежда", "CASP clothes");
            StudioSmoke.Require(SavePackage.ReadGameData(file, FileShare.Read).Single()[0] == 5, "save DBPF index with shared fields");
            StudioSmoke.Require(hair.Author == "Лена" && hair.Category == "Причёски" && hair.Copies.Count == 2 &&
                hair.Conflicts.Single().Name.Contains("Dress") && get("Table.package").Conflicts.Count == 0, "package identity, duplicates and TGI conflicts");
            using (var bitmap = hair.Preview(0))
            using (var side = get("Table.package").Preview(0))
                StudioSmoke.Require(bitmap != null && side != null && get("Table.package").PictureCount == 2, "embedded and external previews");
            StudioSmoke.Require(get("Broken.package").Warning != null && get("Second.ts4script").Conflicts.Single().Name == "mc_cmd_center.ts4script", "broken package and script conflict");
            ModMoves.Apply(catalog, new[] { hair }, ModAction.Toggle);
            catalog = ModCatalog.Scan(root, settings);
            ModMoves.Apply(catalog, new[] { get(hair.Name) }, ModAction.Trash);
            catalog = ModCatalog.Scan(root, settings);
            StudioSmoke.Require(get(hair.Name).Trashed && get(hair.Name).Disabled, "disabled item in trash");
            ModMoves.Apply(catalog, new[] { get(hair.Name) }, ModAction.Trash);
            catalog = ModCatalog.Scan(root, settings);
            File.WriteAllText(file, "collision");
            bool collision = false;
            try { ModMoves.Apply(catalog, new[] { get(hair.Name) }, ModAction.Toggle); }
            catch (IOException) { collision = true; }
            StudioSmoke.Require(collision && File.ReadAllText(file) == "collision" && File.Exists(file + ".disabled"), "no overwrite on restore");
            File.Move(file, Path.Combine(root, "collision.txt"));
            ModMoves.Apply(catalog, new[] { get(hair.Name) }, ModAction.Toggle);
            catalog = ModCatalog.Scan(root, settings);
            var step = ModTrial.Start(catalog);
            while (step.Candidates.Count > 1)
            {
                ModMoves.Apply(catalog, step.Changes(catalog), ModAction.Trial);
                catalog = ModCatalog.Scan(root, settings);
                step = Storage.Parse<ModTrial>(Storage.Json(step));
                StudioSmoke.Require(!step.Changes(catalog).Any(), "trial survives restart");
                step = step.Next(get("Second.ts4script").Active);
            }
            ModMoves.Apply(catalog, catalog.Files.Where(m => m.Testing), ModAction.Trial);
            catalog = ModCatalog.Scan(root, settings);
            StudioSmoke.Require(step.Candidates.Single() == "Second.ts4script" && catalog.Files.Count(m => m.Active) == 6 &&
                get("Broken.package").Disabled, "50/50 isolates one file, restores only previously enabled files");

            var info = settings.Get(get("mc_cmd_center.ts4script"));
            info.Latest = ModOnline.VersionFrom(info.Source, "MC Command Center 2026.1.0");
            info.Installed = "2025.9.9";
            StudioSmoke.Require(info.Update == "Доступна 2026.1.0" &&
                ModOnline.VersionFrom("user/mod", "{\"tag_name\":\"v2.0\"}") == "v2.0" && !ModOnline.ValidSource("../mod"), "release sources and version comparison");
            settings.Metadata[settings.Id(get("mc_cmd_center.ts4script"))] = info;
            Storage.Write(Path.Combine(folder, "mods.json"), Storage.Json(settings));
            StudioSmoke.Require(ModOnline.SearchUrl(2, "шляпа & шарф").Contains("%26") &&
                ModOnline.Term("Мод на причёски") == "hair" && ModOnline.Term("Черты характера") == "trait" &&
                ModOnline.Term("Luna Dress") == "Luna Dress", "Russian search terms and URL encoding");
            StudioSmoke.Require(!ModOnline.IsPreview("file:///C:/test") && !ModOnline.IsPreview("https://sims4updates.net.invalid/wp-content/uploads/a.jpg")
                && ModOnline.IsPreview("https://www.thesimsresource.com/scaled/1/1.jpg"), "only known image origins");
            ClientSize = new Size(1340, 800);
            ClickPage(rail, "Моды");
            WaitForMods();
            var grid = Descendants(activePage).OfType<DataGridView>().Single();
            StudioSmoke.Require(grid.RowCount == 7, "mod manager lists all files");
            Snapshot("mods");
            var manager = (ModsPage)activePage;
            manager.OpenTool("Профили модов…");
            Descendants(activePage).OfType<TextBox>().Single().Text = "Семья";
            ClickPage(activePage, "Сохранить текущий набор");
            StudioSmoke.Require(ModSettings.Load(Path.Combine(folder, "mods.json")).Profiles.Single().Enabled.Count == 6, "profile saved through tools menu");
            ClickPage(activePage, "Отмена");
            manager.OpenTool("Проверить зависимости…");
            StudioSmoke.Require(activePage.Text == "Зависимости", "dependency report");
            ClickPage(activePage, "Закрыть");
            ClickPage(activePage, "CC-галерея");
            StudioSmoke.Require(Descendants(activePage).OfType<PictureBox>().Count() == 5, "CC gallery tiles");
            Snapshot("cc");
            ClickPage(activePage, "Назад");
            grid.Rows[1].Selected = true;
            ClickPage(activePage, "Группа · 2");
            StudioSmoke.Require(activePage.Text == "Групповая операция", "multi-selection UI");
            ClickPage(activePage, "Отмена");
            var filter = Descendants(activePage).OfType<AppChoice>().Single(a => a.AccessibleName == "Фильтр");
            filter.SelectedIndex = 4;
            ClientSize = new Size(1050, 620);
            Snapshot("mods-small");
            StudioSmoke.Require(grid.RowCount == 2, "duplicate filter");
            ClickPage(activePage, "Отключить");
            WaitForMods();
            ClickPage(activePage, "Включить");
            WaitForMods();
            ClickPage(activePage, "Карточка");
            Descendants(activePage).OfType<TextBox>().Single(t => t.AccessibleName == "Автор").Text = "Проверка";
            ClickPage(activePage, "Сохранить");
            WaitForMods();
            StudioSmoke.Require(ModSettings.Load(Path.Combine(folder, "mods.json")).Metadata.Values.Any(m => m.Author == "Проверка"),
                "manual author survives scan and reload");
            ClickPage(activePage, "В корзину");
            ClickPage(activePage, "Да");
            WaitForMods();
            filter.SelectedIndex = 8;
            Snapshot("mod-trash");
            StudioSmoke.Require(grid.RowCount == 1, "trash filter, rows " + grid.RowCount);
            ClickPage(activePage, "Восстановить");
            WaitForMods();
            filter.SelectedIndex = 0;
            Snapshot("after-restore");
            StudioSmoke.Require(grid.RowCount == 7, "restore from trash UI " + grid.RowCount);
            ClickPage(activePage, "Найти моды");
            Snapshot("mod-search");
            ClickPage(activePage, "Назад");
            TestSearch();
            manager.OpenTool("Избранное…");
            var favoriteList = Descendants(activePage).OfType<AppList>().Single();
            favoriteList.SelectedIndex = 0;
            ClickPage(activePage, "Убрать из избранного");
            StudioSmoke.Require(favoriteList.Items.Count == 0, "favorite removed from manager");
            ClickPage(activePage, "Закрыть");
            ClickPage(activePage, "Обновления");
            ClickPage(activePage, "Закрыть");
            ClickPage(activePage, "Помощник 50/50");
            ClickPage(activePage, "Начать");
            WaitForNotice("Набор готов");
            ClickPage(activePage, "Закрыть");
            ClickPage(activePage, "Продолжить тест");
            Descendants(activePage).OfType<AppChoice>().Single().SelectedIndex = 2;
            ClickPage(activePage, "Применить");
            WaitForMods();
            StudioSmoke.Require(!Directory.GetFiles(root, "*.sls-test", SearchOption.AllDirectories).Any(), "cancel trial UI");
            ClickPage(activePage, "Назад");
            ClientSize = new Size(1250, 720);
        }

        private void TestSearch()
        {
            string mts = @"<li class=""smol-card-component""><a href='/d/123/career.html' title="""">New career</a>
                <span class=""downloadcreatorname""><strong>Example</strong></span><p class=""downloadPreview"">Details</p></li>";
            var item = ModOnline.Parse(1, "career", mts + mts).Single();
            StudioSmoke.Require(item.Title == "New career" && item.Author == "Example" && item.Description == "Details",
                "deduplicated Mod The Sims cards");
            string tsr = @"<div data-item=""{&quot;game&quot;:&quot;sims4&quot;,&quot;ID&quot;:&quot;42&quot;,&quot;PrimaryCategory&quot;:&quot;sims4-hair&quot;,
                &quot;title&quot;:&quot;Evening Hair&quot;,&quot;creatorName&quot;:&quot;Studio&quot;,&quot;title_urlVersion&quot;:&quot;evening-hair&quot;}"">";
            var style = ModOnline.Parse(2, "hair", tsr).Single();
            StudioSmoke.Require(style.Url.EndsWith("/id/42/") && style.Author == "Studio" &&
                !ModOnline.Parse(2, "hair", tsr.Replace("sims4", "sims3")).Any(), "The Sims Resource limits results to TS4");
            var data = Storage.Json(new[] { "Evening Hair by Studio at TSR", "Chair", "Hair 2", "Hair 3", "Hair 4",
                "Hair 5", "Hair 6", "Hair 7" }.Select((title, i) => new { title = new { rendered = title },
                link = "https://sims4updates.net/items/item-" + i + "/", content = new { rendered = "<p>A &amp; B</p>" } }).ToArray());
            var posts = ModOnline.Parse(3, "hair", data);
            StudioSmoke.Require(posts.Count == 7 && posts.All(p => p.Description == "A & B") &&
                new ModOnline.SearchIndex().Add(posts.Concat(new[] { style }), "hair").Count == 7, "exclude unrelated items and merge mirror listings");
            StudioSmoke.Require(ModOnline.SearchUrl(1, "hair").EndsWith("&p=1") && ModOnline.SearchUrl(1, "hair", 8).EndsWith("&p=8") &&
                ModOnline.SearchUrl(2, "hair", 8).EndsWith("/hair/page/8/") && ModOnline.SearchUrl(3, "hair", 8).EndsWith("&page=8"),
                "provider-specific page requests");
            var headers = new System.Net.WebHeaderCollection { { "X-WP-TotalPages", "2" } };
            StudioSmoke.Require(ModOnline.HasNext(1, 1, "<strong>Page 1 of 12</strong>", headers) &&
                !ModOnline.HasNext(1, 12, "<strong>Page 12 of 12</strong>", headers) &&
                ModOnline.HasNext(2, 2, "var currentPage = 2; var totalPages = 530;", headers) &&
                !ModOnline.HasNext(2, 530, "var currentPage = 530; var totalPages = 530;", headers) &&
                ModOnline.HasNext(3, 1, "[]", headers) && !ModOnline.HasNext(3, 2, "[]", headers), "catalog pagination boundaries");
            var many = String.Concat(Enumerable.Range(1, 50).Select(n => mts.Replace("/123/", "/" + n + "/")));
            StudioSmoke.Require(ModOnline.Parse(1, "career", many).Count == 50, "no local 30-item cap");
            string opened = null;
            int[] calls = new int[4];
            using (var search = new ModSearchPage("причёски", (id, term, number, token) =>
            {
                int count = ++calls[id];
                if (id == 1 && count == 1) throw new IOException("offline");
                if (id == 1 && number == 1) return new ModOnline.SearchBatch(ModOnline.Parse(1, term, mts), false);
                if (id == 2) return new ModOnline.SearchBatch(ModOnline.Parse(2, term, tsr), false);
                if (id == 3 && number == 2 && count == 2)
                {
                    token.WaitHandle.WaitOne(3000);
                    token.ThrowIfCancellationRequested();
                }
                if (number == 3)
                    return new ModOnline.SearchBatch(ModOnline.Parse(3, term, data.Replace("Hair 7", "Hair 8").Replace("item-7", "item-8")), false);
                return new ModOnline.SearchBatch(ModOnline.Parse(3, term, data), true);
            }, url => opened = url))
            {
                ((ModsPage)activePage).AttachFavorite(search);
                search.OpenAsync(this);
                ClickPage(search, "Найти");
                WaitForCatalog(search);
                StudioSmoke.Require(Descendants(search).Any(c => c.Text == "1 из 2+") &&
                    Descendants(search).Any(c => c.Text.Contains("Недоступны Mod The Sims")), "combined search survives offline provider");
                Snapshot("mod-results");
                ClickPage(search, "›");
                Descendants(search).OfType<Button>().Single(c => c.Visible && c.Text == "Hair 7").PerformClick();
                Application.DoEvents();
                StudioSmoke.Require(activePage.Text == "Карточка мода" &&
                    Descendants(activePage).OfType<TextBox>().Any(c => c.Text == "A & B"), "open second page result in app");
                ClickPage(activePage, "В избранное");
                StudioSmoke.Require(ModSettings.Load(Path.Combine(Path.GetDirectoryName(path), "mods.json")).Favorites.Single().Title == "Hair 7", "favorite saved from search");
                Snapshot("mod-detail");
                StudioSmoke.Require(opened == null, "viewing a mod keeps the browser closed");
                ClickPage(activePage, "Открыть на сайте");
                StudioSmoke.Require(opened == "https://sims4updates.net/items/item-7/" && activePage.Text == "Карточка мода",
                    "open the selected listing URL and keep its card visible");
                ClickPage(activePage, "Назад");
                StudioSmoke.Require(activePage == search && Descendants(search).Any(c => c.Text == "2 из 2+"), "retain results after viewing mod");
                ClickPage(search, "Ещё моды");
                ClickPage(search, "Остановить");
                WaitForCatalog(search);
                StudioSmoke.Require(Descendants(search).Any(c => c.Text == "2 из 2+") && Descendants(search).Any(c => c.Text == "Hair 7"),
                    "cancel leaves the current page and catalog cursors intact");
                ClickPage(search, "›");
                WaitForCatalog(search);
                StudioSmoke.Require(Descendants(search).Any(c => c.Text == "3 из 3+") && Descendants(search).Any(c => c.Text == "New career")
                    && calls[2] == 1 && calls[3] == 3, "retry failed catalog, skip exhausted sources and deduplicate old results");
                ClickPage(search, "Ещё моды");
                WaitForCatalog(search);
                StudioSmoke.Require(Descendants(search).Any(c => c.Text == "4 из 4") && Descendants(search).Any(c => c.Text == "Hair 8") &&
                    !Descendants(search).Any(c => c.Visible && c.Text == "Ещё моды") &&
                    !Descendants(search).Single(c => c.Text == "›").Enabled, "stop at the last available result");
                ClickPage(search, "‹");
                ClickPage(search, "‹");
                StudioSmoke.Require(Descendants(search).Any(c => c.Text == "Hair 7") && calls[3] == 4, "older pages retain their ordering without new requests");
                ClickPage(search, "Найти");
                WaitForCatalog(search);
                StudioSmoke.Require(Descendants(search).Any(c => c.Text == "1 из 2+") && calls[2] == 2, "new search resets pagination");
                ClickPage(search, "Назад");
            }
        }

        private static void WaitForCatalog(Control search)
        {
            var end = DateTime.UtcNow.AddSeconds(5);
            while (Descendants(search).Any(c => c.Text == "Остановить"))
            {
                if (DateTime.UtcNow >= end) throw new TimeoutException("catalog search");
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
        }

        private void WaitForNotice(string heading)
        {
            var end = DateTime.UtcNow.AddSeconds(6);
            while (activePage.Text != heading && DateTime.UtcNow < end)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            StudioSmoke.Require(activePage.Text == heading, "trial status " + activePage.Text);
        }
    }
}
