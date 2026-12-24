using System.Globalization;
using System.Text;
using System.Text.Json;
using DaFeiYi.Core;

namespace DaFeiYi.Storage;

public static class SettingsStore
{
    public static AppSettings Load(string? path = null)
    {
        path ??= LocalVault.SettingsPath;
        var s = new AppSettings();
        if (!File.Exists(path)) return s;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException();

            s.BaseUrl = GetStr(root, "baseUrl", s.BaseUrl);
            PromptEngine.ValidateEndpoint(s.BaseUrl);
            s.Model = GetStr(root, "model", s.Model);
            s.VisionModel = GetStr(root, "visionModel", s.VisionModel);
            s.Service = GetStr(root, "service", s.Service);
            s.Thinking = GetBool(root, "thinking", s.Thinking);
            s.Mode = GetStr(root, "mode", s.Mode);
            s.AutoDelay = GetInt(root, "autoDelay", s.AutoDelay);
            s.Enabled = GetBool(root, "enabled", s.Enabled);
            s.CopyFallbackEnabled = GetBool(root, "copyFallbackEnabled", s.CopyFallbackEnabled);
            s.CopyApplications = GetStr(root, "copyApplications", s.CopyApplications);

            s.ResidentOrb = GetBool(root, "residentOrb", s.ResidentOrb);
            s.OrbX = GetInt(root, "orbX", s.OrbX);
            s.OrbY = GetInt(root, "orbY", s.OrbY);
            s.PetSize = GetInt(root, "petSize", s.PetSize);
            s.ReducedMotion = GetBool(root, "reducedMotion", s.ReducedMotion);
            s.EdgeHide = GetBool(root, "edgeHide", s.EdgeHide);
            s.HideIdleCaption = GetBool(root, "hideIdleCaption", s.HideIdleCaption);

            s.UiTheme = GetStr(root, "uiTheme", "system");
            s.SerifReading = GetBool(root, "serifReading", s.SerifReading);
            string loadedFont = GetStr(root, "readingFontFamily", "");
            s.ReadingFontFamily = string.IsNullOrWhiteSpace(loadedFont)
                ? (s.SerifReading ? FontPresets.DefaultId : "system")
                : loadedFont;
            s.PaperWatermark = GetBool(root, "paperWatermark", s.PaperWatermark);
            s.WatermarkOpacity = GetInt(root, "watermarkOpacity", s.WatermarkOpacity);
            s.BackgroundTheme = GetStr(root, "backgroundTheme", s.BackgroundTheme);
            s.BackgroundPath = GetStr(root, "backgroundPath", s.BackgroundPath);
            s.BackgroundStrength = GetInt(root, "backgroundStrength", s.BackgroundStrength);
            s.ReadingFontSize = GetInt(root, "readingFontSize", s.ReadingFontSize);
            s.ReadingLineSpacing = GetDouble(root, "readingLineSpacing", s.ReadingLineSpacing);
            s.UseTermPreferences = GetBool(root, "useTermPreferences", s.UseTermPreferences);
            s.HealPdfLineBreaks = GetBool(root, "healPdfLineBreaks", s.HealPdfLineBreaks);

            s.SpeechVoice = GetStr(root, "speechVoice", s.SpeechVoice);
            s.SpeechRate = GetInt(root, "speechRate", s.SpeechRate);

            s.TranslatePrompt = GetStr(root, "translatePrompt", s.TranslatePrompt);
            s.ExplainPrompt = GetStr(root, "explainPrompt", s.ExplainPrompt);
            s.PolishPrompt = GetStr(root, "polishPrompt", s.PolishPrompt);
            s.PolishStyle = GetStr(root, "polishStyle", s.PolishStyle);
            s.InterfaceLanguage = GetStr(root, "interfaceLanguage", s.InterfaceLanguage);
            s.TargetLanguage = GetStr(root, "targetLanguage", s.TargetLanguage);
            s.OnboardingSeen = GetBool(root, "onboardingSeen", s.OnboardingSeen);
            s.AutoCheckUpdates = GetBool(root, "autoCheckUpdates", s.AutoCheckUpdates);

            s.SelectionKey = GetStr(root, "selectionKey", s.SelectionKey);
            s.ClipboardKey = GetStr(root, "clipboardKey", s.ClipboardKey);
            s.OcrKey = GetStr(root, "ocrKey", s.OcrKey);
            s.MuteHotkeyNotice = GetBool(root, "muteHotkeyNotice", s.MuteHotkeyNotice);

            s.ExplainStrategy = GetStr(root, "explainStrategy", s.ExplainStrategy);
            s.SearchEngine = GetStr(root, "searchEngine", s.SearchEngine);
            s.SearchBaseUrl = GetStr(root, "searchBaseUrl", s.SearchBaseUrl);
            if (SearchEngineKind.Normalize(s.SearchEngine) == SearchEngineKind.Searxng && !string.IsNullOrWhiteSpace(s.SearchBaseUrl))
                ValidateBaseUrl(s.SearchBaseUrl);
            s.SearchIncludeAcademic = GetBool(root, "searchIncludeAcademic", s.SearchIncludeAcademic);
            s.SearchAllowPageRead = GetBool(root, "searchAllowPageRead", s.SearchAllowPageRead);
            s.ActiveAgentId = GetStr(root, "activeAgentId", s.ActiveAgentId);

            string searchCipher = GetStr(root, "searchKeyCipher", "");
            if (searchCipher.Length > 0)
                s.SearchApiKey = UnprotectSecret(searchCipher);

            if (TryProp(root, "agents", out var agentsEl) && agentsEl.ValueKind == JsonValueKind.Array)
            {
                var loadedAgents = new List<AgentProfile>();
                foreach (var item in agentsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var a = new AgentProfile
                    {
                        Id = GetStr(item, "id", ""),
                        Name = GetStr(item, "name", ""),
                        Description = GetStr(item, "description", ""),
                        Kind = GetStr(item, "kind", AgentKind.BuiltIn),
                        Enabled = GetBool(item, "enabled", true),
                        BuiltInPreset = GetStr(item, "builtInPreset", ""),
                        Command = GetStr(item, "command", ""),
                        Arguments = GetStr(item, "arguments", ""),
                        UseStdin = GetBool(item, "useStdin", true),
                        WorkingDirectory = GetStr(item, "workingDirectory", ""),
                        Endpoint = GetStr(item, "endpoint", ""),
                        Model = GetStr(item, "model", ""),
                        SystemPrompt = GetStr(item, "systemPrompt", ""),
                        TimeoutSeconds = GetInt(item, "timeoutSeconds", 90)
                    };
                    string aCipher = GetStr(item, "apiKeyCipher", "");
                    if (aCipher.Length > 0) a.ApiKey = UnprotectSecret(aCipher);
                    loadedAgents.Add(a);
                }
                s.Agents = loadedAgents;
            }

            string cipher = GetStr(root, "keyCipher", "");
            if (cipher.Length > 0)
                s.ApiKey = UnprotectSecret(cipher);

            s.Normalize();
        }
        catch
        {
            s.LastWarning = "设置文件无法读取或凭证属于其他 Windows 账户，请重新确认并保存。";
            s.ApiKey = "";
        }
        return s;
    }

    public static void Save(AppSettings s, string? path = null)
    {
        path ??= LocalVault.SettingsPath;
        s.Normalize();
        PromptEngine.ValidateEndpoint(s.BaseUrl);
        if (s.SearchEngine == SearchEngineKind.Searxng && !string.IsNullOrWhiteSpace(s.SearchBaseUrl))
            ValidateBaseUrl(s.SearchBaseUrl);
        if (string.IsNullOrWhiteSpace(s.Model)) throw new ArgumentException("请填写模型名称。");

        string cipher = ProtectSecret(s.ApiKey);
        string searchCipher = ProtectSecret(s.SearchApiKey);
        var serializedAgents = s.Agents.Select(a => new Dictionary<string, object?>
        {
            ["id"] = a.Id,
            ["name"] = a.Name,
            ["description"] = a.Description,
            ["kind"] = a.Kind,
            ["enabled"] = a.Enabled,
            ["builtInPreset"] = a.BuiltInPreset,
            ["command"] = a.Command,
            ["arguments"] = a.Arguments,
            ["useStdin"] = a.UseStdin,
            ["workingDirectory"] = a.WorkingDirectory,
            ["endpoint"] = a.Endpoint,
            ["model"] = a.Model,
            ["apiKeyCipher"] = ProtectSecret(a.ApiKey),
            ["systemPrompt"] = a.SystemPrompt,
            ["timeoutSeconds"] = a.TimeoutSeconds
        }).ToList();

        var dict = new Dictionary<string, object?>
        {
            ["version"] = 4,
            ["service"] = s.Service,
            ["thinking"] = s.Thinking,
            ["baseUrl"] = s.BaseUrl,
            ["model"] = s.Model,
            ["visionModel"] = s.VisionModel,
            ["mode"] = s.Mode,
            ["autoDelay"] = s.AutoDelay,
            ["enabled"] = s.Enabled,
            ["copyFallbackEnabled"] = s.CopyFallbackEnabled,
            ["copyApplications"] = s.CopyApplications,
            ["residentOrb"] = s.ResidentOrb,
            ["orbX"] = s.OrbX,
            ["orbY"] = s.OrbY,
            ["petSize"] = s.PetSize,
            ["reducedMotion"] = s.ReducedMotion,
            ["edgeHide"] = s.EdgeHide,
            ["hideIdleCaption"] = s.HideIdleCaption,
            ["uiTheme"] = s.UiTheme,
            ["serifReading"] = s.SerifReading,
            ["readingFontFamily"] = s.ReadingFontFamily,
            ["paperWatermark"] = s.PaperWatermark,
            ["watermarkOpacity"] = s.WatermarkOpacity,
            ["backgroundTheme"] = s.BackgroundTheme,
            ["backgroundPath"] = s.BackgroundPath,
            ["backgroundStrength"] = s.BackgroundStrength,
            ["readingFontSize"] = s.ReadingFontSize,
            ["readingLineSpacing"] = s.ReadingLineSpacing,
            ["useTermPreferences"] = s.UseTermPreferences,
            ["healPdfLineBreaks"] = s.HealPdfLineBreaks,
            ["speechVoice"] = s.SpeechVoice,
            ["speechRate"] = s.SpeechRate,
            ["translatePrompt"] = s.TranslatePrompt,
            ["explainPrompt"] = s.ExplainPrompt,
            ["polishPrompt"] = s.PolishPrompt,
            ["polishStyle"] = s.PolishStyle,
            ["interfaceLanguage"] = s.InterfaceLanguage,
            ["targetLanguage"] = s.TargetLanguage,
            ["onboardingSeen"] = s.OnboardingSeen,
            ["autoCheckUpdates"] = s.AutoCheckUpdates,
            ["selectionKey"] = s.SelectionKey,
            ["clipboardKey"] = s.ClipboardKey,
            ["ocrKey"] = s.OcrKey,
            ["muteHotkeyNotice"] = s.MuteHotkeyNotice,
            ["explainStrategy"] = s.ExplainStrategy,
            ["searchEngine"] = s.SearchEngine,
            ["searchBaseUrl"] = s.SearchBaseUrl,
            ["searchIncludeAcademic"] = s.SearchIncludeAcademic,
            ["searchAllowPageRead"] = s.SearchAllowPageRead,
            ["activeAgentId"] = s.ActiveAgentId,
            ["agents"] = serializedAgents,
            ["searchKeyCipher"] = searchCipher,
            ["keyCipher"] = cipher
        };

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(dict, LocalVault.WriteJson);
        LocalVault.WriteAtomic(path, json);
    }

    private static string ProtectSecret(string? plain) =>
        string.IsNullOrWhiteSpace(plain)
            ? ""
            : Convert.ToBase64String(LocalVault.Protect(Encoding.UTF8.GetBytes(plain.Trim())));

    private static string UnprotectSecret(string cipher) =>
        Encoding.UTF8.GetString(LocalVault.Unprotect(Convert.FromBase64String(cipher)));

    public static void ValidateBaseUrl(string? input)
    {
        if (!Uri.TryCreate((input ?? "").Trim(), UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback))
            || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0
            || uri.Host.Contains('%') || uri.IdnHost.Contains('%'))
            throw new ArgumentException("搜索服务地址须使用 HTTPS（本机 localhost 允许 HTTP），且不含账号、查询或片段。");
        string bareHost = uri.IdnHost.Trim('[', ']');
        if (System.Net.IPAddress.TryParse(bareHost, out var ip) && UrlSafetyPolicy.IsLinkLocalOrMetadata(ip))
            throw new ArgumentException("搜索服务地址不能指向链路本地、元数据或保留网段地址。");
    }

    private static bool TryProp(JsonElement root, string name, out JsonElement val)
    {
        if (root.TryGetProperty(name, out val)) return true;
        foreach (var p in root.EnumerateObject())
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) { val = p.Value; return true; }
        val = default;
        return false;
    }

    private static string GetStr(JsonElement root, string name, string fallback) =>
        TryProp(root, name, out var el) && el.ValueKind != JsonValueKind.Null
            ? (el.ValueKind == JsonValueKind.String ? el.GetString() ?? fallback : el.ToString())
            : fallback;

    private static bool GetBool(JsonElement root, string name, bool fallback)
    {
        if (!TryProp(root, name, out var el)) return fallback;
        return el.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(el.GetString(), out bool b) => b,
            _ => fallback
        };
    }

    private static int GetInt(JsonElement root, string name, int fallback)
    {
        if (!TryProp(root, name, out var el)) return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int n)) return n;
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s)) return s;
        return fallback;
    }

    private static double GetDouble(JsonElement root, string name, double fallback)
    {
        if (!TryProp(root, name, out var el)) return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out double d)) return d;
        if (el.ValueKind == JsonValueKind.String && double.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double s)) return s;
        return fallback;
    }
}
