using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal static class StudioSmoke
    {
        internal static void Require(bool result, string test)
        {
            if (!result) throw new Exception(test);
            Console.WriteLine("OK " + test);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Directory.SetCurrentDirectory(args[0]);
                var old = Storage.Parse<Dynasty>("{\"Title\":\"Old\",\"Sims\":[],\"Links\":[]}");
                Storage.Validate(old);
                Require(old.Gallery.Count == 0, "legacy JSON");
                var tree = Dynasty.Example();
                var catalog = new PhotoCatalog(tree);
                Require(catalog.Items.Count == 8 && catalog.Items[6].Generation == 3, "portraits and levels");
                var photos = catalog.Items;
                var first = photos[2].Copy();
                first.Pins.Add(new PhotoPin { SimId = first.People.Single(), X = 0.4f, Y = 0.55f });
                first.Albums.Add("Лето");
                tree.Gallery.Add(first);
                tree.Chronicle.Add(new ChronicleEntry { Title = "Открытие мастерской", Category = "Карьера", Generation = 2,
                    Description = "Эмма закончила первый портрет. Семья собралась в мастерской, чтобы его увидеть.",
                    Date = "2024-07-14", Screenshot = first.Data, Participants = new List<ChronicleParticipant> {
                        new ChronicleParticipant { SimId = tree.Sims[2].Id, Name = "Эмма" } } });
                tree.Chronicle.Add(new ChronicleEntry { Title = "Новый дом", Category = "Переезд", Generation = 1,
                    Description = "У реки зацвели яблони.", Date = "2001-05-01" });
                Storage.Write("sample.simslegacy", Storage.Json(tree.ForExport()));
                var copy = Storage.Parse<Dynasty>(File.ReadAllText("sample.simslegacy"));
                Storage.Validate(copy);
                var merged = new PhotoCatalog(copy);
                Require(merged.Items.Count == 8 && merged.Sources[first.Data].Count == 3, "group duplicate sources");
                Require(copy.Gallery.Single().Albums.Single() == "Лето" && copy.Gallery.Single().Names(copy) == first.Title, "tags and albums");
                var pin = copy.Gallery.Single().Pins.Single();
                Require(pin.X == 0.4f && pin.Y == 0.55f && pin.SimId == copy.Sims[2].Id, "pin coordinates in .simslegacy");
                copy.Sims[2].Name = "Эмма Рид";
                Require(copy.Gallery.Single().Names(copy) == "Эмма Рид", "renamed character");
                copy.Sims[2].Name = first.Title;
                var folder = Directory.CreateDirectory("run-" + Guid.NewGuid().ToString("N").Substring(0, 8)).FullName;
                File.WriteAllBytes(Path.Combine(folder, "1.jpg"), Convert.FromBase64String(photos[0].Data));
                File.WriteAllBytes(Path.Combine(folder, "2.jpg"), Convert.FromBase64String(photos[0].Data));
                Require(ScreenshotWatch.Duplicates(folder).Count() == 1, "identical files with different names");
                var library = new Library { Trees = new List<Dynasty> { tree, old }, Active = tree.Id,
                    Screenshots = new ScreenshotWatch { Folder = folder, TreeId = old.Id, Generation = 7,
                        Seen = ScreenshotWatch.Files(folder).Select(ScreenshotWatch.Stamp).ToList() } };
                string path = Path.Combine(folder, "test.json");
                using (var window = new MainWindow(library, path, false))
                {
                    window.TestStudio(folder, photos[1].Data, old);
                    window.TestExpansion(folder);
                    // Keep the WinForms synchronization context between asynchronous UI actions.
                    using (var context = new ApplicationContext())
                    {
                        Exception failure = null;
                        Control.CheckForIllegalCrossThreadCalls = true;
                        window.BeginInvoke(new Action(() =>
                        {
                            try { window.TestPages(folder); }
                            catch (Exception ex) { failure = ex; }
                            finally { context.ExitThread(); }
                        }));
                        Application.Run(context);
                        if (failure != null) throw failure;
                    }
                }
                Require(Storage.ReadLibrary(path).Trees[1].Gallery.Single().Generation == 7, "auto-import survives save");
                FamilyBook.Save("book.pdf", copy);
                try
                {
                    FamilyBook.Save("book.pdf", copy, new List<StudioPhoto> { new StudioPhoto { Data = "invalid" } });
                    throw new Exception("Invalid photo accepted");
                }
                catch (InvalidDataException) { Require(new FileInfo("book.pdf").Length > 10000, "failed export preserves previous PDF"); }
                FamilyBook.Save("album.pdf", copy, photos.Take(5).ToList(), "Лето в Виллоу Крик");
                copy.Sims[0].Bio = String.Concat(Enumerable.Repeat("Однажды летом Агата увидела в саду лису. ", 330)) + "Конец рассказа.";
                FamilyBook.Save("long.pdf", copy);
                Require(File.ReadAllText("book.pdf").StartsWith("%PDF-1.4"), "book, album and long text");
                string[] speakers = { "Агата", "Томас", "Эмма", "Лукас" };
                string[] words = { "Ты помнишь наш первый дом?", "Ещё бы! У самой реки.", "Я хочу написать его маслом.", "Пойдём, я покажу тебе дорогу!" };
                for (int i = 0; i < 5; i++)
                {
                    using (var art = StudioArtwork.Render(photos.Take(i == 4 || i == 0 ? 4 : 1).ToList(), i, "Дом у реки", "Виллоу Крик", speakers, words))
                    {
                        Require(art.Height == new[] { 1800, 1080, 1350, 1920, 1620 }[i], "layout " + i);
                        using (var preview = new Bitmap(art, 500, art.Height * 500 / art.Width))
                            preview.Save("layout" + i + ".png", ImageFormat.Png);
                    }
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }

    internal sealed partial class MainWindow
    {
        private static IEnumerable<Control> Descendants(Control root)
        {
            foreach (Control child in root.Controls)
            {
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }

        private void Snapshot(string file)
        {
            using (var bitmap = new Bitmap(Width, Height))
            {
                DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
                bitmap.Save(file + ".png", ImageFormat.Png);
            }
        }

        private void ClickPage(Control parent, string title)
        {
            var button = Descendants(parent).OfType<ActionButton>().FirstOrDefault(c => c.Text == title);
            if (button == null) throw new Exception("Missing button " + title + " in " + parent.Text);
            button.PerformClick();
            Application.DoEvents();
        }

        internal void TestPages(string folder)
        {
            using (var host = new Panel { Size = new Size(1400, 900) })
            {
                TopLevel = false;
                host.Controls.Add(this);
                host.CreateControl();
                Visible = true;
                Application.DoEvents();
                Navigate("home");
                Snapshot("home");
                ClientSize = new Size(1050, 620);
                Snapshot("home-small");
                ClickPage(alternative, "Продолжить");
                StudioSmoke.Require(page == "tree", "dashboard opens active tree");
                TestMods(folder);
                ClickPage(rail, "Главная");
                status.Text = "Изменения сохраняются автоматически";
                Snapshot("overview");
                ClickPage(rail, "Семейное древо");
                ClickPage(rail, "Настройки");
                StudioSmoke.Require(activePage.Parent == this && activePage.Text == "Настройки" && !workspace.Visible && !CanApplyAutoImport(), "settings in main window");
                Snapshot("settings");
                ClickPage(rail, "Оформление");
                var style = activePage;
                var layout = Descendants(style).OfType<AppChoice>().Single();
                layout.SelectedIndex = 2;
                ClickPage(style, "Свой цвет");
                StudioSmoke.Require(activePage.Text == "Цвет фона" && !style.Visible, "nested palette");
                var input = Descendants(activePage).OfType<TextBox>().Single();
                input.Text = "oops";
                ClickPage(activePage, "Сохранить");
                StudioSmoke.Require(!input.Visible && activePage.Parent == this, "inline validation");
                ClickPage(activePage, "Закрыть");
                input.Text = "#123456";
                ClickPage(activePage, "Сохранить");
                StudioSmoke.Require(activePage == style && layout.SelectedIndex == 2, "draft retained after return");
                Snapshot("appearance");
                ClickPage(style, "Сохранить");
                StudioSmoke.Require(activePage == null && workspace.Visible && tree.Layout == 2 && tree.Background == "#123456", "save appearance");
                ClickPage(rail, "Настройки");
                Descendants(activePage).OfType<AppChoice>().Single().SelectedIndex = 1;
                ClickPage(activePage, "Сохранить");
                StudioSmoke.Require(Theme.Dark && activePage == null, "theme applied");
                ClickPage(rail, "Главная");
                ClickPage(rail, "Настройки");
                foreach (var check in Descendants(activePage).OfType<AppCheckBox>().Take(3)) check.Checked = true;
                Descendants(activePage).OfType<TrackBar>().Single().Value = 11;
                ClickPage(activePage, "Сохранить");
                Snapshot("custom-home");
                StudioSmoke.Require(library.English && library.Lavender && library.CompactMenu && library.UiScale == 110 &&
                    rail.Width < 100 && title.Text.StartsWith("Welcome"), "custom dashboard and language");
                rail.Controls.OfType<ActionButton>().Single(b => b.AccessibleName == "Настройки").PerformClick();
                foreach (var check in Descendants(activePage).OfType<AppCheckBox>().Take(3)) check.Checked = false;
                Descendants(activePage).OfType<TrackBar>().Single().Value = 10;
                ClickPage(activePage, "Сохранить");
                ClickPage(rail, "Семейное древо");
                ClickPage(rail, "Справка");
                ClientSize = new Size(1050, 620);
                Snapshot("help");
                ClickPage(activePage, "Назад");
                Edit(null);
                var editor = activePage;
                StudioSmoke.Require(editor.Text == "Новый сим" && editor.SaveButton.Bottom <= editor.SaveButton.Parent.Height, "editor fits small window");
                using (var picker = new FilePicker { Multiselect = true, PreviewImages = true, InitialDirectory = folder, Filter = "JPG|*.jpg" })
                {
                    var result = picker.OpenAsync(editor);
                    var list = Descendants(picker).OfType<AppList>().Single();
                    list.SelectedIndex = list.Items.Count - 1;
                    StudioSmoke.Require(Descendants(picker).OfType<PictureBox>().Single().Image != null, "preview selected image");
                    Snapshot("preview");
                    for (int i = 0; i < list.Items.Count; i++)
                        if (list.Items[i].ToString().EndsWith(".jpg")) list.SetSelected(i, true);
                    Snapshot("files");
                    ClickPage(picker, "Открыть");
                    StudioSmoke.Require(result.IsCompleted && result.Result == DialogResult.OK && picker.FileNames.Length == 4 && activePage == editor, "multi-select returns to editor");
                }
                ClickPage(editor, "Отмена");
                using (var picker = new FilePicker { FoldersOnly = true, InitialDirectory = folder })
                {
                    var result = picker.OpenAsync(this);
                    ClickPage(picker, "Новая папка");
                    Descendants(activePage).OfType<TextBox>().Single().Text = "Снимки";
                    ClickPage(activePage, "Создать");
                    ClickPage(picker, "Выбрать");
                    StudioSmoke.Require(result.IsCompleted && picker.FileName == Path.Combine(folder, "Снимки") &&
                        Directory.Exists(picker.FileName), "create and choose folder");
                }
                using (var picker = new FilePicker(true) { FileName = "new", DefaultExt = "jpg", AddExtension = true, InitialDirectory = folder, Filter = "JPG|*.jpg" })
                {
                    var result = picker.OpenAsync(this);
                    ClickPage(picker, "Сохранить");
                    ClickPage(activePage, "Нет");
                    StudioSmoke.Require(!result.IsCompleted && activePage == picker, "decline overwrite");
                    ClickPage(picker, "Сохранить");
                    ClickPage(activePage, "Да");
                    StudioSmoke.Require(result.IsCompleted && result.Result == DialogResult.OK && picker.FileName == Path.Combine(folder, "new.jpg"), "confirm overwrite");
                }
                Message key = new Message();
                Relationships(tree.Sims.First());
                var relation = activePage;
                ClickPage(relation, "Создать сима и связать");
                StudioSmoke.Require(activePage != relation && activePage.Text == "Новый сим", "nested sim editor");
                ProcessCmdKey(ref key, Keys.Escape);
                Application.DoEvents();
                StudioSmoke.Require(activePage == relation, "escape restores parent");
                ProcessCmdKey(ref key, Keys.Alt | Keys.Left);
                Application.DoEvents();
                Navigate("studio");
                Compose(new PhotoCatalog(tree).Items.Take(2).ToList());
                var composition = activePage;
                ClickPage(composition, "В PNG");
                ClickPage(activePage, "Отмена");
                StudioSmoke.Require(activePage == composition, "cancel export keeps composition");
                ClickPage(composition, "Отмена");
                var work = StudioWork("Проверка", () => System.Threading.Thread.Sleep(35));
                ProcessCmdKey(ref key, Keys.Escape);
                StudioSmoke.Require(activePage != null && activePage.Busy, "progress stays in workspace");
                var timeout = DateTime.UtcNow.AddSeconds(5);
                while (!work.IsCompleted && DateTime.UtcNow < timeout)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(5);
                }
                StudioSmoke.Require(work.IsCompleted && work.Result, "worker returns to workspace");
                StudioSmoke.Require(activePage == null && Controls.OfType<Dialog>().Count() == 0 && workspace.Visible, "no leaked pages");
                host.Controls.Remove(this);
            }
        }

        internal void TestStudio(string folder, string photo, Dynasty other)
        {
            var handle = Handle;
            ClientSize = new Size(1100, 695);
            Navigate("studio");
            workspace.Controls.Remove(alternative);
            alternative.CreateControl();
            using (var bitmap = new Bitmap(alternative.Width, alternative.Height))
            {
                alternative.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                bitmap.Save("studio.png", ImageFormat.Png);
            }
            var pick = alternative.Controls.OfType<ActionButton>().Single(b => b.Text == "Выбрать все");
            pick.PerformClick();
            StudioSmoke.Require(studioSelection.Count == 8, "select all");
            pick.PerformClick();
            StudioSmoke.Require(studioSelection.Count == 0, "clear selection");
            var gen = alternative.Controls.OfType<AppChoice>().Single(c => c.AccessibleName == "Поколение");
            gen.SelectedIndex = 4;
            pick.PerformClick();
            StudioSmoke.Require(studioSelection.Count == 2, "generation filter");
            workspace.Controls.Add(alternative);
            string input = Path.Combine(folder, "new.jpg");
            File.WriteAllBytes(input, Convert.FromBase64String(photo));
            File.SetLastWriteTimeUtc(input, DateTime.UtcNow.AddSeconds(-10));
            File.Copy(input, Path.Combine(folder, "same.jpg"));
            for (int i = 0; i < 2; i++)
            {
                CheckScreenshots();
                var timeout = DateTime.UtcNow.AddSeconds(12);
                while (checkingScreenshots && DateTime.UtcNow < timeout)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                }
            }
            StudioSmoke.Require(other.Gallery.Count == 1 && tree.Gallery.Count == 1 && library.Screenshots.Seen.Count == 4,
                "baseline, target dynasty, repeated scans, duplicate suppression");
        }
    }
}
