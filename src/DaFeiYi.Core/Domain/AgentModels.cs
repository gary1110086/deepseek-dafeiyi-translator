using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DaFeiYi.Core;

public static class ExplainStrategy
{
    public const string Fast = "fast";
    public const string Search = "search";
    public const string Agent = "agent";

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Search => Search,
        Agent => Agent,
        _ => Fast
    };
}

public static class SearchEngineKind
{
    public const string Auto = "auto";
    public const string Tavily = "tavily";
    public const string Brave = "brave";
    public const string Searxng = "searxng";

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Tavily => Tavily,
        Brave => Brave,
        Searxng => Searxng,
        _ => Auto
    };

    public static string DisplayName(string? value) => Normalize(value) switch
    {
        Tavily => "Tavily Search API",
        Brave => "Brave Search API",
        Searxng => "SearXNG 自建实例",
        _ => "自动零配置（网页 + arXiv + OpenAlex）"
    };
}

public static class AgentKind
{
    public const string BuiltIn = "builtin";
    public const string Cli = "cli";
    public const string Http = "http";

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Cli => Cli,
        Http => Http,
        _ => BuiltIn
    };

    public static string Label(string? value) => Normalize(value) switch
    {
        Cli => "本机 CLI",
        Http => "HTTP 接口",
        _ => "内置专题"
    };
}

public sealed record SearchSource(
    int Index,
    string Title,
    string Url,
    string Domain,
    string Kind,
    string Meta = "",
    string Snippet = "")
{
    public string KindLabel => Kind switch
    {
        "paper" => "论文",
        "wiki" => "百科",
        "term" => "术语",
        _ => "网页"
    };
}

public sealed record AgentTraceEvent(
    string StepId,
    string Icon,
    string Label,
    string Detail,
    string State);

public sealed class AgentProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Kind { get; set; } = AgentKind.BuiltIn;
    public bool Enabled { get; set; } = true;
    public string BuiltInPreset { get; set; } = "";

    // CLI agent fields
    public string Command { get; set; } = "";
    public string Arguments { get; set; } = "";
    public bool UseStdin { get; set; } = true;
    public string WorkingDirectory { get; set; } = "";

    // HTTP (OpenAI-compatible) agent fields
    public string Endpoint { get; set; } = "";
    public string Model { get; set; } = "";
    public string ApiKey { get; set; } = "";

    // Shared behavior fields
    public string SystemPrompt { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 90;

    public string KindLabel => AgentKind.Label(Kind);

    public string ShortName
    {
        get
        {
            string n = (Name ?? "").Trim();
            if (n.EndsWith(" Agent", StringComparison.OrdinalIgnoreCase)) n = n[..^6].Trim();
            else if (n.EndsWith("Agent", StringComparison.OrdinalIgnoreCase) && n.Length > 5) n = n[..^5].Trim();
            return n.Length <= 6 ? n : n[..6];
        }
    }

    public AgentProfile Clone() => (AgentProfile)MemberwiseClone();

    public void Normalize()
    {
        Id = string.IsNullOrWhiteSpace(Id) ? "agent-" + Guid.NewGuid().ToString("N")[..8] : Id.Trim();
        Name = string.IsNullOrWhiteSpace(Name) ? "未命名 Agent" : Name.Trim();
        if (Name.Length > 48) Name = Name[..48];
        Description = (Description ?? "").Trim();
        if (Description.Length > 160) Description = Description[..160];
        Kind = AgentKind.Normalize(Kind);
        BuiltInPreset = (BuiltInPreset ?? "").Trim().ToLowerInvariant();
        Command = (Command ?? "").Trim();
        Arguments = (Arguments ?? "").Trim();
        WorkingDirectory = (WorkingDirectory ?? "").Trim();
        Endpoint = (Endpoint ?? "").Trim();
        Model = (Model ?? "").Trim();
        ApiKey ??= "";
        SystemPrompt = (SystemPrompt ?? "").Trim();
        TimeoutSeconds = Math.Clamp(TimeoutSeconds <= 0 ? 90 : TimeoutSeconds, 15, 300);
    }
}

public static class AgentPresets
{
    public const string ScholarId = "builtin-scholar";
    public const string DerivationId = "builtin-derivation";
    public const string CodeId = "builtin-code";

    public static List<AgentProfile> CreateDefaults() =>
    [
        new AgentProfile
        {
            Id = ScholarId,
            Name = "学术文献调研",
            Description = "自动检索 arXiv、OpenAlex 与权威网页，梳理背景、方法对比与关键出处",
            Kind = AgentKind.BuiltIn,
            Enabled = true,
            BuiltInPreset = "scholar",
            SystemPrompt = "你是严谨的学术文献调研助手。请先主动检索相关论文与权威资料，再按「核心结论」「背景与关键进展」「核心依据与来源」结构化作答，保留英文专业术语与 LaTeX 公式，不编造未检索到的论文或数据。",
            TimeoutSeconds = 120
        },
        new AgentProfile
        {
            Id = DerivationId,
            Name = "原理公式推导",
            Description = "从直觉出发拆解物理/数学含义、符号定义、推导关键步骤与适用边界",
            Kind = AgentKind.BuiltIn,
            Enabled = true,
            BuiltInPreset = "derivation",
            SystemPrompt = "你是严谨的物理、数学与工程推导助手。请按「一句话直觉」「符号与假设」「核心推导与机制」「适用边界与常见误区」清晰分层解释，所有公式使用规范 LaTeX 排版；遇到不确定背景时可先联网核实。",
            TimeoutSeconds = 120
        },
        new AgentProfile
        {
            Id = CodeId,
            Name = "代码报错排障",
            Description = "联网检索官方文档与已知 Issue，快速定位根因并给出可直接验证的修复方案",
            Kind = AgentKind.BuiltIn,
            Enabled = true,
            BuiltInPreset = "code_debug",
            SystemPrompt = "你是务实的软件工程排障专家。遇到报错、API 或框架机制时优先联网查阅官方文档与已知问题，按「根因定位」「可直接执行的修复步骤」「延伸注意点」简洁输出，并附带可点击参考来源。",
            TimeoutSeconds = 120
        }
    ];
}

public static class CommandLineTokenizer
{
    public static IReadOnlyList<string> Split(string? template, IReadOnlyDictionary<string, string>? vars = null)
    {
        if (string.IsNullOrWhiteSpace(template)) return [];
        var rawTokens = new List<string>();
        var current = new StringBuilder();
        bool inDouble = false, inSingle = false, hasToken = false;

        for (int i = 0; i < template.Length; i++)
        {
            char c = template[i];
            if (inDouble)
            {
                if (c == '\\' && i + 1 < template.Length && template[i + 1] is '"' or '\\')
                {
                    current.Append(template[++i]);
                }
                else if (c == '"') inDouble = false;
                else current.Append(c);
            }
            else if (inSingle)
            {
                if (c == '\'') inSingle = false;
                else current.Append(c);
            }
            else if (char.IsWhiteSpace(c))
            {
                if (hasToken)
                {
                    rawTokens.Add(current.ToString());
                    current.Clear();
                    hasToken = false;
                }
            }
            else if (c == '"') { inDouble = true; hasToken = true; }
            else if (c == '\'') { inSingle = true; hasToken = true; }
            else { current.Append(c); hasToken = true; }
        }
        if (hasToken) rawTokens.Add(current.ToString());

        if (vars is null || vars.Count == 0) return rawTokens;

        var expanded = new List<string>(rawTokens.Count);
        foreach (string token in rawTokens)
        {
            string val = token;
            foreach (var (k, v) in vars)
                val = val.Replace("{{" + k + "}}", v ?? "", StringComparison.OrdinalIgnoreCase);
            expanded.Add(val);
        }
        return expanded;
    }
}

public static class UrlSafetyPolicy
{
    public static bool TryValidateExternalHttps(string? raw, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var parsed)) return false;
        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (parsed.UserInfo.Length > 0) return false;
        // Reject RFC 6874 IPv6 zone/scope IDs (% / %25) before host parsing
        if (parsed.Host.Contains('%') || parsed.IdnHost.Contains('%')) return false;
        string host = parsed.IdnHost.Trim().Trim('[', ']').TrimEnd('.').ToLowerInvariant();
        if (host.Length == 0) return false;
        if (host is "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal)
            || host.EndsWith(".local", StringComparison.Ordinal)
            || host.EndsWith(".internal", StringComparison.Ordinal))
            return false;
        if (IPAddress.TryParse(host, out var ip) && IsPrivateOrLoopback(ip))
            return false;

        uri = parsed;
        return true;
    }

    public static bool IsLinkLocalOrMetadata(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] b = ip.GetAddressBytes();
            if (b[0] == 0) return true;                          // 0.0.0.0/8 unspecified
            if (b[0] == 169 && b[1] == 254) return true;         // 169.254.0.0/16 cloud metadata / link-local
            if (b[0] >= 224) return true;                        // multicast / reserved
            return false;
        }
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6None)
                || ip.IsIPv6LinkLocal || ip.IsIPv6Multicast || ip.IsIPv6Teredo;
        }
        return true;
    }

    public static bool IsPrivateOrLoopback(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return true;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] b = ip.GetAddressBytes();
            if (b[0] == 0) return true;                                  // 0.0.0.0/8
            if (b[0] == 10) return true;                                 // 10.0.0.0/8
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true;   // 100.64.0.0/10
            if (b[0] == 127) return true;                                // 127.0.0.0/8
            if (b[0] == 169 && b[1] == 254) return true;                 // 169.254.0.0/16
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;    // 172.16.0.0/12
            if (b[0] == 192 && b[1] == 168) return true;                 // 192.168.0.0/16
            if (b[0] >= 224) return true;                                // Multicast & Reserved
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.Equals(IPAddress.IPv6None) || ip.Equals(IPAddress.IPv6Any)) return true;
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6Teredo) return true;
            byte[] b = ip.GetAddressBytes();
            if ((b[0] & 0xFE) == 0xFC) return true; // fc00::/7 Unique Local
            return false;
        }

        return true;
    }

    public static string ExtractDomain(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return "";
        string h = u.Host;
        return h.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? h[4..] : h;
    }
}
