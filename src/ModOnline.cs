using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SimsLegacy
{
    internal static partial class ModOnline
    {
        private const string Deaderpool = "https://deaderpool-mccc.com/downloads.html";
        private const string Api = "https://api.github.com/";
        private static byte[] Fetch(string url, int limit, CancellationToken token, Action<WebHeaderCollection> readHeaders = null)
        {
            token.ThrowIfCancellationRequested();
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "SimsLegacyStudio/" + AppUpdates.CurrentVersion.ToString(3);
            request.Timeout = request.ReadWriteTimeout = 12000;
            request.AllowAutoRedirect = false;
            request.AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip;
            using (token.Register(request.Abort))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var input = response.GetResponseStream())
            using (var buffer = new MemoryStream())
            {
                if (response.StatusCode != HttpStatusCode.OK) throw new IOException("Источник перенаправил запрос.");
                if (readHeaders != null) readHeaders(response.Headers);
                var block = new byte[16384];
                int n;
                while ((n = input.Read(block, 0, block.Length)) > 0)
                {
                    if (buffer.Length + n > limit) throw new InvalidDataException("Слишком большой ответ сервера.");
                    buffer.Write(block, 0, n);
                }
                return buffer.ToArray();
            }
        }

        private static string Download(string url, CancellationToken token = default(CancellationToken),
            Action<WebHeaderCollection> readHeaders = null)
        {
            return System.Text.Encoding.UTF8.GetString(Fetch(url, 3000000, token, readHeaders)).TrimStart('\ufeff');
        }

        internal static bool ValidSource(string value)
        {
            return value == "MCCC" || value == "MC Woohoo" || (!String.IsNullOrEmpty(value) &&
                Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_-][A-Za-z0-9_.-]{0,99}\z"));
        }

        internal static string Page(string source)
        {
            if (!ValidSource(source)) throw new InvalidDataException("Проверьте источник обновлений.");
            return source.Contains("/") ? "https://github.com/" + source + "/releases" : Deaderpool;
        }

        internal static string Latest(string source)
        {
            string url = Page(source);
            return VersionFrom(source, Download(url == Deaderpool ? url : Api + "repos/" + source + "/releases/latest"));
        }

        internal static string VersionFrom(string source, string data)
        {
            if (source.Contains("/"))
            {
                var release = new JavaScriptSerializer().Deserialize<AppUpdates.Release>(data);
                if (release != null && !String.IsNullOrWhiteSpace(release.tag_name) && release.tag_name.Length <= 80) return release.tag_name;
            }
            else
            {
                var match = Regex.Match(data, (source == "MCCC" ? "MC Command Center" : "MC Woohoo") + @"\s+(\d{4}\.\d+\.\d+)");
                if (match.Success) return match.Groups[1].Value;
            }
            throw new InvalidDataException("Источник не указал версию.");
        }

        private static bool WebLink(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri) && (uri.Scheme == "https" || uri.Scheme == "http")
                && uri.UserInfo.Length == 0 && !uri.IsUnc && uri.Host.Length > 0;
        }

        internal static void Browse(string url)
        {
            if (!WebLink(url)) throw new InvalidDataException("Некорректная ссылка.");
            Process.Start(new ProcessStartInfo(new Uri(url).AbsoluteUri) { UseShellExecute = true });
        }
    }
}
