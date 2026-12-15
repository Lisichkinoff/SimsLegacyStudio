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
        private readonly List<string> studioSelection = new List<string>();
        private string albumFilter, personFilter;
        private int generationFilter, studioPage;

        private void ResetStudio()
        {
            studioSelection.Clear();
            albumFilter = personFilter = null;
            generationFilter = studioPage = 0;
        }

        private ActionButton StudioButton(string label, string icon, int x, int y, int width, Action action, bool primary = false)
        {
            var button = Ui.Button(label, icon, width, 36, action, primary);
            button.Location = new Point(x, y);
            if (y < 0)
            {
                button.Top = alternative.Height + y;
                button.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            }
            alternative.Controls.Add(button);
            return button;
        }

        private static PictureBox StudioThumbnail(string data)
        {
            var box = new PictureBox { SizeMode = PictureBoxSizeMode.CenterImage, Cursor = Cursors.Hand };
            box.SetBounds(8, 8, 202, 113);
            using (var photo = Photos.Read(data, true))
            {
                if (photo == null) return box;
                double scale = Math.Min((double)box.Width / photo.Width, (double)box.Height / photo.Height);
                var small = new Bitmap(photo, Math.Max(1, (int)(photo.Width * scale)), Math.Max(1, (int)(photo.Height * scale)));
                box.Image = small;
                box.Disposed += (s, e) => small.Dispose();
            }
            return box;
        }

        private void StudioPage()
        {
            var catalog = new PhotoCatalog(tree);
            var byData = catalog.Items.ToDictionary(p => p.Data);
            Func<List<StudioPhoto>> selectedPhotos = () => studioSelection.Select(data => byData[data]).ToList();
            StudioButton("Добавить фото", "plus", 18, 15, 155, ImportShots, true);
            StudioButton(library.Screenshots == null || !screenshotTimer.Enabled ? "Автоимпорт" : "Автоимпорт вкл.", "tune", 181, 15, 159, ConfigureShots);
            StudioButton("Найти дубли", "search", 348, 15, 143, () => FindDuplicates(catalog));
            StudioButton("Семейная книга PDF", "chronicle", 499, 15, 198, () => ExportBook(null, null));

            var albums = catalog.Items.SelectMany(p => p.Albums).Distinct().OrderBy(a => a).ToList();
            var people = tree.Sims.OrderBy(s => s.Name).ToList();
            var generations = catalog.Items.Where(p => p.Generation.HasValue).Select(p => p.Generation.Value).Distinct().OrderBy(n => n).ToList();
            if (!albums.Contains(albumFilter)) albumFilter = null;
            if (!people.Any(s => s.Id == personFilter)) personFilter = null;
            if (generationFilter > 0 && !generations.Contains(generationFilter)) generationFilter = 0;

            var album = new AppChoice("Альбом", new[] { "Все альбомы" }.Concat(albums).ToArray(), albums.IndexOf(albumFilter) + 1);
            var person = new AppChoice("Персонаж", new[] { "Все персонажи" }.Concat(people.Select(s => s.Name)).ToArray(),
                people.FindIndex(s => s.Id == personFilter) + 1);
            var generation = new AppChoice("Поколение", new[] { "Все поколения", "Без поколения" }
                .Concat(generations.Select(n => "Поколение " + n)).ToArray(), generationFilter == 0 ? 0 : generations.IndexOf(generationFilter) + 2);
            album.SetBounds(18, 61, 205, 36);
            generation.SetBounds(231, 61, 175, 36);
            person.SetBounds(414, 61, 202, 36);
            alternative.Controls.AddRange(new Control[] { album, generation, person });

            var grid = new FlowLayoutPanel { AutoScroll = true, BackColor = Theme.White };
            grid.SetBounds(15, 108, alternative.Width - 30, alternative.Height - 176);
            grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            alternative.Controls.Add(grid);
            var cards = new Dictionary<StudioPhoto, AppCheckBox>();
            var filtered = new List<StudioPhoto>();
            Action update = null, render = null;
            var all = StudioButton("Выбрать все", null, 624, 61, 114, () =>
            {
                if (studioSelection.Count == 0) studioSelection.AddRange(filtered.Select(p => p.Data));
                else studioSelection.Clear();
                update();
            });
            var addAlbum = StudioButton("В альбом", "folder", 18, -52, 124, () => AddAlbum(selectedPhotos(), albums));
            var pdf = StudioButton("Альбом PDF", "export", 150, -52, 137, () => ExportBook(selectedPhotos(), albumFilter ?? tree.Title));
            var create = StudioButton("Коллаж, пост, комикс", "spark", 295, -52, 201, () => Compose(selectedPhotos()), true);
            const int perPage = 16;
            var back = StudioButton("‹", null, 521, -52, 40, () => { studioPage--; render(); });
            var next = StudioButton("›", null, 683, -52, 40, () => { studioPage++; render(); });
            var position = Ui.Label("", 13, Theme.Muted);
            position.SetBounds(563, back.Top, 118, 36);
            position.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            position.TextAlign = ContentAlignment.MiddleCenter;
            alternative.Controls.Add(position);

            bool refreshing = false;
            update = () =>
            {
                refreshing = true;
                foreach (var pair in cards)
                {
                    int order = studioSelection.IndexOf(pair.Key.Data);
                    pair.Value.Checked = order >= 0;
                    pair.Value.Text = (order >= 0 ? (order + 1) + ". " : "") + pair.Key.Title;
                    pair.Value.Parent.BackColor = order >= 0 ? Theme.SoftGreen : Theme.Paper;
                }
                refreshing = false;
                create.Enabled = addAlbum.Enabled = pdf.Enabled = studioSelection.Count > 0;
                all.Enabled = filtered.Count > 0;
                all.Text = studioSelection.Count == 0 ? "Выбрать все" : "Снять выбор";
                count.Text = "Снимков " + filtered.Count + "  ·  Выбрано " + studioSelection.Count;
            };

            render = () =>
            {
                grid.SuspendLayout();
                foreach (Control control in grid.Controls.Cast<Control>().ToArray()) control.Dispose();
                cards.Clear();
                grid.AutoScrollPosition = Point.Empty;
                int pages = Math.Max(1, (filtered.Count + perPage - 1) / perPage);
                studioPage = Math.Max(0, Math.Min(pages - 1, studioPage));
                position.Text = (studioPage + 1) + "  /  " + pages;
                back.Enabled = studioPage > 0;
                next.Enabled = studioPage + 1 < pages;
                if (filtered.Count == 0)
                {
                    var note = Ui.Label(catalog.Items.Count == 0 ? "Добавьте фотографии или включите автоимпорт скриншотов." :
                        "Нет снимков с такими отметками. Измените фильтры.", 15, Theme.Muted);
                    note.Size = new Size(640, 75);
                    grid.Controls.Add(note);
                }
                foreach (var photo in filtered.Skip(studioPage * perPage).Take(perPage))
                {
                    var card = new RoundedPanel(14) { Size = new Size(218, 196), Margin = new Padding(5), BackColor = Theme.Paper };
                    var picture = StudioThumbnail(photo.Data);
                    picture.Click += async (s, e) =>
                    {
                        var draft = photo.Copy();
                        if (await PlacePins(this, draft)) StorePhoto(photo, draft, false);
                    };
                    var check = new AppCheckBox { AccessibleName = photo.Title, Font = Theme.Font(13, FontStyle.Bold), ForeColor = Theme.Ink };
                    check.SetBounds(10, 124, 198, 29);
                    check.CheckedChanged += (s, e) =>
                    {
                        if (refreshing) return;
                        if (check.Checked) studioSelection.Add(photo.Data);
                        else studioSelection.Remove(photo.Data);
                        update();
                    };
                    var caption = Ui.Label(photo.Generation.HasValue ? "Пок. " + photo.Generation : "Без пок.", 12, Theme.Muted);
                    caption.SetBounds(10, 155, 71, 31);
                    var edit = Ui.Button("Отметки", "edit", 120, 32, () => EditPhoto(photo, catalog));
                    edit.Location = new Point(87, 154);
                    card.Controls.AddRange(new Control[] { picture, check, caption, edit });
                    cards.Add(photo, check);
                    grid.Controls.Add(card);
                }
                update();
                grid.ResumeLayout();
            };
            EventHandler filter = (s, e) =>
            {
                if (s != null) { studioPage = 0; studioSelection.Clear(); }
                albumFilter = album.SelectedIndex == 0 ? null : albums[album.SelectedIndex - 1];
                generationFilter = generation.SelectedIndex == 0 ? 0 : generation.SelectedIndex == 1 ? -1 : generations[generation.SelectedIndex - 2];
                personFilter = person.SelectedIndex == 0 ? null : people[person.SelectedIndex - 1].Id;
                filtered = catalog.Items.Where(p => (albumFilter == null || p.Albums.Contains(albumFilter)) &&
                    (personFilter == null || p.People.Contains(personFilter)) &&
                    (generationFilter == 0 || (p.Generation ?? -1) == generationFilter)).ToList();
                var visible = new HashSet<string>(filtered.Select(p => p.Data));
                studioSelection.RemoveAll(data => !visible.Contains(data));
                render();
            };
            album.SelectedIndexChanged += filter;
            generation.SelectedIndexChanged += filter;
            person.SelectedIndexChanged += filter;
            filter(null, EventArgs.Empty);
        }

        private static int? ReadGeneration(string text)
        {
            if (String.IsNullOrWhiteSpace(text)) return null;
            int value;
            if (!Int32.TryParse(text, out value) || value < 1)
                throw new InvalidDataException("Укажите целый номер поколения от 1 или оставьте поле пустым.");
            return value;
        }

        private async void EditPhoto(StudioPhoto photo, PhotoCatalog catalog)
        {
            var draft = photo.Copy();
            var members = tree.Sims.OrderBy(s => s.Name).ToArray();
            bool remove = false;
            using (var dialog = new Dialog("Отметки на фотографии", 555, 760))
            {
                var image = Photos.Thumbnail(photo.Data, 155);
                dialog.Add(image, 3);
                dialog.Note("Нажмите на фото, чтобы указать, где находится каждый персонаж.", 24);
                var titleField = dialog.Field("Подпись", photo.Title);
                var generation = dialog.Field("Поколение · можно оставить пустым", photo.Generation.ToString());
                var albums = dialog.Field("Альбомы через запятую", String.Join(", ", photo.Albums));
                dialog.Caption("Кто на снимке");
                var list = new AppChecklist { Height = 108, CheckOnClick = true, BackColor = Theme.White, ForeColor = Theme.Ink,
                    Font = Theme.Font(15), AccessibleName = "Персонажи на снимке" };
                foreach (var sim in members)
                    list.Items.Add(sim.Name + "  ·  поколение " + (catalog.Levels[sim.Id] + 1), photo.People.Contains(sim.Id));
                dialog.Add(list);
                image.Click += async (s, e) =>
                {
                    draft.People = list.CheckedIndices.Cast<int>().Select(i => members[i].Id).ToList();
                    var marked = draft.Copy();
                    marked.Pins.RemoveAll(pin => !marked.People.Contains(pin.SimId));
                    if (!await PlacePins(dialog, marked)) return;
                    draft.Pins = marked.Pins;
                    for (int i = 0; i < members.Length; i++) list.SetItemChecked(i, marked.People.Contains(members[i].Id));
                };
                var suggest = Ui.Button("Подставить поколение отмеченных персонажей", "people", 360, 34, () =>
                {
                    var levels = list.CheckedIndices.Cast<int>().Select(i => catalog.Levels[members[i].Id] + 1).Distinct().ToList();
                    if (levels.Count == 1) generation.Text = levels[0].ToString();
                    else AppNotice.Show(dialog, "Отметьте персонажей одного поколения или укажите номер вручную.");
                });
                dialog.Add(suggest);
                if (tree.Gallery.Contains(photo))
                {
                    var delete = Ui.Button("Удалить из фотостудии", "close", 250, 34, async () =>
                    {
                        if (await AppNotice.Present(dialog, "Удалить фотографию и её отметки из фотостудии? Оригинал на диске, карточки и хроника сохранятся.",
                            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        remove = true;
                        dialog.Finish(DialogResult.OK);
                    });
                    delete.ForeColor = Theme.Danger;
                    dialog.Add(delete);
                }
                else dialog.Note("Сохранение создаст копию в фотостудии. Карточка и хроника останутся без изменений.", 41);
                dialog.ValidateAndSave = () =>
                {
                    draft.Title = titleField.Text.Trim();
                    if (draft.Title.Length == 0) throw new InvalidDataException("Введите подпись.");
                    draft.Generation = ReadGeneration(generation.Text);
                    draft.Albums = StudioPhoto.Clean(albums.Text.Split(',').Select(a => a.Trim()).ToList());
                    draft.People = list.CheckedIndices.Cast<int>().Select(i => members[i].Id).ToList();
                    draft.Pins.RemoveAll(pin => !draft.People.Contains(pin.SimId));
                };
                if (await dialog.OpenAsync(this) != DialogResult.OK) return;
            }
            StorePhoto(photo, draft, remove);
        }

        private void StorePhoto(StudioPhoto photo, StudioPhoto draft, bool remove)
        {
            var gallery = tree.Gallery.ToList();
            int index = gallery.IndexOf(photo);
            if (remove) gallery.Remove(photo);
            else if (index >= 0) gallery[index] = draft;
            else gallery.Insert(0, draft);
            SaveGallery(tree, gallery, remove ? "Фотография удалена из студии" : "Отметки сохранены");
        }

        private async void AddAlbum(List<StudioPhoto> photos, List<string> albums)
        {
            string name = "";
            int? generation = null;
            using (var dialog = new Dialog("Семейный альбом", 510, 430))
            {
                var existing = dialog.Choice("Куда добавить снимки", new[] { "Новый альбом" }.Concat(albums).ToArray(), 0);
                var titleField = dialog.Field("Название нового альбома", "");
                existing.SelectedIndexChanged += (s, e) => titleField.Enabled = existing.SelectedIndex == 0;
                var number = dialog.Field("Поколение для всех · пустое поле сохраняет текущие номера", "");
                dialog.Note("Снимков в подборке " + photos.Count + ". Один снимок может входить в несколько альбомов.", 45);
                dialog.ValidateAndSave = () =>
                {
                    name = existing.SelectedIndex == 0 ? titleField.Text.Trim() : (string)existing.SelectedItem;
                    generation = ReadGeneration(number.Text);
                    if (name.Length == 0 || name.Contains(",")) throw new InvalidDataException("Введите название альбома без запятых.");
                };
                if (await dialog.OpenAsync(this) != DialogResult.OK) return;
            }
            var gallery = tree.Gallery.ToList();
            foreach (var photo in photos)
            {
                var copy = photo.Copy();
                if (!copy.Albums.Contains(name)) copy.Albums.Add(name);
                if (generation.HasValue) copy.Generation = generation;
                int index = gallery.IndexOf(photo);
                if (index < 0) gallery.Add(copy);
                else gallery[index] = copy;
            }
            ResetStudio();
            albumFilter = name;
            SaveGallery(tree, gallery, "Альбом «" + name + "» сохранён");
        }
    }
}
