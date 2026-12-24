using System.Text;
using System.Text.Json;
using DaFeiYi.Core;

namespace DaFeiYi.Storage;

public sealed class HistoryStore
{
    public sealed class Item
    {
        public string Key { get; set; } = "";
        public CachedResult Result { get; set; } = new();
    }

    private const int MaxEntries = 30;
    private const int MaxHistoryBytes = 16 * 1024 * 1024;

    private readonly LinkedList<Item> _order = new();
    private readonly Dictionary<string, LinkedListNode<Item>> _entries = new(StringComparer.Ordinal);
    private readonly string? _path;

    public string LastError { get; private set; } = "";
    public IReadOnlyList<CachedResult> Recent => _order.Select(i => i.Result).ToList().AsReadOnly();

    public HistoryStore(string? path = null)
    {
        _path = path;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        try
        {
            byte[] plain = LocalVault.UnprotectFile(path, MaxHistoryBytes);
            var items = JsonSerializer.Deserialize<List<Item>>(plain, LocalVault.ReadJson);
            if (items is null) return;
            foreach (var item in items)
            {
                var r = item?.Result;
                if (item is null || r is null || string.IsNullOrEmpty(item.Key) || _entries.ContainsKey(item.Key)
                    || string.IsNullOrWhiteSpace(r.Source) || r.Source.Length > 6000
                    || string.IsNullOrWhiteSpace(r.Answer) || r.Answer.Length > 200000
                    || r.Mode is not (TranslateMode.Translate or TranslateMode.Explain or TranslateMode.Polish))
                    continue;
                r.Turns = (r.Turns ?? [])
                    .Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Question) && t.Question.Length <= 6000
                                && !string.IsNullOrWhiteSpace(t.Answer) && t.Answer.Length <= 200000)
                    .Take(6)
                    .ToList();
                r.Sources = SanitizeSources(r.Sources);
                r.TraceSummary ??= "";
                _entries[item.Key] = _order.AddLast(item);
                if (_order.Count == MaxEntries) break;
            }
        }
        catch
        {
            _order.Clear();
            _entries.Clear();
            LastError = "历史记录无法读取，可清空后重新记录。";
        }
    }

    private void Save()
    {
        if (string.IsNullOrEmpty(_path)) return;
        try
        {
            var pieces = new List<string>(_order.Count);
            long bytes = 2;
            foreach (var item in _order)
            {
                string json = JsonSerializer.Serialize(item, LocalVault.WriteJson);
                pieces.Add(json);
                bytes += Encoding.UTF8.GetByteCount(json) + (pieces.Count > 1 ? 1 : 0);
            }
            while (bytes > MaxHistoryBytes - 4096 && pieces.Count > 1)
            {
                int last = pieces.Count - 1;
                bytes -= Encoding.UTF8.GetByteCount(pieces[last]) + 1;
                pieces.RemoveAt(last);
            }
            byte[] encrypted = LocalVault.Protect(Encoding.UTF8.GetBytes("[" + string.Join(",", pieces) + "]"));
            if (encrypted.Length > MaxHistoryBytes) throw new IOException("历史文件过大");
            LocalVault.WriteAtomic(_path, encrypted);
            while (_order.Count > pieces.Count)
            {
                _entries.Remove(_order.Last!.Value.Key);
                _order.RemoveLast();
            }
            LastError = "";
        }
        catch
        {
            LastError = "历史未能保存，本次结果仍可查看。";
        }
    }

    public void Clear()
    {
        _order.Clear();
        _entries.Clear();
        Save();
    }

    private static string PromptForMode(AppSettings s, string mode) => mode switch
    {
        TranslateMode.Polish => s.PolishPrompt + "|" + s.PolishStyle,
        TranslateMode.Explain => s.ExplainPrompt,
        _ => s.TranslatePrompt
    };

    public static string BuildKey(AppSettings s, string source, string mode, string termReference = "")
    {
        string trimmed = (source ?? "").Trim();
        string prompt = PromptForMode(s, mode) + termReference;
        var profile = s.Service == "web"
            ? new List<string> { "service:web", s.Thinking ? "thinking" : "standard", mode, prompt, trimmed }
            : new List<string> { (s.BaseUrl ?? "").Trim().TrimEnd('/'), (s.Model ?? "").Trim(), s.ApiKey, mode, prompt, trimmed };

        if (s.Service != "web" && s.Thinking && PromptEngine.SupportsThinking(s.Model)) profile.Add("thinking:high");
        if (mode == TranslateMode.Explain)
        {
            string strat = ExplainStrategy.Normalize(s.ExplainStrategy);
            profile.Add(strat == ExplainStrategy.Agent ? $"explain:agent:{s.ActiveAgentId}" : $"explain:{strat}");
        }
        string effective = LanguageEngine.EffectiveTarget(s, trimmed, mode);
        if (effective != "zh-CN") profile.Add("output:" + effective);
        if (s.TargetLanguage != "zh-CN" && s.TargetLanguage != effective) profile.Add("target:" + s.TargetLanguage);
        if (s.TransientImage is not null) profile.Add($"image:{s.TransientImage.Hash}:{s.TransientImage.Prompt}");
        if (s.TransientReading is not null) profile.Add($"reading:{s.TransientReading.SessionId}:{s.TransientReading.Version}");

        return Convert.ToBase64String(LocalVault.Sha256Bytes(JsonSerializer.Serialize(profile)));
    }

    public CachedResult? Store(AppSettings s, string source, string mode, string answer, string termReference = "",
        IReadOnlyList<SearchSource>? sources = null, string traceSummary = "")
    {
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(answer) || mode == TranslateMode.Followup) return null;
        string key = BuildKey(s, source, mode, termReference);
        if (_entries.TryGetValue(key, out var old)) { _order.Remove(old); _entries.Remove(key); }

        var result = new CachedResult
        {
            Source = source.Trim(),
            Answer = answer,
            Mode = mode,
            Model = s.Service == "web" ? PromptEngine.ProviderCaption(s) : s.Model,
            SystemPrompt = PromptEngine.BuildSystemPrompt(s, source.Trim(), mode, termReference),
            CreatedUtc = DateTime.UtcNow.ToString("o"),
            Sources = SanitizeSources(sources),
            TraceSummary = (traceSummary ?? "").Trim()
        };
        _entries[key] = _order.AddFirst(new Item { Key = key, Result = result });
        while (_order.Count > MaxEntries) { _entries.Remove(_order.Last!.Value.Key); _order.RemoveLast(); }
        Save();
        return result;
    }

    private static List<SearchSource> SanitizeSources(IEnumerable<SearchSource>? sources)
    {
        if (sources is null) return [];
        var clean = new List<SearchSource>();
        int idx = 1;
        foreach (var src in sources)
        {
            if (src is null || string.IsNullOrWhiteSpace(src.Title)) continue;
            bool allow = src.Kind == "term" && string.IsNullOrEmpty(src.Url);
            if (!allow && !UrlSafetyPolicy.TryValidateExternalHttps(src.Url, out _)) continue;
            clean.Add(src with { Index = idx++ });
            if (clean.Count >= 16) break;
        }
        return clean;
    }

    public void AppendFollowup(CachedResult? result, string question, string answer)
    {
        if (result is null || string.IsNullOrWhiteSpace(question) || question.Length > 6000
            || string.IsNullOrWhiteSpace(answer) || answer.Length > 200000) return;
        var node = _order.First;
        while (node is not null && !ReferenceEquals(node.Value.Result, result)) node = node.Next;
        if (node is null || result.Turns.Count >= 6) return;
        result.Turns.Add(new ConversationTurn { Question = question, Answer = answer });
        result.UpdatedUtc = DateTime.UtcNow.ToString("o");
        _order.Remove(node);
        _order.AddFirst(node);
        Save();
    }

    public bool TryGet(AppSettings s, string source, string mode, out CachedResult? result, string termReference = "")
    {
        if (_entries.TryGetValue(BuildKey(s, source, mode, termReference), out var hit))
        {
            _order.Remove(hit);
            _order.AddFirst(hit);
            result = hit.Value.Result;
            Save();
            return true;
        }
        result = null;
        return false;
    }
}
