using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private void HomePage()
        {
            var hero = new RoundedPanel(18) { BackColor = Theme.SoftGreen };
            var events = new RoundedPanel(18) { BackColor = Theme.Paper };
            var mods = new RoundedPanel(18) { BackColor = Theme.Paper };
            var photos = new Panel { BackColor = Theme.White };
            alternative.Controls.AddRange(new Control[] { hero, events, mods, photos });
            var family = Ui.Label(tree.Title, 26, Theme.Ink, true);
            family.UseMnemonic = false;
            int pets = tree.Sims.Count(s => s.IsAnimal()), sims = tree.Sims.Count - pets;
            string summary = library.English ? canvas.Generations + " generations   ·   " + sims + " Sims   ·   " + pets + " pets" :
                Plural(canvas.Generations, "поколение", "поколения", "поколений") + "   ·   " +
                Plural(sims, "сим", "сима", "симов") + "   ·   " + Plural(pets, "питомец", "питомца", "питомцев");
            var totals = Ui.Label(summary, 14, Theme.Green, false, true);
            var resume = Ui.Button("Продолжить", "arrow", 153, 38, () => Navigate("tree"), true);
            var play = Ui.Button("Открыть игру", "gem", 155, 38, LaunchGame);
            var create = Ui.Button("Новая династия", "plus", 176, 38, CreateTree);
            hero.Controls.AddRange(new Control[] { family, totals, resume, play, create });
            var faces = tree.Sims.Where(s => !s.IsAnimal()).Take(3).Select(s => new Avatar(s) { Cursor = Cursors.Hand }).ToArray();
            foreach (var face in faces)
            {
                face.Click += (s, e) => OpenMember(face.Sim.Id);
                tips.SetToolTip(face, face.Sim.Name);
                hero.Controls.Add(face);
            }

            var recent = Ui.Button("Последние события", "chronicle", 245, 35, () => Navigate("chronicle"));
            var state = Ui.Button("Состояние модов", "gem", 228, 35, ShowMods);
            var album = Ui.Button("Последние фотографии", "photo", 265, 35, () => Navigate("studio"));
            foreach (var link in new[] { recent, state, album })
            {
                link.AlignLeft = true;
                link.Surface = link == album ? Theme.White : Theme.Paper;
                link.Stroke = Color.Transparent;
                link.Font = Theme.Font(16, FontStyle.Bold);
                link.Location = new Point(5, 5);
                link.HoverSurface = Theme.SoftGreen;
            }
            events.Controls.Add(recent);
            mods.Controls.Add(state);
            photos.Controls.Add(album);
            var audit = Ui.Button("Проверить древо", "check", 170, 32, AuditTree);
            var saves = Ui.Button("Слоты игры", "restore", 140, 32, async () => await GameCopies(this, null));
            photos.Controls.AddRange(new Control[] { audit, saves });

            int line = 0;
            foreach (var entry in tree.Chronicle.OrderByDescending(c => c.Date).Take(3))
            {
                var item = Ui.Button(entry.DisplayDate + "   ·   " + entry.Title, null, 300, 28,
                    () => { chronicleSelection = entry.Id; Navigate("chronicle"); });
                item.AlignLeft = true;
                item.Surface = Theme.Paper;
                item.Stroke = Color.Transparent;
                item.Location = new Point(6, 43 + line++ * 29);
                item.Font = Theme.Font(14);
                events.Controls.Add(item);
            }
            if (line == 0)
            {
                var first = Ui.Button("Добавить событие", "plus", 210, 36, () => EditChronicle(null));
                first.Location = new Point(17, 58);
                events.Controls.Add(first);
            }
            var info = Ui.Label("", 14, Theme.Ink);
            mods.Controls.Add(info);
            try
            {
                var log = ModSettings.Load(Path.Combine(Path.GetDirectoryName(path), "mods.json")).Log;
                info.Text = log.Scanned == null ? Interface.T("Откройте раздел «Моды» для первого сканирования.") :
                    (library.English ? "Installed files  " : "Установлено файлов  ") + log.Installed +
                    (library.English ? "    ·    Updates  " : "    ·    Обновлений  ") + log.Updates + "\n" +
                    (library.English ? "Files with possible conflicts  " : "Файлов с возможными конфликтами  ") + log.Conflicts + "\n" +
                    (library.English ? "Scanned  " : "Сканирование  ") + log.Scanned + (log.Errors == 0 ? "" : "   ·   ⚠ " + log.Errors);
            }
            catch (Exception ex) { info.Text = ex.Message; }

            var images = (tree.RecentPhotos ?? new List<string>()).Take(5).ToList();
            var shown = new HashSet<string>(images);
            if (images.Count < 5)
                images.AddRange(tree.Sims.Where(s => s.Photos.Count == 0).SelectMany(PhotoCatalog.Portraits)
                    .Where(data => shown.Add(LibraryStore.Identity(data))).Take(5 - images.Count));
            var thumbs = new List<RoundedPanel>();
            foreach (string value in images)
            {
                var box = new RoundedPanel(14) { BackColor = Theme.Paper, Cursor = Cursors.Hand };
                box.Paint += (s, e) =>
                {
                    var image = Photos.Read(value);
                    if (image != null && box.Width > 0 && box.Height > 0) Photos.Cover(e.Graphics, image, box.ClientRectangle);
                };
                box.Resize += (s, e) => box.Invalidate();
                box.Click += (s, e) => Editors.ShowPhoto(this, value);
                photos.Controls.Add(box);
                thumbs.Add(box);
            }
            if (images.Count == 0)
            {
                var first = Ui.Button("Добавить фото", "plus", 180, 36, ImportShots);
                first.Location = new Point(7, 48);
                photos.Controls.Add(first);
            }

            Action layout = () =>
            {
                int w = alternative.Width - 32, h = alternative.Height - 32;
                int top = Math.Max(129, Math.Min(179, h * 32 / 100));
                int mid = Math.Max(135, Math.Min(166, h * 31 / 100));
                hero.SetBounds(16, 16, w, top);
                events.SetBounds(16, hero.Bottom + 12, (w - 12) / 2, mid);
                mods.SetBounds(events.Right + 12, events.Top, events.Width, mid);
                photos.SetBounds(16, mods.Bottom + 3, w, h - top - mid - 15);
                int side = Math.Max(1, Math.Min(97, (w - 570) / 3));
                int textWidth = w - 46 - faces.Length * (side + 6);
                family.SetBounds(20, top / 2 - 56, textWidth, 37);
                totals.SetBounds(22, family.Bottom, textWidth, 24);
                resume.Location = new Point(20, totals.Bottom + 10);
                play.Location = new Point(resume.Right + 9, resume.Top);
                create.Location = new Point(play.Right + 9, resume.Top);
                for (int i = 0; i < faces.Length; i++)
                    faces[i].SetBounds(w - 18 - side - (faces.Length - i - 1) * (side + 6), (top - side) / 2, side, side);
                foreach (var c in events.Controls.OfType<ActionButton>().Where(b => b.Top >= 43)) c.Width = events.Width - 26;
                info.SetBounds(19, 39, mods.Width - 34, 88);
                audit.Location = new Point(w - audit.Width - 2, 5);
                saves.Location = new Point(audit.Left - saves.Width - 9, 5);
                int width = (w - 40) / 5;
                for (int i = 0; i < thumbs.Count; i++)
                    thumbs[i].SetBounds(i * (width + 10), 46, width, Math.Max(36, photos.Height - 46));
            };
            EventHandler resize = (s, e) => layout();
            alternative.Resize += resize;
            hero.Disposed += (s, e) => alternative.Resize -= resize;
            layout();
        }

        private async void LaunchGame()
        {
            try
            {
                string location = Path.Combine(Path.GetDirectoryName(path), "game-path.txt");
                string exe = File.Exists(location) ? File.ReadAllText(location) : null;
                if (!File.Exists(exe))
                {
                    using (var picker = new FilePicker { Title = "Укажите The Sims 4 · Game\\Bin\\TS4_x64.exe",
                        Filter = "The Sims 4|TS4_x64.exe;TS4_DX9_x64.exe;TS4.exe",
                        InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
                    {
                        if (await picker.OpenAsync(this) != DialogResult.OK) return;
                        exe = picker.FileName;
                    }
                }
                if (!new[] { "TS4_x64.exe", "TS4_DX9_x64.exe", "TS4.exe" }.Contains(Path.GetFileName(exe), StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException("Выберите исполняемый файл игры.");
                using (Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false })) { }
                Storage.Write(location, exe);
            }
            catch (Exception ex) { AppNotice.Show(this, ex.Message, "Запуск The Sims 4"); }
        }

        private async void AuditTree()
        {
            var findings = TreeAudit.Check(tree, library).ToList();
            using (var d = new Dialog("Проверка древа", 730, 570, "На древо", "Закрыть"))
            {
                d.Note(findings.Count == 0 ? "Замечаний нет." : "Замечаний · " + findings.Count +
                    ". Выберите запись, чтобы перейти к карточке. Совпадающие имена могут принадлежать разным персонажам.", 56);
                var list = new AppList { Height = 265 };
                list.Items.AddRange(findings.Select(x => x.Item1.Name + "   ·   " + x.Item2).ToArray());
                d.Add(list);
                d.SaveButton.Enabled = findings.Count > 0;
                if (findings.Count > 0) list.SelectedIndex = 0;
                if (await d.OpenAsync(this) == DialogResult.OK && list.SelectedIndex >= 0)
                    OpenMember(findings[list.SelectedIndex].Item1.Id);
            }
        }
    }

    internal static class TreeAudit
    {
        internal static IEnumerable<Tuple<Sim, string>> Check(Dynasty tree, Library library)
        {
            var ids = tree.Sims.ToDictionary(s => s.Id);
            var names = tree.Sims.ToLookup(s => (s.Name ?? "").Trim(), StringComparer.CurrentCultureIgnoreCase);
            var games = tree.Sims.ToLookup(s => s.GameId);
            var parents = tree.Links.Where(l => l.Kind == "parent").ToLookup(l => l.To, l => l.From);
            foreach (var sim in tree.Sims)
            {
                if (String.IsNullOrWhiteSpace(sim.Name) || sim.Name == "Неизвестный предок") yield return Tuple.Create(sim, "Неизвестно имя");
                else if (names[sim.Name.Trim()].Count() > 1) yield return Tuple.Create(sim, "Совпадает имя");
                if (!String.IsNullOrEmpty(sim.GameId) && games[sim.GameId].Count() > 1) yield return Tuple.Create(sim, "Повтор игрового ID " + sim.GameId);
                if (String.IsNullOrWhiteSpace(sim.Age)) yield return Tuple.Create(sim, "Не указан возраст");
                if (!String.IsNullOrEmpty(sim.LinkedTree) && !library.Trees.Any(t => t.Id == sim.LinkedTree))
                    yield return Tuple.Create(sim, "Связанная династия отсутствует");
                if (parents[sim.Id].Count() > 2) yield return Tuple.Create(sim, "Более двух родителей");
                var seen = new HashSet<string>();
                var stack = new Stack<string>(parents[sim.Id]);
                while (stack.Count > 0)
                {
                    string id = stack.Pop();
                    if (seen.Add(id)) foreach (string parent in parents[id]) stack.Push(parent);
                }
                if (seen.Contains(sim.Id)) yield return Tuple.Create(sim, "Цикл родительских связей");
                foreach (var link in tree.Links.Where(l => Family.Touches(l, sim.Id)))
                {
                    string other = Family.Other(link, sim.Id);
                    if (!ids.ContainsKey(other)) yield return Tuple.Create(sim, "Нет второй карточки для связи");
                    else if ((link.Kind == "sibling" || Family.IsRomantic(link.Kind)) && seen.Contains(other))
                        yield return Tuple.Create(sim, "Противоречие со связью предка · " + ids[other].Name);
                    else if (Family.IsRomantic(link.Kind) && (parents[sim.Id].Intersect(parents[other]).Any() ||
                        tree.Links.Any(l => l.Kind == "sibling" && Family.Touches(l, sim.Id) && Family.Touches(l, other))))
                        yield return Tuple.Create(sim, "Партнёр и брат или сестра · " + ids[other].Name);
                }
            }
        }
    }
}
