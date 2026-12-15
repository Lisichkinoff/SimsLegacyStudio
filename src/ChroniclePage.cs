using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private string chronicleSelection;

        private void ChroniclePage()
        {
            var addEntry = Ui.Button("Добавить событие", "plus", 171, 40, () => EditChronicle(null), true);
            addEntry.Location = new Point(22, 17);
            alternative.Controls.Add(addEntry);

            int listWidth = Math.Min(340, alternative.Width / 3);
            var list = new AppList { AccessibleName = "События семейной хроники", ItemHeight = 32 };
            list.SetBounds(22, 74, listWidth, alternative.Height - 93);
            list.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Bottom;
            alternative.Controls.Add(list);

            var editEntry = Ui.Button("Редактировать", "edit", 148, 40, () => EditChronicle((ChronicleEntry)list.SelectedItem));
            editEntry.Location = new Point(203, 17);
            alternative.Controls.Add(editEntry);
            var removeEntry = Ui.Button("Удалить", "close", 104, 40, async () =>
            {
                var entry = (ChronicleEntry)list.SelectedItem;
                if (entry != null && await AppNotice.Present(this, "Удалить событие «" + entry.Title + "»?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    Change(() => tree.Chronicle.Remove(entry), false, "Событие удалено");
            });
            removeEntry.Location = new Point(361, 17);
            removeEntry.ForeColor = Theme.Danger;
            alternative.Controls.Add(removeEntry);

            var details = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoScroll = true, BackColor = Theme.Paper, Padding = new Padding(17, 13, 6, 12) };
            details.SetBounds(list.Right + 16, list.Top, alternative.Width - list.Right - 38, list.Height);
            details.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            alternative.Controls.Add(details);
            Action sizeDetails = () =>
            {
                int width = Math.Max(80, details.Width - details.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 6);
                foreach (var label in details.Controls.OfType<Label>()) label.MaximumSize = new Size(width, 0);
            };
            details.SizeChanged += (s, e) => sizeDetails();
            Action<string, int, Color, bool> detail = (value, size, color, heading) =>
            {
                var label = Ui.Label(value, size, color, heading);
                label.AutoSize = true;
                label.AutoEllipsis = false;
                label.Margin = new Padding(0, 0, 0, 10);
                details.Controls.Add(label);
            };

            var names = tree.Sims.ToDictionary(sim => sim.Id, sim => sim.Name);
            Action showDetails = () =>
            {
                var entry = list.SelectedItem as ChronicleEntry;
                chronicleSelection = entry == null ? null : entry.Id;
                editEntry.Enabled = removeEntry.Enabled = entry != null;
                details.SuspendLayout();
                foreach (Control control in details.Controls.Cast<Control>().ToArray()) control.Dispose();
                if (entry == null)
                    detail("В хронике пока нет событий. Добавьте первое событие семьи.", 15, Theme.Muted, false);
                else
                {
                    detail(entry.Title, 27, Theme.Ink, true);
                    var metadata = new[] { entry.DisplayDate, entry.Category,
                        entry.Generation.HasValue ? "Поколение " + entry.Generation.Value : null };
                    detail(String.Join("  ·  ", metadata.Where(value => !String.IsNullOrWhiteSpace(value))), 14, Theme.Muted, false);
                    if (entry.Participants.Count > 0)
                        detail("Участники\n" + String.Join(", ", entry.Participants.Select(p => ParticipantName(names, p))), 14, Theme.Ink, false);
                    if (!String.IsNullOrWhiteSpace(entry.Description)) detail(entry.Description, 15, Theme.Ink, false);
                    if (!String.IsNullOrEmpty(entry.Screenshot))
                    {
                        var screenshot = Photos.Thumbnail(entry.Screenshot, 255);
                        screenshot.Height = 146;
                        screenshot.Margin = Padding.Empty;
                        var open = Ui.Button("Открыть скриншот", "eye", 174, 34, () => Editors.ShowPhoto(this, entry.Screenshot));
                        screenshot.Click += (s, e) => open.PerformClick();
                        details.Controls.Add(screenshot);
                        details.Controls.Add(open);
                    }
                }
                sizeDetails();
                details.ResumeLayout();
                details.AutoScrollPosition = Point.Empty;
            };

            var entries = tree.Chronicle.OrderByDescending(item => item.Date, StringComparer.Ordinal).ToArray();
            list.Items.AddRange(entries);
            if (entries.Length > 0) list.SelectedIndex = Math.Max(0, Array.FindIndex(entries, item => item.Id == chronicleSelection));
            list.SelectedIndexChanged += (s, e) => showDetails();
            list.DoubleClick += (s, e) => { if (list.SelectedItem != null) editEntry.PerformClick(); };
            showDetails();
        }

        private static string ParticipantName(Dictionary<string, string> names, ChronicleParticipant participant)
        {
            string current;
            if (names.TryGetValue(participant.SimId, out current)) return current;
            return String.IsNullOrWhiteSpace(participant.Name) ? "Карточка удалена" : participant.Name;
        }

        private async void EditChronicle(ChronicleEntry existing)
        {
            string[] categories = { "Другое", "Рождение", "День рождения", "Свадьба", "Переезд", "Карьера", "Память" };
            var draft = existing == null ? new ChronicleEntry() : Storage.Parse<ChronicleEntry>(Storage.Json(existing));
            using (var dialog = new Dialog(existing == null ? "Новое событие" : "Редактирование события", 630, 735))
            {
                var title = dialog.Field("Название события", draft.Title);
                var category = dialog.Choice("Тип события", categories, Math.Max(0, Array.IndexOf(categories, draft.Category)));
                var date = dialog.Field("Дата, если известна (дд.мм.гггг)", String.IsNullOrEmpty(draft.Date) ? "" : draft.DisplayDate);
                date.MaxLength = 10;
                var generation = dialog.Field("Номер поколения, если известен", draft.Generation.HasValue ? draft.Generation.Value.ToString() : "");
                generation.MaxLength = 9;
                var description = dialog.Field("Описание", draft.Description, 3);

                var names = tree.Sims.ToDictionary(sim => sim.Id, sim => sim.Name);
                var people = names.Select(pair => new ChronicleParticipant { SimId = pair.Key, Name = pair.Value })
                    .Concat(draft.Participants.Where(p => !names.ContainsKey(p.SimId)).Select(p =>
                        new ChronicleParticipant { SimId = p.SimId, Name = ParticipantName(names, p) })).OrderBy(p => p.Name).ToArray();
                var checkedIds = new HashSet<string>(draft.Participants.Select(p => p.SimId));
                var search = dialog.Field("Участники · поиск по имени", "");
                var participants = new CheckedListBox { AccessibleName = "Участники события", CheckOnClick = true, Height = 108,
                    IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle, DisplayMember = "Name", Font = Theme.Font(14),
                    BackColor = Theme.White, ForeColor = Theme.Ink };
                dialog.Add(participants);
                participants.ItemCheck += (s, e) =>
                {
                    var person = (ChronicleParticipant)participants.Items[e.Index];
                    if (e.NewValue == CheckState.Checked) checkedIds.Add(person.SimId);
                    else checkedIds.Remove(person.SimId);
                };
                Action findPeople = () =>
                {
                    string query = search.Text.Trim();
                    participants.BeginUpdate();
                    participants.Items.Clear();
                    foreach (var person in people.Where(p => p.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0))
                        participants.Items.Add(person, checkedIds.Contains(person.SimId));
                    participants.EndUpdate();
                };
                search.TextChanged += (s, e) => findPeople();
                findPeople();

                var screenshots = new FlowLayoutPanel { Height = 41, WrapContents = false };
                var attach = new ActionButton("Прикрепить скриншот…", "plus") { Size = new Size(205, 35) };
                var view = Ui.Button("Открыть", "eye", 104, 35, () => Editors.ShowPhoto(dialog, draft.Screenshot));
                var remove = new ActionButton("Убрать", "close") { Size = new Size(91, 35) };
                Action updateScreenshot = () =>
                {
                    view.Enabled = remove.Enabled = !String.IsNullOrEmpty(draft.Screenshot);
                    attach.Text = view.Enabled ? "Заменить скриншот…" : "Прикрепить скриншот…";
                };
                attach.Click += async (s, e) =>
                {
                    using (var picker = Ui.ImagePicker())
                        if (await picker.OpenAsync(dialog) == DialogResult.OK)
                            try { draft.Screenshot = Photos.Import(picker.FileName, 1600); updateScreenshot(); }
                            catch (Exception ex) { AppNotice.Show(dialog, "Не удалось открыть скриншот. " + ex.Message); }
                };
                remove.Click += (s, e) => { draft.Screenshot = null; updateScreenshot(); };
                screenshots.Controls.AddRange(new Control[] { attach, view, remove });
                dialog.Add(screenshots);
                updateScreenshot();

                dialog.ValidateAndSave = () =>
                {
                    if (String.IsNullOrWhiteSpace(title.Text)) throw new InvalidDataException("Введите название события.");
                    DateTime day;
                    if (!ChronicleEntry.TryDate(date.Text.Trim(), ChronicleEntry.DisplayDateFormat, out day) && date.Text.Trim().Length > 0)
                        throw new InvalidDataException("Укажите дату в формате дд.мм.гггг или оставьте поле пустым.");
                    int number;
                    if ((!Int32.TryParse(generation.Text.Trim(), out number) || number < 1) && generation.Text.Trim().Length > 0)
                        throw new InvalidDataException("Номер поколения должен быть целым числом от 1.");
                    draft.Title = title.Text.Trim();
                    draft.Category = (string)category.SelectedItem;
                    draft.Date = date.Text.Trim().Length == 0 ? null : day.ToString(ChronicleEntry.DateFormat, CultureInfo.InvariantCulture);
                    draft.Generation = generation.Text.Trim().Length == 0 ? (int?)null : number;
                    draft.Description = description.Text.Trim();
                    draft.Participants = people.Where(p => checkedIds.Contains(p.SimId)).ToList();
                };
                if (await dialog.OpenAsync(this) != DialogResult.OK) return;
            }

            Change(() =>
            {
                if (existing == null) tree.Chronicle.Add(draft);
                else tree.Chronicle[tree.Chronicle.IndexOf(existing)] = draft;
                chronicleSelection = draft.Id;
            }, false, "Событие сохранено");
        }
    }
}
