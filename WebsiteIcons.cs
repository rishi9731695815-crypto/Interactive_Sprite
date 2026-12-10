using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

internal static class WebsiteIcons
{
    private const int MaxImageBytes = 384 * 1024;
    private static readonly Regex LinkTag = new Regex(@"<link\b[^>]*>", RegexOptions.IgnoreCase);
    private static readonly Regex Attribute = new Regex(
        @"\b(?<key>rel|href|sizes)\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s>]+))",
        RegexOptions.IgnoreCase);
    private static readonly Regex IconSize = new Regex(@"(?<size>\d{1,4})x\d{1,4}", RegexOptions.IgnoreCase);

    internal static Bitmap BundledIcon(string address)
    {
        Uri site;
        if (!Uri.TryCreate(address, UriKind.Absolute, out site)) return null;
        string host = site.IdnHost;
        bool gmail = host == "gmail.com" || host == "www.gmail.com" ||
            host == "mail.google.com" || host == "gmail.google.com";
        bool supercell = host == "supercell.com" || host.EndsWith(".supercell.com", StringComparison.Ordinal);
        bool drive = host == "drive.google.com";
        if (!gmail && !supercell && !drive) return null;

        string asset = gmail ? "Brand.Gmail" : drive ? "Brand.Drive" : "Brand.Supercell";
        using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(asset))
            return Decode(resource, false);
    }
    internal static Bitmap Fetch(string address, string cacheFolder)
    {
        Uri original;
        if (!Uri.TryCreate(address, UriKind.Absolute, out original) || !IsWeb(original)) return null;
        var clean = new UriBuilder(original) { Query = "", Fragment = "", UserName = "", Password = "" };
        Uri page = clean.Uri;
        string key;
        using (var sha = SHA256.Create())
            key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(page.AbsoluteUri))).Replace("-", "");
        string cachedPath = Path.Combine(cacheFolder, key + ".png");

        try
        {
            if (File.Exists(cachedPath))
                using (var cached = File.OpenRead(cachedPath))
                {
                    Bitmap icon = Decode(cached, false);
                    if (icon != null) return icon;
                }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }

        Uri redirected;
        byte[] markup = Read(page, 256 * 1024, false, out redirected);
        var candidates = markup == null ? new List<Uri>() :
            FindIcons(Encoding.UTF8.GetString(markup), redirected);
        if (redirected != null) candidates.Add(new Uri(redirected, "/favicon.ico"));
        candidates.Add(new Uri(page, "/favicon.ico"));

        var seen = new HashSet<Uri>();
        foreach (Uri iconUrl in candidates)
        {
            if (seen.Count >= 7) break;
            if (!seen.Add(iconUrl)) continue;
            Uri final;
            byte[] data = Read(iconUrl, MaxImageBytes, true, out final);
            if (data == null || data.Length < 8) continue;
            bool ico = data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0;
            using (var input = new MemoryStream(data, false))
            {
                Bitmap icon = Decode(input, ico);
                if (icon == null) continue;
                SaveCache(icon, cachedPath);
                return icon;
            }
        }
        return null;
    }

    private static bool IsWeb(Uri uri)
    {
        return uri != null && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
            uri.UserInfo.Length == 0;
    }

    internal static List<Uri> FindIcons(string html, Uri page)
    {
        var candidates = new List<KeyValuePair<int, Uri>>();
        foreach (Match tag in LinkTag.Matches(html))
        {
            string rel = "", href = "", sizes = "";
            foreach (Match attr in Attribute.Matches(tag.Value))
            {
                string value = WebUtility.HtmlDecode(attr.Groups["value"].Value);
                switch (attr.Groups["key"].Value.ToLowerInvariant())
                {
                    case "rel": rel = value; break;
                    case "href": href = value; break;
                    case "sizes": sizes = value; break;
                }
            }

            string[] tokens = rel.ToLowerInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            bool apple = Array.Exists(tokens, token => token == "apple-touch-icon" || token == "apple-touch-icon-precomposed");
            if (!apple && !Array.Exists(tokens, token => token == "icon")) continue;
            Uri uri;
            if (string.IsNullOrWhiteSpace(href) || !Uri.TryCreate(page, href.Trim(), out uri) ||
                !IsWeb(uri) || uri.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                continue;

            int size = 0;
            foreach (Match match in IconSize.Matches(sizes))
                size = Math.Max(size, int.Parse(match.Groups["size"].Value));
            int rank = Math.Min(256, size) + (apple ? 12 : 0);
            candidates.Add(new KeyValuePair<int, Uri>(rank, uri));
        }
        candidates.Sort((a, b) => b.Key.CompareTo(a.Key));
        return candidates.ConvertAll(candidate => candidate.Value);
    }

    private static byte[] Read(Uri uri, int limit, bool complete, out Uri final)
    {
        final = null;
        try
        {
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.MaximumAutomaticRedirections = 4;
            request.Timeout = 2600;
            request.ReadWriteTimeout = 1800;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.UserAgent = "DesktopPet/1.0 (website icon)";
            request.Accept = complete ? "image/*,*/*;q=0.3" : "text/html,*/*;q=0.3";
            using (var response = (HttpWebResponse)request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (var data = new MemoryStream())
            {
                if (response.StatusCode != HttpStatusCode.OK || !IsWeb(response.ResponseUri) ||
                    (complete && response.ContentLength > limit)) return null;
                final = response.ResponseUri;
                var buffer = new byte[4096];
                while (data.Length < limit)
                {
                    int count = stream.Read(buffer, 0, Math.Min(buffer.Length, limit - (int)data.Length));
                    if (count == 0) return data.ToArray();
                    data.Write(buffer, 0, count);
                }
                return complete ? null : data.ToArray();
            }
        }
        catch (WebException) { return null; }
        catch (IOException) { return null; }
    }

    private static Bitmap Decode(Stream data, bool ico)
    {
        try
        {
            if (ico)
                using (var icon = new Icon(data, 96, 96))
                    return icon.ToBitmap();
            using (Image image = Image.FromStream(data, false, true))
            {
                if (image.Width > 1024 || image.Height > 1024) return null;
                return new Bitmap(image);
            }
        }
        catch (ArgumentException) { return null; }
        catch (System.Runtime.InteropServices.ExternalException) { return null; }
    }

    private static void SaveCache(Bitmap icon, string path)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            icon.Save(temporary, System.Drawing.Imaging.ImageFormat.Png);
            if (!File.Exists(path)) File.Move(temporary, path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (System.Runtime.InteropServices.ExternalException) { }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

