using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace SimsLegacy
{
    internal static partial class ModOnline
    {
        private const string Mts = "https://modthesims.info";
        private const string Tsr = "https://www.thesimsresource.com";
        private const string Updates = "https://sims4updates.net";
        internal static readonly string[] Catalogs = { "Все каталоги", "Mod The Sims", "The Sims Resource", "Sims 4 Updates" };

        internal sealed class Hit
        {
            internal string Title, Author, Source, Url, Picture, LargePicture, Description, Category, Date, Size;
            public override string ToString() { return Title; }
        }

        // Catalogs index English names. Preserve creator names and unknown words as typed.
        private static readonly Dictionary<string, string> Vocabulary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "прическа", "hair" }, { "прически", "hair" }, { "волосы", "hair" },
            { "платье", "dress" }, { "платья", "dress" }, { "одежда", "clothing" }, { "одежду", "clothing" },
            { "обувь", "shoes" }, { "туфли", "shoes" }, { "джинсы", "jeans" }, { "юбка", "skirt" },
            { "очки", "glasses" }, { "макияж", "makeup" }, { "глаза", "eyes" }, { "кожа", "skin" },
            { "мебель", "furniture" }, { "диван", "sofa" }, { "диваны", "sofa" }, { "кровать", "bed" },
            { "стул", "chair" }, { "кухня", "kitchen" }, { "кухню", "kitchen" }, { "спальня", "bedroom" },
            { "дом", "house" }, { "дома", "house" }, { "участок", "lot" }, { "школа", "school" }, { "школу", "school" },
            { "карьера", "career" }, { "карьеры", "career" }, { "карьеру", "career" }, { "работу", "career" },
            { "отношения", "relationship" }, { "романтика", "romance" }, { "романтику", "romance" },
            { "беременность", "pregnancy" }, { "роды", "birth" }, { "реализм", "realistic" },
            { "черты", "trait" }, { "навыки", "skill" }, { "семья", "family" }, { "семью", "family" },
            { "дети", "child" }, { "детей", "child" }, { "детские", "child" }, { "младенцы", "infant" },
            { "малыши", "toddler" }, { "подростки", "teen" }, { "питомцы", "pets" }, { "животные", "pets" },
            { "мужские", "male" }, { "женские", "female" }, { "длинные", "long" }, { "короткие", "short" },
            { "позы", "poses" }, { "анимации", "animation" }, { "моды", "mods" }
        };

        internal static string Term(string query)
        {
            string term = Regex.Replace((query ?? "").Trim().Replace('ё', 'е').Replace('Ё', 'Е'), @"\s+", " ");
            term = Regex.Replace(term, @"^моды?\s+(?:на\s+|для\s+)?", "", RegexOptions.IgnoreCase);
            term = Regex.Replace(term, @"\bчерт[аыу] характера\b", "trait", RegexOptions.IgnoreCase);
            term = Regex.Replace(term, @"\b[а-я]+\b", m =>
            {
                string word;
                return Vocabulary.TryGetValue(m.Value, out word) ? word : m.Value;
            }, RegexOptions.IgnoreCase);
            if (term.Length > 120 || !Regex.IsMatch(term, @"[\p{L}\d]")) throw new InvalidDataException("Введите название мода или выберите пример.");
            return term;
        }

        internal sealed class SearchBatch
        {
            internal readonly List<Hit> Items;
            internal readonly bool HasMore;

            internal SearchBatch(List<Hit> items, bool hasMore)
            {
                Items = items;
                HasMore = hasMore;
            }
        }

        internal static string SearchUrl(int source, string term, int page = 1)
        {
            if (page < 1) throw new ArgumentOutOfRangeException("page");
            string q = Uri.EscapeDataString(term);
            switch (source)
            {
                case 1: return Mts + "/downloads/ts4/?showType=1&tag=" + q + "&p=" + page;
                case 2: return Tsr + "/downloads/browse/category/sims4/search/" + q + "/" + (page > 1 ? "page/" + page + "/" : "");
                case 3: return Updates + "/wp-json/wp/v2/posts?search=" + q + "&per_page=24&_fields=link,title,content,date&page=" + page;
                default: throw new ArgumentOutOfRangeException("source");
            }
        }

        internal static SearchBatch Search(int source, string term, int page, CancellationToken token)
        {
            WebHeaderCollection headers = null;
            var data = Download(SearchUrl(source, term, page), token, h => headers = h);
            return new SearchBatch(Parse(source, term, data), HasNext(source, page, data, headers));
        }

        // A catalog page can contain fewer matches after filtering and deduplication.
        // Use the site's pagination instead of counting the visible cards.
        internal static bool HasNext(int source, int page, string data, WebHeaderCollection headers)
        {
            int total;
            if (source == 3)
            {
                if (Int32.TryParse(headers["X-WP-TotalPages"], out total)) return page < total;
                if (headers["Link"] != null) return headers["Link"].Contains("rel=\"next\"");
                return Regex.Matches(data, @"""link""\s*:\s*""https:").Count >= 24;
            }
            string current = MatchText(data, source == 1 ? @"\bPage\s+(\d+)\s+of\s+\d+" : @"\bvar\s+currentPage\s*=\s*(\d+)");
            int actual;
            if (Int32.TryParse(current, out actual) && actual != page)
                throw new InvalidDataException("Каталог вернул другую страницу.");
            string last = MatchText(data, source == 1 ? @"\bPage\s+\d+\s+of\s+(\d+)" : @"\bvar\s+totalPages\s*=\s*(\d+)");
            if (Int32.TryParse(last, out total)) return page < total;
            return data.Contains("/page/" + (page + 1) + "/");
        }

        internal static List<Hit> Parse(int source, string term, string data)
        {
            var entries = source == 1 ? ReadMts(data) : source == 2 ? ReadTsr(data) : ReadUpdates(data);
            // WordPress also matches HTML attributes and, for example, "chair" for "hair".
            var words = Regex.Matches(term, @"[\p{L}\d]+").Cast<Match>().Select(m => m.Value).ToList();
            return entries.Where(h => !String.IsNullOrWhiteSpace(h.Title) && (source != 3 ||
                    words.All(w => Regex.IsMatch(String.Join(" ", h.Title, h.Author, h.Category, h.Description),
                        @"\b" + Regex.Escape(w), RegexOptions.IgnoreCase))))
                .GroupBy(h => h.Url, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .OrderByDescending(h => Rank(h, term)).ToList();
        }

        internal static int Rank(Hit hit, string term)
        {
            if (String.Equals(hit.Title, term, StringComparison.OrdinalIgnoreCase)) return 4;
            if (Regex.IsMatch(hit.Title, @"\b" + Regex.Escape(term), RegexOptions.IgnoreCase)) return 3;
            if ((hit.Author ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if ((hit.Category ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            return 0;
        }

        internal sealed class SearchIndex
        {
            private readonly HashSet<string> urls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, string> originals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            internal List<Hit> Add(IEnumerable<Hit> hits, string term)
            {
                var results = new List<Hit>();
                foreach (var hit in hits.OrderByDescending(h => Rank(h, term)))
                {
                    if (!urls.Add(hit.Url)) continue;
                    if (!String.IsNullOrWhiteSpace(hit.Author))
                    {
                        string name = hit.Title.Trim() + "\n" + hit.Author.Trim();
                        string source;
                        if (originals.TryGetValue(name, out source) && source != hit.Source) continue;
                        originals[name] = hit.Source;
                    }
                    results.Add(hit);
                }
                return results;
            }
        }

        private static string Clean(string html)
        {
            var text = Regex.Replace(html ?? "", @"<[^>]*>", " ");
            return Regex.Replace(WebUtility.HtmlDecode(text), @"\s+", " ").Trim();
        }

        private static string MatchText(string data, string pattern)
        {
            return Regex.Match(data, pattern, RegexOptions.Singleline | RegexOptions.IgnoreCase).Groups[1].Value;
        }

        private static IEnumerable<Hit> ReadMts(string data)
        {
            foreach (Match m in Regex.Matches(data, @"<li\b[^>]*class=""smol-card-component""[^>]*>(.*?)</li>", RegexOptions.Singleline))
            {
                string card = m.Groups[1].Value;
                var link = Regex.Match(card, @"href=['""](/d/\d+/[\w.-]+\.html)['""][^>]*>([^<]+)</a>");
                if (!link.Success) continue;
                string image = MatchText(card, @"<img [^>]*class=['""]featuredimage['""][^>]*src=['""]([^'""]+)");
                if (image.StartsWith("//")) image = "https:" + image;
                string description = Clean(MatchText(card, @"class=""downloadPreview""[^>]*>(.*?)</p>"));
                yield return new Hit {
                    Title = Clean(link.Groups[2].Value), Url = Mts + link.Groups[1].Value, Picture = image,
                    Author = Clean(MatchText(card, @"class=""downloadcreatorname""[^>]*>(.*?)</span>")),
                    Category = Clean(MatchText(card, @"class=""forumtitles""[^>]*>(.*?)</p>")),
                    Description = Regex.Replace(description, @"\s*more\.\.\.$", ""), Source = Catalogs[1]
                };
            }
        }

        private sealed class TsrItem
        {
            public string game { get; set; }
            public string ID { get; set; }
            public string title { get; set; }
            public string description { get; set; }
            public string creatorName { get; set; }
            public string creator { get; set; }
            public string PrimaryCategory { get; set; }
            public string title_urlVersion { get; set; }
            public string FileSize_nice { get; set; }
            public string publishDate { get; set; }
        }

        private static IEnumerable<Hit> ReadTsr(string data)
        {
            var serializer = new JavaScriptSerializer();
            foreach (Match m in Regex.Matches(data, @"\bdata-item=""(\{[^""]+\})"""))
            {
                TsrItem item;
                try { item = serializer.Deserialize<TsrItem>(WebUtility.HtmlDecode(m.Groups[1].Value)); }
                catch (ArgumentException) { continue; }
                catch (InvalidOperationException) { continue; }
                if (item == null || item.game != "sims4" || !Regex.IsMatch(item.ID ?? "", @"^\d+$") ||
                    !Regex.IsMatch(item.PrimaryCategory ?? "", @"^sims4[-\w]*$") || String.IsNullOrWhiteSpace(item.title_urlVersion)) continue;
                string snippet = data.Substring(m.Index + m.Length, Math.Min(1400, data.Length - m.Index - m.Length));
                string image = MatchText(snippet, @"url\(['""](/scaled/\d+/w-\d+h-\d+-\d+\.jpg)['""]\)");
                long seconds;
                string date = Int64.TryParse(item.publishDate, out seconds) && seconds > 0 && seconds < 4102444800L ?
                    new DateTime(1970, 1, 1).AddSeconds(seconds).ToString("dd.MM.yyyy") : "";
                yield return new Hit {
                    Title = Clean(item.title), Author = Clean(item.creatorName ?? item.creator), Description = Clean(item.description),
                    Category = item.PrimaryCategory.Replace("sims4-", "").Replace('-', ' '), Source = Catalogs[2],
                    Size = item.FileSize_nice, Date = date, Picture = image.Length > 0 ? Tsr + image : null,
                    LargePicture = image.Length > 0 ? Tsr + Regex.Replace(image, @"w-\d+h-\d+", "w-600h-450") : null,
                    Url = Tsr + "/downloads/details/category/" + item.PrimaryCategory + "/title/" +
                        Uri.EscapeDataString(item.title_urlVersion) + "/id/" + item.ID + "/"
                };
            }
        }

        private sealed class Rendered { public string rendered { get; set; } }
        private sealed class Post
        {
            public Rendered title { get; set; }
            public Rendered content { get; set; }
            public string link { get; set; }
            public string date { get; set; }
        }

        private static IEnumerable<Hit> ReadUpdates(string data)
        {
            foreach (var post in new JavaScriptSerializer().Deserialize<Post[]>(data) ?? new Post[0])
            {
                if (post == null || post.title == null || post.content == null ||
                    !Regex.IsMatch(post.link ?? "", @"\Ahttps://sims4updates\.net/[\w-]+/[\w%-]+/\z")) continue;
                var title = Clean(post.title.rendered);
                string body = post.content.rendered ?? "";
                string image = MatchText(body, @"<img\b[^>]*\bsrc=['""]([^'""]+)['""]");
                var names = Regex.Match(title, @"^(.+?) by (.+?)(?: at .+)?$", RegexOptions.IgnoreCase);
                DateTime date;
                yield return new Hit {
                    Title = names.Success ? names.Groups[1].Value : Regex.Replace(title, " at [^@]+$", ""),
                    Author = names.Success ? names.Groups[2].Value : "", Url = post.link, Source = Catalogs[3],
                    Category = new Uri(post.link).Segments[1].TrimEnd('/').Replace('-', ' '),
                    Picture = WebUtility.HtmlDecode(image), Description = Clean(body),
                    Date = DateTime.TryParse(post.date, out date) ? date.ToString("dd.MM.yyyy") : ""
                };
            }
        }

        internal static bool IsPreview(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
                ((uri.Host == "www.thesimsresource.com" && uri.AbsolutePath.StartsWith("/scaled/")) ||
                 (uri.Host == "sims4updates.net" && uri.AbsolutePath.StartsWith("/wp-content/uploads/")) ||
                 (Regex.IsMatch(uri.Host, @"^thumbs\d*\.modthesims2\.com$") && uri.AbsolutePath.StartsWith("/img/")));
        }

        internal static string Details(Hit hit, CancellationToken token)
        {
            if (!hit.Url.StartsWith(Mts + "/d/", StringComparison.Ordinal)) return hit.Description;
            string data = Download(hit.Url, token);
            int start = data.IndexOf("id=\"actualcontent1\">", StringComparison.Ordinal);
            if (start < 0) return hit.Description;
            start += "id=\"actualcontent1\">".Length;
            int end = data.IndexOf("id=\"adslot-download-belowdescription\"", start, StringComparison.Ordinal);
            if (end < 0) return hit.Description;
            string block = data.Substring(start, end - start);
            int lastTag = block.LastIndexOf('<');
            if (lastTag >= 0) block = block.Substring(0, lastTag);
            string text = String.Join("\r\n\r\n", Regex.Split(block, @"(?i)<br\s*/?>|</p>").Select(Clean)
                .Where(s => s.Length > 0 && s != hit.Title));
            return text.Length == 0 ? hit.Description : text;
        }

        internal static Bitmap Preview(string url, CancellationToken token, int maxSide = 1200)
        {
            if (!IsPreview(url)) return null;
            byte[] data = Fetch(url, 3000000, token);
            if (data.Length < 8 || !((data[0] == 137 && data[1] == 80) || (data[0] == 255 && data[1] == 216))) return null;
            using (var stream = new MemoryStream(data))
            using (var original = Image.FromStream(stream, false, false))
            {
                if ((long)original.Width * original.Height > 6000000) return null;
                double scale = Math.Min(1, (double)maxSide / Math.Max(original.Width, original.Height));
                return new Bitmap(original, Math.Max(1, (int)(original.Width * scale)), Math.Max(1, (int)(original.Height * scale)));
            }
        }
    }
}
