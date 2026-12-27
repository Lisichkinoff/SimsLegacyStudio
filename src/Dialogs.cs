using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal class Dialog : UserControl
    {
        private readonly FlowLayoutPanel body;
        private readonly RoundedPanel card;
        private readonly ActionButton cancel, back;
        private readonly Label heading;
        private readonly int fieldWidth, preferredHeight;
        private readonly TaskCompletionSource<DialogResult> completion = new TaskCompletionSource<DialogResult>();
        internal readonly ActionButton SaveButton;
        internal Task ClosedTask { get { return completion.Task; } }
        internal readonly int PageWidth;
        internal bool Busy, NavigationPage;
        internal Action Dismiss;
        internal Func<Task<bool>> CanAcceptAsync;
        private Control workspace;
        public Action ValidateAndSave;

        public Dialog(string title, int width = 540, int height = 570, string accept = "Сохранить",
            string cancelText = "Отмена")
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = AccessibleName = title;
            BackColor = Theme.Paper; ForeColor = Theme.Ink; Font = Theme.Font(14);
            DoubleBuffered = true;
            PageWidth = width;
            preferredHeight = height;
            ClientSize = new Size(width, height);
            fieldWidth = width - 68;
            heading = Ui.Label(title, 30, Theme.Ink, true);
            back = Ui.Button("Назад", "undo", 110, 37, () => Finish(DialogResult.Cancel));
            card = new RoundedPanel(22) { BackColor = Theme.White };
            body = new FlowLayoutPanel {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
                Padding = new Padding(26, 17, 12, 12), BackColor = Theme.White
            };
            card.Controls.Add(body);
            if (cancelText != null)
            {
                cancel = Ui.Button(cancelText, null, 104, 38, () => Finish(DialogResult.Cancel));
                card.Controls.Add(cancel);
            }
            SaveButton = Ui.Button(accept, "check", 130, 38, async () =>
            {
                try
                {
                    if (ValidateAndSave != null) ValidateAndSave();
                    if (CanAcceptAsync != null && !await CanAcceptAsync()) return;
                    Finish(DialogResult.OK);
                }
                catch (InvalidDataException e) { AppNotice.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
            }, true);
            card.Controls.Add(SaveButton);
            Controls.AddRange(new Control[] { card, heading, back });
            Arrange();
        }

        internal virtual Task<DialogResult> OpenAsync(Control owner)
        {
            heading.Text = AccessibleName = Interface.T(Text);
            var window = (MainWindow)owner.FindForm();
            back.Visible = !Busy;
            SaveButton.Visible = !Busy && workspace == null;
            window.Present(this);
            return completion.Task;
        }

        internal void Finish(DialogResult result)
        {
            if (Dismiss == null || (Busy && result != DialogResult.OK)) return;
            Dismiss();
            Dismiss = null;
            completion.TrySetResult(result);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (SaveButton != null) Arrange();
        }

        internal void SetWorkspace(Control content)
        {
            workspace = content;
            body.Hide();
            card.Controls.Add(content);
            Arrange();
        }

        private void Arrange()
        {
            int w = Math.Min(Width, PageWidth);
            if (workspace != null)
            {
                heading.SetBounds(0, 0, Math.Max(1, Width - 118), 62);
                back.Location = new Point(Width - back.Width, 13);
                card.SetBounds(0, 68, Width, Height - 70);
                workspace.SetBounds(18, 15, card.Width - 36, card.Height - 30);
                return;
            }
            int h = Math.Max(125, Math.Min(Height - 70, Math.Max(preferredHeight - 40, body.Controls.Count == 0 ? 0 :
                body.Controls.Cast<Control>().Sum(c => c.Height + c.Margin.Vertical) + 99)));
            heading.SetBounds(0, 0, Math.Max(1, w - 118), 62);
            back.Location = new Point(w - back.Width, 13);
            card.SetBounds(0, 68, w, h);
            body.SetBounds(1, 1, w - 2, h - (Busy ? 2 : 68));
            SaveButton.Location = new Point(w - 153, h - 54);
            if (cancel != null) cancel.Location = new Point(w - 267, h - 54);
        }

        internal void LayoutPage() { Arrange(); }

        public void Add(Control control, int bottom = 12)
        {
            control.Width = fieldWidth;
            control.Margin = new Padding(0, 0, 0, bottom);
            body.Controls.Add(control);
        }

        public void Note(string text, int height)
        {
            var label = Ui.Label(Interface.T(text), 13, Theme.Muted);
            label.Height = height;
            Add(label, 8);
        }

        public void Caption(string text)
        {
            var label = Ui.Label(Interface.T(text), 12, Theme.Ink, false, true);
            label.Height = 22;
            Add(label, 1);
        }

        public TextBox Field(string label, string value, int lines = 1)
        {
            Caption(label);
            var field = new AppField(label, value, lines);
            Add(field);
            return field.Input;
        }

        public AppChoice Choice(string label, object[] options, int index)
        {
            Caption(label);
            var input = new AppChoice(label, options, index);
            Add(input);
            return input;
        }

        public CheckBox Toggle(string label, bool value)
        {
            var check = new AppCheckBox { Text = label, Checked = value, ForeColor = Theme.Ink, Height = 28, Font = Theme.Font(14) };
            Add(check, 4);
            return check;
        }

    }

    internal static class AppNotice
    {
        // Startup and the separate update installer run before any main window exists.
        public static DialogResult Show(string message, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            return MessageBox.Show(message, title, buttons, icon);
        }

        public static async void Show(Control owner, string message, string title = "Sims Legacy Studio",
            MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.Information)
        {
            await Present(owner, message, title, buttons, icon);
        }

        public static Task<DialogResult> Present(Control owner, string message, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            return NoticeAsync(owner, message, title, buttons == MessageBoxButtons.YesNo, icon);
        }

        private static async Task<DialogResult> NoticeAsync(Control owner, string message, string title, bool confirm, MessageBoxIcon icon)
        {
            int measuredHeight;
            using (var font = Theme.Font(15))
                measuredHeight = TextRenderer.MeasureText(message, font, new Size(505, 10000),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            int textHeight = Math.Max(44, measuredHeight + 14);
            using (var dialog = new Dialog(title, 577, Math.Min(465, 174 + textHeight), confirm ? "Да" : "Закрыть", confirm ? "Нет" : null))
            {
                var body = Ui.Label(message, 15, icon == MessageBoxIcon.Error ? Theme.Danger : Theme.Ink);
                body.Height = textHeight;
                dialog.Add(body);
                var result = await dialog.OpenAsync(owner);
                return confirm ? (result == DialogResult.OK ? DialogResult.Yes : DialogResult.No) : DialogResult.OK;
            }
        }
    }

    internal static class Ui
    {
        public static Label Label(string text, int size, Color color, bool serif = false, bool bold = false)
        {
            return new Label { Text = text, ForeColor = color, Font = serif ? Theme.Display(size) :
                Theme.Font(size, bold ? FontStyle.Bold : FontStyle.Regular), AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
        }

        public static ActionButton Button(string label, string icon, int w, int h, Action action, bool primary = false)
        {
            var button = new ActionButton(label, icon) { Size = new Size(w, h) };
            if (primary)
            {
                button.Surface = Theme.Lime; button.Stroke = Color.Transparent; button.ForeColor = Color.FromArgb(24, 62, 46);
            }
            button.Click += (s, e) => action();
            return button;
        }

        public static FilePicker ImagePicker()
        {
            return new FilePicker { Filter = "Изображения|*.jpg;*.jpeg;*.png;*.bmp;*.gif", Title = "Выбрать изображение", PreviewImages = true };
        }

        public static ToolTip Hints()
        {
            var tip = new ToolTip { OwnerDraw = true, UseAnimation = false, UseFading = false };
            tip.Popup += (s, e) =>
            {
                using (var font = Theme.Font(13))
                {
                    var text = TextRenderer.MeasureText(tip.GetToolTip(e.AssociatedControl) ?? "", font);
                    e.ToolTipSize = new Size(text.Width + 20, text.Height + 12);
                }
            };
            tip.Draw += (s, e) =>
            {
                e.Graphics.Clear(Theme.White);
                using (var frame = new Pen(Theme.Line)) e.Graphics.DrawRectangle(frame, Rectangle.Inflate(e.Bounds, -1, -1));
                using (var font = Theme.Font(13))
                    TextRenderer.DrawText(e.Graphics, e.ToolTipText, font, Rectangle.Inflate(e.Bounds, -9, -3),
                        Theme.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            return tip;
        }
    }

    internal static class AppColorPicker
    {
        private static readonly string[] Swatches = {
            "#FFFFFF", "#EAF7FE", "#BBDDF5", "#77BDE2", "#2B7EAB", "#254360", "#172837",
            "#E5F7ED", "#BEEACF", "#82CEAA", "#44A77F", "#187150", "#21463A", "#192F2B",
            "#FBEFE9", "#F4D2C2", "#ECA588", "#D87370", "#A94D64", "#6F3C56", "#3D2B2A",
            "#F1EDFD", "#DCD0F7", "#B7A1E3", "#8C75C6", "#654A9A", "#49385C", "#322C44",
            "#F5F4EC", "#E7DBC2", "#D7BC91", "#B48D5E", "#866247", "#523D35", "#35332B"
        };

        internal static async Task<Color> Choose(Control owner, string title, Color current)
        {
            using (var dialog = new Dialog(title, 508, 470))
            {
                dialog.Caption("Палитра");
                var palette = new FlowLayoutPanel { Height = 163, WrapContents = true };
                dialog.Add(palette);
                var input = dialog.Field("Точный цвет в формате #RRGGBB", "#" + (current.ToArgb() & 0xFFFFFF).ToString("X6"));
                input.MaxLength = 7;
                var preview = new RoundedPanel(10) { Height = 33, BackColor = current, AccessibleName = "Предпросмотр цвета" };
                dialog.Add(preview);
                foreach (string value in Swatches)
                {
                    string hex = value;
                    var button = Ui.Button("", null, 57, 24, () => input.Text = hex);
                    button.Surface = ColorTranslator.FromHtml(hex);
                    button.Margin = new Padding(0, 0, 5, 8);
                    button.AccessibleName = hex;
                    palette.Controls.Add(button);
                }
                Color selected = current;
                input.TextChanged += (s, e) =>
                {
                    Color color;
                    if (TryRead(input.Text, out color)) preview.BackColor = color;
                };
                dialog.ValidateAndSave = () =>
                {
                    if (!TryRead(input.Text, out selected)) throw new InvalidDataException("Введите цвет в формате #RRGGBB.");
                };
                return await dialog.OpenAsync(owner) == DialogResult.OK ? selected : current;
            }
        }

        private static bool TryRead(string value, out Color color)
        {
            int rgb;
            if (value.Length == 7 && value[0] == '#' && Int32.TryParse(value.Substring(1),
                System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out rgb))
            {
                color = Color.FromArgb(unchecked((int)0xFF000000) | rgb);
                return true;
            }
            color = Color.Empty;
            return false;
        }
    }

    internal static class Editors
    {
        public static async Task<Sim> SimCard(Control owner, Sim source, Dynasty tree, List<Dynasty> library, bool newAnimal = false)
        {
            Sim draft = source == null ? new Sim() : Storage.Parse<Sim>(Storage.Json(source));
            bool animal = source == null ? newAnimal : source.IsAnimal();
            string title = animal
                ? (source == null ? "Новое животное" : "Карточка животного")
                : (source == null ? "Новый сим" : "Редактирование сима");
            using (var dialog = new Dialog(title, 545, 682))
            {
                var name = dialog.Field(animal ? "Кличка" : "Имя и фамилия", draft.Name);
                var species = animal ? dialog.Field("Вид или порода", draft.Species) : null;
                var age = dialog.Field("Возрастная стадия", draft.Age);
                var role = animal ? null : dialog.Field("Роль в династии", draft.Role);
                var traits = dialog.Field("Черты характера", draft.Traits, 2);
                var career = animal ? null : dialog.Field("Карьера", draft.Career);
                var goal = animal ? null : dialog.Field("Жизненная цель", draft.Aspiration);
                var birthplace = dialog.Field("Место рождения", draft.Birthplace);
                var education = animal ? null : dialog.Field("Образование", draft.Education);
                var bio = dialog.Field("Биография", draft.Bio, 3);
                var dead = dialog.Toggle(animal ? "Животное умерло" : "Сим умер", draft.Deceased);
                var available = library.Where(t => t.Id != tree.Id).ToList();
                var options = new List<object> { "Без ссылки" };
                options.AddRange(available.Select(t => (object)t.Title));
                var linked = dialog.Choice("Ссылка на другую династию", options.ToArray(), available.FindIndex(t => t.Id == draft.LinkedTree) + 1);
                dialog.Caption("Фотографии");
                var gallery = new FlowLayoutPanel { Height = 79, WrapContents = false, AutoScroll = true };
                dialog.Add(gallery, 3);
                var photos = new AppList { Height = 85, AccessibleName = "Галерея фотографий" };
                dialog.Add(photos);
                Action refreshPhotos = () =>
                {
                    foreach (Control control in gallery.Controls.Cast<Control>().ToArray()) control.Dispose();
                    photos.Items.Clear();
                    for (int i = 0; i < draft.Photos.Count; i++)
                    {
                        var picture = Photos.Thumbnail(draft.Photos[i], 62);
                        int index = i;
                        picture.Click += (s, e) => { photos.SelectedIndex = index; ShowPhoto(dialog, draft.Photos[index]); };
                        gallery.Controls.Add(picture);
                        photos.Items.Add(i == 0 ? "Фото 1 · портрет на древе" : "Фото " + (i + 1));
                    }
                    if (photos.Items.Count > 0) photos.SelectedIndex = 0;
                };
                refreshPhotos();
                var actions = new FlowLayoutPanel { Height = 40, WrapContents = false };
                actions.Controls.Add(Ui.Button("Добавить фото", "plus", 136, 34, async () =>
                {
                    if (draft.Photos.Count >= 20) { AppNotice.Show(dialog, "В одной карточке можно хранить до 20 фотографий."); return; }
                    using (var picker = Ui.ImagePicker())
                        if (await picker.OpenAsync(dialog) == DialogResult.OK)
                            try { draft.Photos.Add(Photos.Import(picker.FileName, 1100)); refreshPhotos(); }
                            catch (Exception e) { AppNotice.Show(dialog, "Не удалось открыть изображение. " + e.Message); }
                }));
                actions.Controls.Add(Ui.Button("Сделать портретом", null, 148, 34, () =>
                {
                    if (photos.SelectedIndex < 1) return;
                    string photo = draft.Photos[photos.SelectedIndex];
                    draft.Photos.RemoveAt(photos.SelectedIndex);
                    draft.Photos.Insert(0, photo);
                    refreshPhotos();
                }));
                actions.Controls.Add(Ui.Button("Убрать", "close", 91, 34, () =>
                {
                    if (photos.SelectedIndex < 0) return;
                    draft.Photos.RemoveAt(photos.SelectedIndex);
                    refreshPhotos();
                }));
                dialog.Add(actions);
                dialog.ValidateAndSave = () =>
                {
                    if (String.IsNullOrWhiteSpace(name.Text)) throw new InvalidDataException(animal ? "Введите кличку." : "Введите имя сима.");
                    if (animal && String.IsNullOrWhiteSpace(species.Text)) throw new InvalidDataException("Укажите вид или породу животного.");
                    draft.Name = name.Text.Trim(); draft.Age = age.Text.Trim();
                    if (animal) draft.Species = species.Text.Trim();
                    else
                    {
                        draft.Role = role.Text.Trim(); draft.Career = career.Text.Trim();
                        draft.Aspiration = goal.Text.Trim(); draft.Education = education.Text.Trim();
                    }
                    draft.Traits = traits.Text.Trim(); draft.Birthplace = birthplace.Text.Trim(); draft.Bio = bio.Text.Trim();
                    draft.Deceased = dead.Checked; draft.LinkedTree = linked.SelectedIndex > 0 ? available[linked.SelectedIndex - 1].Id : null;
                };
                return await dialog.OpenAsync(owner) == DialogResult.OK ? draft : null;
            }
        }

        public static async void ShowPhoto(Control owner, string photo)
        {
            using (var image = Photos.Read(photo, true))
            using (var form = new Dialog("Фотография", 935, 810, "Закрыть", null))
            {
                if (image == null) return;
                var preview = new PictureBox { Image = image, SizeMode = PictureBoxSizeMode.Zoom,
                    Height = Math.Max(210, Math.Min(635, owner.FindForm().ClientSize.Height - 253)) };
                form.Add(preview);
                await form.OpenAsync(owner);
            }
        }

        public static async void Metadata(Control owner, Dynasty tree, Action<Action> change)
        {
            using (var dialog = new Dialog("О династии", 500, 410))
            {
                var name = dialog.Field("Название", tree.Title);
                var author = dialog.Field("Автор", tree.Author);
                var about = dialog.Field("История династии", tree.About, 5);
                dialog.ValidateAndSave = () =>
                {
                    if (String.IsNullOrWhiteSpace(name.Text)) throw new InvalidDataException("Введите название династии.");
                };
                if (await dialog.OpenAsync(owner) == DialogResult.OK)
                    change(() => { tree.Title = name.Text.Trim(); tree.Author = author.Text.Trim(); tree.About = about.Text.Trim(); });
            }
        }

        public static async void Appearance(Control owner, Dynasty tree, Action<Action> change)
        {
            using (var dialog = new Dialog("Оформление", 710, 505) { NavigationPage = true })
            {
                var layout = dialog.Choice("Вид карточек", new object[] { "Круглые портреты", "Квадратные портреты", "Компактные портреты" }, tree.Layout);
                var grid = dialog.Toggle("Точечная сетка на фоне", tree.Grid);
                var labels = dialog.Toggle("Имена и подписи", tree.Labels);
                dialog.Caption("Палитра фона");
                Color background = Theme.ColorOr(tree.Background, Theme.TreeBackground), accent = Theme.CanvasAccent(tree.Accent);
                bool backgroundChanged = false, accentChanged = false;
                string picture = tree.Backdrop;
                var colors = new FlowLayoutPanel { Height = 42, WrapContents = false };
                ActionButton custom = null;
                custom = Ui.Button("Свой цвет", null, 115, 34, async () =>
                {
                    var color = await AppColorPicker.Choose(dialog, "Цвет фона", background);
                    if (color.ToArgb() != background.ToArgb()) { background = color; backgroundChanged = true; }
                    custom.Surface = Theme.CanvasBackground(background);
                    custom.ForeColor = Theme.CanvasText(custom.Surface);
                    custom.Invalidate();
                });
                string[] palette = Theme.Dark ? new[] { "#172837", "#1E3732", "#3D2B2A", "#322C44", "#35332B" } :
                    new[] { "#EAF7FE", "#E5F7ED", "#FBEFE9", "#F1EDFD", "#F5F4EC" };
                string[] names = { "Небо", "Мята", "Персик", "Лаванда", "Лён" };
                for (int i = 0; i < palette.Length; i++)
                {
                    Color color = ColorTranslator.FromHtml(palette[i]);
                    var swatch = Ui.Button("", null, 40, 34, () =>
                    {
                        background = color;
                        backgroundChanged = true;
                        custom.Surface = Theme.CanvasBackground(color);
                        custom.ForeColor = Theme.CanvasText(custom.Surface);
                        custom.Invalidate();
                    });
                    swatch.Surface = color;
                    swatch.AccessibleName = names[i];
                    colors.Controls.Add(swatch);
                }
                custom.Surface = Theme.CanvasBackground(background);
                custom.ForeColor = Theme.CanvasText(custom.Surface);
                colors.Controls.Add(custom);
                dialog.Add(colors);
                var accentButton = Ui.Button("Цвет линий и акцента", "tune", 200, 36, async () =>
                {
                    var color = await AppColorPicker.Choose(dialog, "Цвет линий и акцента", accent);
                    if (color.ToArgb() != accent.ToArgb()) { accent = color; accentChanged = true; }
                });
                dialog.Add(accentButton);
                ActionButton add = null;
                add = Ui.Button(String.IsNullOrEmpty(picture) ? "Выбрать фоновое изображение" : "Заменить фоновое изображение", "import", 270, 38, async () =>
                {
                    using (var picker = Ui.ImagePicker())
                        if (await picker.OpenAsync(dialog) == DialogResult.OK)
                            try { picture = Photos.Import(picker.FileName, 2000); add.Text = "Заменить фоновое изображение"; }
                            catch (Exception e) { AppNotice.Show(dialog, "Не удалось открыть изображение. " + e.Message); }
                });
                dialog.Add(add, 3);
                dialog.Add(Ui.Button("Убрать фоновое изображение", "close", 270, 36,
                    () => { picture = null; add.Text = "Выбрать фоновое изображение"; }));
                if (await dialog.OpenAsync(owner) == DialogResult.OK)
                    change(() =>
                    {
                        tree.Layout = layout.SelectedIndex; tree.Grid = grid.Checked; tree.Labels = labels.Checked;
                        if (backgroundChanged) tree.Background = ColorTranslator.ToHtml(background);
                        if (accentChanged) tree.Accent = ColorTranslator.ToHtml(accent);
                        tree.Backdrop = picture;
                    });
            }
        }
    }
}
