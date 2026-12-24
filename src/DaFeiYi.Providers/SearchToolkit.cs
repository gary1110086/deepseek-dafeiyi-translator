using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DaFeiYi.Core;

namespace DaFeiYi.Providers;

public sealed class SearchToolkit
{
    private const string BrowserUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string ApiUa = "DaFeiYi/3.1 (https://github.com/gary1110086/deepseek-dafeiyi-translator)";
    private const int MaxPageBytes = 256 * 1024;

    private static readonly HttpClient SharedHttp = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    private static readonly HttpClient SharedPinnedPublicHttp = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = async (ctx, ct) =>
        {
            var addrs = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, ct).ConfigureAwait(false);
            if (addrs.Length == 0 || addrs.Any(UrlSafetyPolicy.IsPrivateOrLoopback))
                throw new ArgumentException("目标域名解析到内网或本机地址，已拦截连接。");
            Exception? lastErr = null;
            foreach (var ip in addrs)
            {
                var sock = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await sock.ConnectAsync(ip, ctx.DnsEndPoint.Port, ct).ConfigureAwait(false);
                    return new NetworkStream(sock, ownsSocket: true);
                }
                catch (Exception ex) { sock.Dispose(); lastErr = ex; }
            }
            throw lastErr ?? new HttpRequestException("无法连接到目标公网服务器。");
        }
    }) { Timeout = Timeout.InfiniteTimeSpan };

    private static readonly HttpClient SharedLoopbackHttp = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    private readonly HttpClient _http;
    private readonly HttpClient _publicFetchHttp;
    private readonly HttpClient _loopbackHttp;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _dnsResolver;

    public SearchToolkit(HttpMessageHandler? handler = null, Func<string, CancellationToken, Task<IPAddress[]>>? dnsResolver = null)
    {
        if (handler is not null)
        {
            _http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
            _publicFetchHttp = _http;
            _loopbackHttp = _http;
        }
        else
        {
            _http = SharedHttp;
            _publicFetchHttp = SharedPinnedPublicHttp;
            _loopbackHttp = SharedLoopbackHttp;
        }

        _dnsResolver = dnsResolver ?? ((host, ct) => Dns.GetHostAddressesAsync(host, ct));
    }

    private HttpClient ClientFor(Uri uri) => uri.IsLoopback ? _loopbackHttp : _http;

    public async Task<IReadOnlyList<SearchSource>> SearchWebAsync(string query, AppSettings settings, CancellationToken ct, int maxResults = 5)
    {
        string q = (query ?? "").Trim();
        if (q.Length == 0) return [];
        maxResults = Math.Clamp(maxResults, 1, 8);
        string engine = SearchEngineKind.Normalize(settings.SearchEngine);

        if (engine == SearchEngineKind.Tavily && !string.IsNullOrWhiteSpace(settings.SearchApiKey))
            return await SearchTavilyAsync(q, settings.SearchApiKey.Trim(), maxResults, ct).ConfigureAwait(false);
        if (engine == SearchEngineKind.Brave && !string.IsNullOrWhiteSpace(settings.SearchApiKey))
            return await SearchBraveAsync(q, settings.SearchApiKey.Trim(), maxResults, ct).ConfigureAwait(false);
        if (engine == SearchEngineKind.Searxng && !string.IsNullOrWhiteSpace(settings.SearchBaseUrl))
            return await SearchSearxngAsync(q, settings.SearchBaseUrl.Trim(), maxResults, ct).ConfigureAwait(false);

        // Zero-config resilient fallback chain: Bing -> DuckDuckGo -> Wikipedia
        IReadOnlyList<SearchSource> hits = [];
        try { hits = await SearchBingAsync(q, maxResults, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { }
        if (hits.Count > 0) return hits;

        try { hits = await SearchDuckDuckGoAsync(q, maxResults, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { }
        if (hits.Count > 0) return hits;

        try { hits = await SearchWikipediaAsync(q, maxResults, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { }
        return hits;
    }

    public async Task<IReadOnlyList<SearchSource>> SearchAcademicAsync(string query, CancellationToken ct, int maxResults = 4)
    {
        string q = (query ?? "").Trim();
        if (q.Length == 0) return [];
        maxResults = Math.Clamp(maxResults, 1, 8);

        async Task<IReadOnlyList<SearchSource>> SafeRun(Func<Task<IReadOnlyList<SearchSource>>> fn)
        {
            try { return await fn().ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { return []; }
        }

        var oaTask = SafeRun(() => SearchOpenAlexAsync(q, maxResults, ct));
        var axTask = SafeRun(() => SearchArxivAsync(q, maxResults, ct));
        var parts = await Task.WhenAll(oaTask, axTask).ConfigureAwait(false);

        var merged = new List<SearchSource>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Interleave OpenAlex and arXiv for balanced diversity
        int maxLen = Math.Max(parts[0].Count, parts[1].Count);
        for (int i = 0; i < maxLen && merged.Count < maxResults; i++)
        {
            foreach (var list in parts)
            {
                if (i >= list.Count || merged.Count >= maxResults) continue;
                var item = list[i];
                string normTitle = NormalizeTitleKey(item.Title);
                if (!seenUrls.Add(item.Url)) continue;
                if (normTitle.Length > 8 && !seenTitles.Add(normTitle)) continue;
                merged.Add(item with { Index = merged.Count + 1 });
            }
        }
        return merged;
    }

    public async Task<(string Title, string Excerpt)> FetchWebpageAsync(string url, CancellationToken ct, int maxChars = 4500)
    {
        if (!UrlSafetyPolicy.TryValidateExternalHttps(url, out Uri? uri) || uri is null)
            throw new ArgumentException("仅允许读取公开 HTTPS 网页，已拒绝非安全或本机地址。");

        IPAddress[] addresses;
        string bareHost = uri.IdnHost.Trim('[', ']');
        if (IPAddress.TryParse(bareHost, out var literalIp))
            addresses = [literalIp];
        else
            addresses = await _dnsResolver(bareHost, ct).ConfigureAwait(false);

        if (addresses.Length == 0 || addresses.Any(UrlSafetyPolicy.IsPrivateOrLoopback))
            throw new ArgumentException("目标域名解析到内网或本机地址，已拦截该网页读取请求。");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        req.Headers.UserAgent.ParseAdd(BrowserUa);
        req.Headers.Accept.ParseAdd("text/html, text/plain, application/xhtml+xml;q=0.9, */*;q=0.5");

        using var resp = await _publicFetchHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        if ((int)resp.StatusCode is >= 300 and < 400)
            throw new InvalidOperationException("目标网页发生跨地址重定向，已跳过直接读取。");
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"读取网页失败（HTTP {(int)resp.StatusCode}）。");

        string raw = await ReadBoundedStringAsync(resp.Content, MaxPageBytes, timeout.Token).ConfigureAwait(false);
        return ExtractReadableText(raw, maxChars);
    }

    private async Task<IReadOnlyList<SearchSource>> SearchTavilyAsync(string query, string apiKey, int maxResults, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(9));
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.tavily.com/search");
        req.Headers.UserAgent.ParseAdd(ApiUa);
        req.Content = new StringContent(JsonSerializer.Serialize(new
        {
            api_key = apiKey,
            query,
            max_results = maxResults,
            search_depth = "basic"
        }), Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req, timeout.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"Tavily 搜索返回 HTTP {(int)resp.StatusCode}。");
        string json = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        var list = new List<SearchSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var el in arr.EnumerateArray())
        {
            string url = el.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
            string title = el.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
            string content = el.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";
            AddIfSafe(list, seen, title, url, "web", "", content, maxResults);
        }
        return list;
    }

    private async Task<IReadOnlyList<SearchSource>> SearchBraveAsync(string query, string apiKey, int maxResults, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(9));
        string url = $"https://api.search.brave.com/res/v1/web/search?q={Uri.EscapeDataString(query)}&count={maxResults}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(ApiUa);
        req.Headers.Accept.ParseAdd("application/json");
        req.Headers.Add("X-Subscription-Token", apiKey);

        using var resp = await _http.SendAsync(req, timeout.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"Brave 搜索返回 HTTP {(int)resp.StatusCode}。");
        string json = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("web", out var web) || !web.TryGetProperty("results", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<SearchSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var el in arr.EnumerateArray())
        {
            string link = el.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
            string title = el.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
            string desc = el.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";
            AddIfSafe(list, seen, title, link, "web", "", desc, maxResults);
        }
        return list;
    }

    private async Task<IReadOnlyList<SearchSource>> SearchSearxngAsync(string query, string baseUrl, int maxResults, CancellationToken ct)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? baseUri)
            || (baseUri.Scheme != "https" && !(baseUri.Scheme == "http" && baseUri.IsLoopback))
            || baseUri.UserInfo.Length > 0 || baseUri.Host.Contains('%') || baseUri.IdnHost.Contains('%'))
            throw new ArgumentException("SearXNG 地址须为 HTTPS 或本机 localhost HTTP。");
        if (IPAddress.TryParse(baseUri.IdnHost.Trim('[', ']'), out var sxIp) && UrlSafetyPolicy.IsLinkLocalOrMetadata(sxIp))
            throw new ArgumentException("SearXNG 地址不能指向链路本地或云元数据网段。");

        string endpoint = baseUri.AbsoluteUri.TrimEnd('/') + "/search?format=json&q=" + Uri.EscapeDataString(query);
        var uri = new Uri(endpoint);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(9));
        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        req.Headers.UserAgent.ParseAdd(ApiUa);
        req.Headers.Accept.ParseAdd("application/json");

        using var resp = await ClientFor(uri).SendAsync(req, timeout.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"SearXNG 返回 HTTP {(int)resp.StatusCode}。");
        string json = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        var list = new List<SearchSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var el in arr.EnumerateArray())
        {
            string link = el.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
            string title = el.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
            string content = el.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";
            AddIfSafe(list, seen, title, link, "web", "", content, maxResults);
        }
        return list;
    }

    private async Task<IReadOnlyList<SearchSource>> SearchBingAsync(string query, int maxResults, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        string lang = LanguageEngine.IsMostlyChinese(query) ? "zh-CN" : "en-US";
        string url = $"https://www.bing.com/search?q={Uri.EscapeDataString(query)}&count={maxResults + 2}&mkt={lang}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(BrowserUa);
        req.Headers.AcceptLanguage.ParseAdd(LanguageEngine.IsMostlyChinese(query) ? "zh-CN,zh;q=0.9,en;q=0.7" : "en-US,en;q=0.9,zh-CN;q=0.6");

        using var resp = await _http.SendAsync(req, timeout.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return [];
        string html = await ReadBoundedStringAsync(resp.Content, MaxPageBytes, timeout.Token).ConfigureAwait(false);
        return ParseBingHtml(html, maxResults);
    }

    private async Task<IReadOnlyList<SearchSource>> SearchDuckDuckGoAsync(string query, int maxResults, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        string url = $"https://html.duckduckgo.com/html/?q={Uri.EscapeDataString(query)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(BrowserUa);

        using var resp = await _http.SendAsync(req, timeout.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return [];
        string html = await ReadBoundedStringAsync(resp.Content, MaxPageBytes, timeout.Token).ConfigureAwait(false);
        return ParseDuckDuckGoHtml(html, maxResults);
    }

    private async Task<IReadOnlyList<SearchSource>> SearchWikipediaAsync(string query, int maxResults, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        string host = LanguageEngine.IsMostlyChinese(query) ? "zh.wikipedia.org" : "en.wikipedia.org";
        string url = $"https://{host}/w/api.php?action=query&list=search&srsearch={Uri.EscapeDataString(query)}&srlimit={maxResults}&format=json&utf8=1";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(ApiUa);

        using var resp = await _http.SendAsync(req, timeout.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return [];
        string json = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("query", out var qEl) || !qEl.TryGetProperty("search", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<SearchSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var el in arr.EnumerateArray())
        {
            string title = el.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
            string snippet = CleanHtmlFragment(el.TryGetProperty("snippet", out var s) ? s.GetString() ?? "" : "");
            if (string.IsNullOrWhiteSpace(title)) continue;
            string pageUrl = $"https://{host}/wiki/{Uri.EscapeDataString(title.Replace(' ', '_'))}";
            AddIfSafe(list, seen, title, pageUrl, "wiki", "Wikipedia", snippet, maxResults);
        }
        return list;
    }

    private async Task<IReadOnlyList<SearchSource>> SearchOpenAlexAsync(string query, int maxResults, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        string url = $"https://api.openalex.org/works?search={Uri.EscapeDataString(query)}&per-page={maxResults}&select=title,publication_year,cited_by_count,doi,primary_location,authorships,abstract_inverted_index";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(ApiUa);
        req.Headers.Accept.ParseAdd("application/json");

        using var resp = await _http.SendAsync(req, timeout.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return [];
        string json = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        return ParseOpenAlexJson(json, maxResults);
    }

    private async Task<IReadOnlyList<SearchSource>> SearchArxivAsync(string query, int maxResults, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        string url = $"https://export.arxiv.org/api/query?search_query=all:{Uri.EscapeDataString(query)}&start=0&max_results={maxResults}&sortBy=relevance";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(ApiUa);

        using var resp = await _http.SendAsync(req, timeout.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return [];
        string xml = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        return ParseArxivAtom(xml, maxResults);
    }

    public static IReadOnlyList<SearchSource> ParseBingHtml(string html, int maxResults = 5)
    {
        if (string.IsNullOrWhiteSpace(html)) return [];
        var list = new List<SearchSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match block in Regex.Matches(html, @"<li\b[^>]*class=""[^""]*\bb_algo\b[^""]*""[^>]*>(.*?)</li>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            string body = block.Groups[1].Value;
            var linkMatch = Regex.Match(body, @"<h2[^>]*>.*?<a\b[^>]*href=""([^""]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (!linkMatch.Success) continue;

            string rawUrl = WebUtility.HtmlDecode(linkMatch.Groups[1].Value).Trim();
            string url = UnwrapBingUrl(rawUrl);
            string title = CleanHtmlFragment(linkMatch.Groups[2].Value);

            string snippet = "";
            var pMatch = Regex.Match(body, @"<p\b[^>]*>(.*?)</p>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (pMatch.Success) snippet = CleanHtmlFragment(pMatch.Groups[1].Value);

            AddIfSafe(list, seen, title, url, "web", "", snippet, maxResults);
            if (list.Count >= maxResults) break;
        }
        return list;
    }

    public static IReadOnlyList<SearchSource> ParseDuckDuckGoHtml(string html, int maxResults = 5)
    {
        if (string.IsNullOrWhiteSpace(html)) return [];
        var list = new List<SearchSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var links = Regex.Matches(html, @"<a\b[^>]*class=""[^""]*\bresult__a\b[^""]*""[^>]*href=""([^""]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var snippets = Regex.Matches(html, @"class=""[^""]*\bresult__snippet\b[^""]*""[^>]*>(.*?)</(?:a|div|span)>", RegexOptions.Singleline | RegexOptions.IgnoreCase);

        for (int i = 0; i < links.Count && list.Count < maxResults; i++)
        {
            string rawHref = WebUtility.HtmlDecode(links[i].Groups[1].Value).Trim();
            string url = UnwrapDdgUrl(rawHref);
            string title = CleanHtmlFragment(links[i].Groups[2].Value);
            string snippet = i < snippets.Count ? CleanHtmlFragment(snippets[i].Groups[1].Value) : "";
            AddIfSafe(list, seen, title, url, "web", "", snippet, maxResults);
        }
        return list;
    }

    public static IReadOnlyList<SearchSource> ParseOpenAlexJson(string json, int maxResults = 4)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        var list = new List<SearchSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
            foreach (var el in arr.EnumerateArray())
            {
                string title = el.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(title)) continue;

                string url = "";
                if (el.TryGetProperty("primary_location", out var pl) && pl.ValueKind == JsonValueKind.Object
                    && pl.TryGetProperty("landing_page_url", out var lp) && lp.ValueKind == JsonValueKind.String)
                    url = lp.GetString() ?? "";
                if (string.IsNullOrWhiteSpace(url) && el.TryGetProperty("doi", out var doi) && doi.ValueKind == JsonValueKind.String)
                    url = doi.GetString() ?? "";
                if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                    url = "https://" + url[7..];

                int? year = el.TryGetProperty("publication_year", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetInt32() : null;
                int cites = el.TryGetProperty("cited_by_count", out var cc) && cc.ValueKind == JsonValueKind.Number ? cc.GetInt32() : 0;
                string firstAuthor = "";
                if (el.TryGetProperty("authorships", out var auths) && auths.ValueKind == JsonValueKind.Array && auths.GetArrayLength() > 0)
                {
                    var a0 = auths[0];
                    if (a0.TryGetProperty("author", out var au) && au.TryGetProperty("display_name", out var dn))
                        firstAuthor = dn.GetString() ?? "";
                }

                var metaParts = new List<string>();
                if (year.HasValue) metaParts.Add(year.Value.ToString());
                if (cites > 0) metaParts.Add($"{cites} 引用");
                if (!string.IsNullOrWhiteSpace(firstAuthor)) metaParts.Add(firstAuthor);
                string meta = string.Join(" · ", metaParts);

                string snippet = el.TryGetProperty("abstract_inverted_index", out var inv) && inv.ValueKind == JsonValueKind.Object
                    ? RebuildInvertedAbstract(inv)
                    : "";

                AddIfSafe(list, seen, title, url, "paper", meta, snippet, maxResults);
            }
        }
        catch { }
        return list;
    }

    public static IReadOnlyList<SearchSource> ParseArxivAtom(string xml, int maxResults = 4)
    {
        if (string.IsNullOrWhiteSpace(xml)) return [];
        var list = new List<SearchSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            XNamespace atom = "http://www.w3.org/2005/Atom";
            var doc = XDocument.Parse(xml, LoadOptions.None);
            foreach (var entry in doc.Descendants(atom + "entry"))
            {
                string title = CollapseWhitespace(entry.Element(atom + "title")?.Value ?? "");
                string idUrl = (entry.Element(atom + "id")?.Value ?? "").Trim();
                if (idUrl.StartsWith("http://arxiv.org/", StringComparison.OrdinalIgnoreCase))
                    idUrl = "https://" + idUrl[7..];
                string summary = CollapseWhitespace(entry.Element(atom + "summary")?.Value ?? "");
                string published = (entry.Element(atom + "published")?.Value ?? "").Trim();
                string year = published.Length >= 4 ? published[..4] : "";
                string author = CollapseWhitespace(entry.Element(atom + "author")?.Element(atom + "name")?.Value ?? "");

                string meta = string.Join(" · ", new[] { "arXiv", year, author }.Where(x => !string.IsNullOrWhiteSpace(x)));
                AddIfSafe(list, seen, title, idUrl, "paper", meta, summary, maxResults);
                if (list.Count >= maxResults) break;
            }
        }
        catch { }
        return list;
    }

    public static (string Title, string Excerpt) ExtractReadableText(string htmlOrText, int maxChars = 4500)
    {
        if (string.IsNullOrWhiteSpace(htmlOrText)) return ("", "");
        string title = "";
        var tm = Regex.Match(htmlOrText, @"<title\b[^>]*>(.*?)</title>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (tm.Success) title = CleanHtmlFragment(tm.Groups[1].Value);

        string stripped = htmlOrText;
        stripped = Regex.Replace(stripped, @"<(script|style|noscript|svg|nav|footer|header)\b[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        stripped = Regex.Replace(stripped, @"<(br|p|div|li|h[1-6]|tr)\b[^>]*>", "\n", RegexOptions.IgnoreCase);
        stripped = Regex.Replace(stripped, @"<[^>]+>", " ");
        stripped = WebUtility.HtmlDecode(stripped);
        stripped = Regex.Replace(stripped, @"[ \t\r]+", " ");
        stripped = Regex.Replace(stripped, @"\n{3,}", "\n\n").Trim();

        if (stripped.Length > maxChars) stripped = stripped[..maxChars].TrimEnd() + "…";
        return (title, stripped);
    }

    private static string UnwrapBingUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return url;
        if (!uri.Host.EndsWith("bing.com", StringComparison.OrdinalIgnoreCase) || !uri.AbsolutePath.StartsWith("/ck/a", StringComparison.OrdinalIgnoreCase))
            return url;

        foreach (string part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!part.StartsWith("u=", StringComparison.OrdinalIgnoreCase)) continue;
            string encoded = Uri.UnescapeDataString(part[2..]);
            if (encoded.StartsWith("a1", StringComparison.Ordinal) && encoded.Length > 2)
            {
                try
                {
                    string b64 = encoded[2..].Replace('-', '+').Replace('_', '/');
                    int mod = b64.Length % 4;
                    if (mod > 0) b64 += new string('=', 4 - mod);
                    return Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                }
                catch { }
            }
        }
        return url;
    }

    private static string UnwrapDdgUrl(string rawHref)
    {
        if (rawHref.StartsWith("//", StringComparison.Ordinal)) rawHref = "https:" + rawHref;
        if (!Uri.TryCreate(rawHref, UriKind.Absolute, out var uri)) return rawHref;
        if (!uri.Host.Contains("duckduckgo.com", StringComparison.OrdinalIgnoreCase)) return rawHref;

        foreach (string part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("uddg=", StringComparison.OrdinalIgnoreCase))
                return Uri.UnescapeDataString(part[5..]);
        }
        return rawHref;
    }

    private static string RebuildInvertedAbstract(JsonElement inv)
    {
        var words = new SortedDictionary<int, string>();
        foreach (var prop in inv.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Array) continue;
            foreach (var pos in prop.Value.EnumerateArray())
            {
                if (pos.ValueKind == JsonValueKind.Number && pos.TryGetInt32(out int idx) && idx is >= 0 and < 600)
                    words[idx] = prop.Name;
            }
        }
        string text = string.Join(" ", words.Values);
        return text.Length > 420 ? text[..420].TrimEnd() + "…" : text;
    }

    private static async Task<string> ReadBoundedStringAsync(HttpContent content, int maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        byte[] buf = new byte[8192];
        int remaining = maxBytes;
        while (remaining > 0)
        {
            int n = await stream.ReadAsync(buf.AsMemory(0, Math.Min(buf.Length, remaining)), ct).ConfigureAwait(false);
            if (n == 0) break;
            ms.Write(buf, 0, n);
            remaining -= n;
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static void AddIfSafe(List<SearchSource> list, HashSet<string> seen, string title, string url, string kind, string meta, string snippet, int maxResults)
    {
        if (list.Count >= maxResults) return;
        title = CollapseWhitespace(title);
        snippet = CollapseWhitespace(snippet);
        if (title.Length == 0 || !UrlSafetyPolicy.TryValidateExternalHttps(url, out Uri? safe) || safe is null) return;
        string cleanUrl = safe.AbsoluteUri;
        if (!seen.Add(cleanUrl)) return;
        if (title.Length > 140) title = title[..140].TrimEnd() + "…";
        if (snippet.Length > 360) snippet = snippet[..360].TrimEnd() + "…";
        list.Add(new SearchSource(list.Count + 1, title, cleanUrl, UrlSafetyPolicy.ExtractDomain(cleanUrl), kind, meta, snippet));
    }

    private static string CleanHtmlFragment(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        string noTags = Regex.Replace(html, @"<[^>]+>", " ");
        return CollapseWhitespace(WebUtility.HtmlDecode(noTags));
    }

    private static string CollapseWhitespace(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();

    private static string NormalizeTitleKey(string s) => Regex.Replace((s ?? "").ToLowerInvariant(), @"[^a-z0-9\u4e00-\u9fff]+", "");
}
