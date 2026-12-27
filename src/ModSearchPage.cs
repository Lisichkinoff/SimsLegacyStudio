using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed class ModSearchPage : Dialog
    {
        private const int PageSize = 6;
        private readonly Panel content = new Panel { BackColor = Theme.White };
        private readonly Label heading = Ui.Label("Поиск", 14, Theme.Ink, false, true);
        private readonly Label status = Ui.Label("", 13, Theme.Muted);
        private readonly Label note = Ui.Label("", 13, Theme.Muted);
        private readonly Label position = Ui.Label("", 13, Theme.Ink, false, true);
        private readonly AppField input;
        private readonly AppChoice catalog = new AppChoice("Каталог", ModOnline.Catalogs, 0);
        private readonly ActionButton search, previous, next, topics, more;
        private readonly ResultCard[] cards = new ResultCard[PageSize];
        private readonly Dictionary<string, Bitmap> images = new Dictionary<string, Bitmap>();
        private readonly List<ModOnline.Hit[]> pages = new List<ModOnline.Hit[]>();
        private readonly Dictionary<int, int> nextPages = new Dictionary<int, int>();
        private ModOnline.SearchIndex index;
        private string term, catalogName;
        private int loaded;
        private CancellationTokenSource request, thumbnails;
        private int page;
        private readonly Func<int, string, int, CancellationToken, ModOnline.SearchBatch> lookup;
        private readonly Action<string> browse;
        internal Func<ModOnline.Hit, bool, bool> Favorite;

        internal ModSearchPage(string text, Func<int, string, int, CancellationToken, ModOnline.SearchBatch> provider = null,
            Action<string> openUrl = null)
            : base("Поиск модов", 940, 630, "", null)
        {
            lookup = provider ?? ModOnline.Search;
            browse = openUrl ?? ModOnline.Browse;
            input = new AppField("Название мода, автор или ключевое слово", text);
            input.Input.MaxLength = 120;
            input.Input.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                if (request == null) search.PerformClick();
            };
            search = Ui.Button("Найти", null, 126, 37, Find, true);
            topics = Ui.Button("Все темы", null, 108, 32, () =>
            {
                ResetResults();
                input.Input.Clear();
                Suggestions();
                input.Input.Focus();
            });
            previous = Ui.Button("‹", null, 42, 34, () => Display(page - 1));
            next = Ui.Button("›", null, 42, 34, Forward);
            more = Ui.Button("Ещё моды", "plus", 150, 34, LoadMore);
            previous.AccessibleName = "Предыдущая страница";
            next.AccessibleName = "Следующая страница";
            position.TextAlign = ContentAlignment.MiddleCenter;
            status.UseMnemonic = note.UseMnemonic = false;
            content.Controls.AddRange(new Control[] { input, catalog, search, topics, heading, status, note, position, previous, next, more });
            for (int i = 0; i < PageSize; i++)
            {
                var card = new ResultCard();
                cards[i] = card;
                card.Click += (s, e) =>
                {
                    if (card.Hit != null) ShowDetails(card.Hit);
                    else if (request == null) { input.Input.Text = card.Text; Find(); }
                };
                content.Controls.Add(card);
            }
            content.Resize += (s, e) => ArrangeResults();
            note.TextChanged += (s, e) => ArrangeResults();
            SetWorkspace(content);
            Suggestions();
        }

        private void ArrangeResults()
        {
            int w = content.Width, h = content.Height;
            heading.SetBounds(2, 0, 54, 37);
            search.Location = new Point(w - search.Width, 0);
            catalog.SetBounds(search.Left - 223, 0, 214, 37);
            input.SetBounds(60, 0, catalog.Left - 70, 37);
            status.SetBounds(3, 43, w - 120, 30);
            topics.Location = new Point(w - topics.Width, 40);
            int footer = note.Text.Length == 0 ? 0 : 46;
            note.Visible = footer > 0;
            int cw = (w - 12) / 2, ch = (h - 76 - footer - 20) / 3;
            for (int i = 0; i < cards.Length; i++)
                cards[i].SetBounds(i % 2 * (cw + 12), 76 + i / 2 * (ch + 10), cw, ch);
            note.SetBounds(2, h - 36, w - 402, 36);
            more.Location = new Point(w - 390, h - 34);
            previous.Location = new Point(w - 225, h - 34);
            position.SetBounds(w - 183, h - 34, 141, 34);
            next.Location = new Point(w - 42, h - 34);
        }

        private void Suggestions()
        {
            status.Text = "Введите название мода или выберите тему для поиска";
            note.Text = "";
            topics.Visible = false;
            string[] labels = { "Карьеры", "Причёски", "Черты характера", "Платья", "Беременность", "Мебель" };
            string[] icons = { "chronicle", "person", "spark", "gem", "heart", "folder" };
            for (int i = 0; i < cards.Length; i++) cards[i].Topic(labels[i], icons[i]);
            previous.Visible = next.Visible = position.Visible = more.Visible = false;
        }

        private void ResetResults()
        {
            StopImages();
            foreach (var card in cards) card.ShowHit(null);
            ClearImages();
            nextPages.Clear();
            pages.Clear();
            index = new ModOnline.SearchIndex();
            page = loaded = 0;
        }

        private void ClearImages()
        {
            foreach (var bitmap in images.Values) if (bitmap != null) bitmap.Dispose();
            images.Clear();
        }

        private void Find()
        {
            if (request != null) { request.Cancel(); return; }
            try { term = ModOnline.Term(input.Input.Text); }
            catch (InvalidDataException ex) { status.Text = ex.Message; return; }
            ResetResults();
            int source = catalog.SelectedIndex;
            catalogName = catalog.Text;
            for (int id = 1; id < ModOnline.Catalogs.Length; id++)
                if (source == 0 || source == id) nextPages.Add(id, 1);
            LoadMore();
        }

        private void Forward()
        {
            if (page + 1 < pages.Count) Display(page + 1);
            else LoadMore();
        }

        private async void LoadMore()
        {
            if (request != null || nextPages.Count == 0) return;
            int firstNew = pages.Count;
            var sources = nextPages.ToArray();
            using (var pending = new CancellationTokenSource())
            {
                request = pending;
                var token = pending.Token;
                search.Text = "Остановить";
                catalog.Enabled = input.Enabled = topics.Enabled = false;
                previous.Enabled = next.Enabled = more.Enabled = false;
                previous.Visible = next.Visible = position.Visible = more.Visible = topics.Visible = false;
                status.Text = "Ищем «" + term + "» в каталогах…";
                note.Text = firstNew == 0 ? "Собираем карточки модов" : "Загружаем следующие страницы…";
                var tasks = sources.Select(source => Task.Run(() =>
                {
                    try { return lookup(source.Key, term, source.Value, token); }
                    catch (Exception) { return null; }
                })).ToArray();
                var batches = await Task.WhenAll(tasks);
                request = null;
                if (IsDisposed || Disposing) return;
                search.Text = "Найти";
                catalog.Enabled = input.Enabled = topics.Enabled = more.Enabled = true;
                if (token.IsCancellationRequested)
                {
                    if (firstNew == 0)
                    {
                        Suggestions();
                        status.Text = "Поиск остановлен";
                    }
                    else
                    {
                        note.Text = "Загрузка остановлена. Можно продолжить.";
                        Display(page);
                    }
                    return;
                }

                // Commit only complete responses. Failed catalogs retry their own page.
                var failed = new List<string>();
                var incoming = new List<ModOnline.Hit>();
                for (int i = 0; i < batches.Length; i++)
                {
                    int id = sources[i].Key;
                    var batch = batches[i];
                    if (batch == null) { failed.Add(ModOnline.Catalogs[id]); continue; }
                    if (batch.HasMore) nextPages[id]++;
                    else nextPages.Remove(id);
                    incoming.AddRange(batch.Items);
                }
                var fresh = index.Add(incoming, term);
                loaded += fresh.Count;
                // Keep the last partially filled page stable when new results arrive.
                for (int i = 0; i < fresh.Count; i += PageSize)
                    pages.Add(fresh.GetRange(i, Math.Min(PageSize, fresh.Count - i)).ToArray());

                string missing = String.Join(", ", failed);
                if (pages.Count == 0 && nextPages.Count == failed.Count)
                {
                    Suggestions();
                    status.Text = missing == "" ? "По запросу «" + term + "» ничего не найдено. Попробуйте другое название или тему." :
                        "Нет результатов. Не удалось проверить " + missing + ".";
                    return;
                }
                more.Text = nextPages.Count == failed.Count ? "Повторить" : "Ещё моды";
                note.Text = missing != "" ? "Недоступны " + missing :
                    fresh.Count == 0 && nextPages.Count > 0 ? "На этих страницах нет новых модов. Листайте дальше." :
                    nextPages.Count == 0 ? "Все доступные результаты загружены." :
                    "На последней странице стрелка вправо загрузит ещё моды.";
                Display(fresh.Count > 0 ? firstNew : page);
            }
        }

        private void Display(int number)
        {
            if (request != null || number < 0 || (number > 0 && number >= pages.Count)) return;
            StopImages();
            thumbnails = new CancellationTokenSource();
            page = number;
            status.Text = "«" + term + "»   ·   Загружено " + loaded + "   ·   " + catalogName;
            topics.Visible = true;
            more.Visible = nextPages.Count > 0;
            previous.Visible = next.Visible = position.Visible = pages.Count > 1 || (pages.Count == 1 && more.Visible);
            previous.Enabled = page > 0;
            next.Enabled = page + 1 < pages.Count || nextPages.Count > 0;
            position.Text = pages.Count == 0 ? "" : (number + 1) + " из " + pages.Count + (nextPages.Count > 0 ? "+" : "");
            var entries = pages.Count == 0 ? new ModOnline.Hit[0] : pages[page];
            for (int i = 0; i < cards.Length; i++) cards[i].ShowHit(entries.ElementAtOrDefault(i));
            // Bound bitmap memory independently of the number of pages visited.
            if (images.Count >= 36) ClearImages();
            for (int i = 0; i < entries.Length; i++)
                if (ModOnline.IsPreview(entries[i].Picture)) LoadPreview(cards[i], entries[i].Picture, thumbnails.Token);
        }

        private async void LoadPreview(ResultCard card, string url, CancellationToken token)
        {
            Bitmap image;
            if (!images.TryGetValue(url, out image))
            {
                try { image = await Task.Run(() => ModOnline.Preview(url, token, 320)); }
                catch (Exception) { return; }
                if (token.IsCancellationRequested || images.ContainsKey(url))
                {
                    if (image != null) image.Dispose();
                    if (token.IsCancellationRequested) return;
                    image = images[url];
                }
                else images[url] = image;
            }
            card.Preview = image;
            card.Invalidate();
        }

        private async void ShowDetails(ModOnline.Hit hit)
        {
            using (var detail = new Dialog("Карточка мода", 900, 600, "", null))
            using (var pending = new CancellationTokenSource())
            {
                var block = new Panel { BackColor = Theme.White };
                var preview = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Paper };
                var title = Ui.Label(hit.Title, 23, Theme.Ink, true);
                var author = Ui.Label(String.Join("  ·  ", new[] { hit.Author, hit.Source, hit.Date, hit.Size }
                    .Where(s => !String.IsNullOrWhiteSpace(s))), 14, Theme.Green, false, true);
                var category = Ui.Label(hit.Category ?? "", 14, Theme.Muted);
                title.UseMnemonic = author.UseMnemonic = category.UseMnemonic = false;
                var body = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                    BackColor = Theme.White, ForeColor = Theme.Ink, Font = Theme.Font(15), AccessibleName = "Описание мода",
                    Text = String.IsNullOrWhiteSpace(hit.Description) ? "В каталоге нет описания." : hit.Description };
                var open = Ui.Button("Открыть на сайте", "export", 180, 38, () =>
                {
                    try { browse(hit.Url); }
                    catch (Exception ex) { AppNotice.Show(detail, ex.Message, "Не удалось открыть сайт"); }
                }, true);
                ActionButton star = null;
                if (Favorite != null)
                {
                    star = Ui.Button(Favorite(hit, false) ? "Убрать из избранного" : "В избранное", "heart", 203, 38, () =>
                    {
                        try { star.Text = Favorite(hit, true) ? "Убрать из избранного" : "В избранное"; }
                        catch (Exception ex) { AppNotice.Show(detail, ex.Message); }
                    });
                    block.Controls.Add(star);
                }
                var address = new TextBox { Text = hit.Url, ReadOnly = true, BorderStyle = BorderStyle.None,
                    BackColor = Theme.White, ForeColor = Theme.Muted, Font = Theme.Font(13), AccessibleName = "Ссылка на мод" };
                block.Controls.AddRange(new Control[] { preview, title, author, category, body, open, address });
                block.Resize += (s, e) =>
                {
                    int w = block.Width, h = block.Height, left = w * 43 / 100;
                    preview.SetBounds(0, 0, left - 21, h - 54);
                    title.SetBounds(left, 0, w - left, 65);
                    author.SetBounds(left, 69, w - left, 37);
                    category.SetBounds(left, 109, w - left, 30);
                    body.SetBounds(left, 150, w - left, h - 208);
                    address.SetBounds(1, h - 28, w - open.Width - (star == null ? 19 : 224), 28);
                    open.Location = new Point(w - open.Width, h - 38);
                    if (star != null) star.Location = new Point(open.Left - 211, open.Top);
                };
                detail.SetWorkspace(block);
                var closed = detail.OpenAsync(this);
                LoadDetails(hit, preview, body, pending.Token);
                await closed;
                pending.Cancel();
                if (preview.Image != null) preview.Image.Dispose();
            }
        }

        private async void LoadDetails(ModOnline.Hit hit, PictureBox preview, TextBox body, CancellationToken token)
        {
            Bitmap thumb;
            if (hit.Picture != null && images.TryGetValue(hit.Picture, out thumb) && thumb != null) preview.Image = new Bitmap(thumb);
            if (preview.Image == null || hit.LargePicture != null)
            {
                try
                {
                    var image = await Task.Run(() => ModOnline.Preview(hit.LargePicture ?? hit.Picture, token));
                    if (image != null)
                    {
                        if (token.IsCancellationRequested) { image.Dispose(); return; }
                        var old = preview.Image;
                        preview.Image = image;
                        if (old != null) old.Dispose();
                    }
                }
                catch (Exception) { /* Keep the small preview when a larger one is unavailable. */ }
            }
            if (token.IsCancellationRequested) return;
            if (preview.Image == null) preview.Controls.Add(new Label { Text = "Нет превью", Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Muted });
            try
            {
                var full = await Task.Run(() => ModOnline.Details(hit, token));
                if (!token.IsCancellationRequested && !String.IsNullOrWhiteSpace(full)) body.Text = full;
            }
            catch (Exception) { /* The description from search remains available offline. */ }
        }

        private void StopImages()
        {
            if (thumbnails == null) return;
            thumbnails.Cancel();
            thumbnails.Dispose();
            thumbnails = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (request != null) request.Cancel();
                StopImages();
                ClearImages();
            }
            base.Dispose(disposing);
        }

        private sealed class ResultCard : Button
        {
            internal ModOnline.Hit Hit;
            internal Image Preview;
            private string icon;
            private bool hover;

            internal ResultCard()
            {
                Cursor = Cursors.Hand;
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            }

            internal void Topic(string topic, string glyph)
            {
                Hit = null;
                Preview = null;
                icon = glyph;
                Text = AccessibleName = topic;
                Visible = true;
                Invalidate();
            }

            internal void ShowHit(ModOnline.Hit hit)
            {
                Hit = hit;
                Preview = null;
                Text = AccessibleName = hit == null ? "" : hit.Title;
                Visible = hit != null;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.White);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var box = new RectangleF(1, 1, Width - 3, Height - 3);
                Theme.Fill(g, hover ? Theme.SoftGreen : Theme.White, box, 15);
                Theme.Border(g, hover || Focused ? Theme.Green : Theme.Line, box, 15);
                int size = Math.Min(Height - 16, Width / 3), x = size + 22;
                var area = new RectangleF(9, (Height - size) / 2, size, size);
                if (Preview != null)
                {
                    using (var path = Theme.Rounded(area, 10))
                    {
                        var state = g.Save();
                        g.SetClip(path);
                        Photos.Cover(g, Preview, area);
                        g.Restore(state);
                    }
                }
                else
                {
                    Theme.Fill(g, Hit == null ? Theme.SoftGreen : Theme.Paper, area, 10);
                    Theme.Icon(g, Hit == null ? icon : "photo", RectangleF.Inflate(area, -size * .30f, -size * .30f), Theme.TreeAccent);
                }
                int w = Width - x - 13, mid = Height / 2;
                using (var title = Theme.Font(17, FontStyle.Bold))
                using (var meta = Theme.Font(13))
                {
                    if (Hit == null)
                    {
                        Theme.Text(g, Text, title, Theme.Ink, new RectangleF(x, mid - 24, w, 26));
                        Theme.Text(g, "Найти в каталоге", meta, Theme.Green, new RectangleF(x, mid + 3, w, 23));
                        return;
                    }
                    Theme.Text(g, Hit.Source, meta, Theme.Green, new RectangleF(x, mid - 35, w, 20));
                    Theme.Text(g, Hit.Title, title, Theme.Ink, new RectangleF(x, mid - 14, w, 28));
                    Theme.Text(g, String.IsNullOrWhiteSpace(Hit.Author) ? Hit.Category : Hit.Author, meta, Theme.Muted,
                        new RectangleF(x, mid + 15, w, 22));
                }
            }
        }
    }
}
