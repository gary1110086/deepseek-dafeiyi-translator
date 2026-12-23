using System.Text;
using System.Text.Json;
using DaFeiYi.Core;

namespace DaFeiYi.Storage;

public sealed class ReadingStore
{
    public sealed class StoredImage { public string Png { get; set; } = ""; public string Action { get; set; } = "explain"; public string Question { get; set; } = ""; public int Width { get; set; } public int Height { get; set; } }
    public sealed class StoredMaterial { public string Id { get; set; } = ""; public string? Text { get; set; } public StoredImage? Image { get; set; } }
    public sealed class StoredSession { public string Id { get; set; } = ""; public string Title { get; set; } = ""; public int NextMaterialId { get; set; } = 1; public List<StoredMaterial> Materials { get; set; } = []; public List<ReadingTurn> Turns { get; set; } = []; }
    public sealed class StoredLibrary { public int Schema { get; set; } = 1; public int Version { get; set; } public string? ActiveId { get; set; } public List<StoredSession> Sessions { get; set; } = []; }

    private readonly string? _path;
    private readonly Action<string, byte[]> _persist;
    private List<ReadingSession> _sessions = [];
    private string? _activeId;

    public string LoadError { get; private set; } = "";
    public bool IsReadOnly { get; private set; }
    public int Version { get; private set; }
    public List<ReadingSession> Sessions => _sessions.Select(s => s.Clone()).ToList();
    public ReadingSession? Active => Find(_sessions, _activeId)?.Clone();

    public ReadingStore(string? path = null, Action<string, byte[]>? persist = null)
    {
        _path = path;
        _persist = persist ?? ((p, b) => LocalVault.WriteAtomic(p, b));
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        try
        {
            byte[] plain = LocalVault.UnprotectFile(path, ReadingLimits.MaxEncryptedBytes);
            if (plain.Length > ReadingLimits.MaxJsonBytes) throw new InvalidDataException();
            var data = JsonSerializer.Deserialize<StoredLibrary>(plain, LocalVault.ReadJson);
            _sessions = Restore(data);
            _activeId = data!.ActiveId;
            Version = data.Version;
        }
        catch
        {
            LoadError = "无法读取阅读对话，原文件已保留。请恢复备份后重试。";
            IsReadOnly = true;
        }
    }

    public ReadingSession Create(string? title)
    {
        Writable();
        string t = NormalizeTitle(title);
        if (_sessions.Count >= ReadingLimits.MaxSessions) throw new ArgumentException("最多保存 8 个阅读专题。");
        var next = Sessions;
        var s = new ReadingSession { Id = Guid.NewGuid().ToString("N"), Title = t };
        next.Add(s);
        Commit(next, s.Id);
        return s.Clone();
    }

    public ReadingSession Import(ReadingSession? source, string? title)
    {
        Writable();
        if (source is null) throw new ArgumentException("请先添加本次提问的内容。");
        if (_sessions.Count >= ReadingLimits.MaxSessions) throw new ArgumentException("最多保存 8 个专题。");
        var imp = source.Clone();
        imp.Id = Guid.NewGuid().ToString("N");
        imp.Title = NormalizeTitle(title);
        ValidateMaterials(imp.Materials);
        foreach (var turn in imp.Turns) ValidateTurn(turn.Question, turn.Answer);
        var next = Sessions;
        next.Add(imp);
        Commit(next, imp.Id);
        return imp.Clone();
    }

    public ReadingSession Activate(string id)
    {
        Writable();
        var sel = Find(_sessions, id) ?? throw new ArgumentException("找不到该阅读专题。");
        if (_activeId != id) Commit(Sessions, id);
        return sel.Clone();
    }

    public void Rename(string? title)
    {
        Writable();
        string t = NormalizeTitle(title);
        var cur = RequireActive();
        if (cur.Title == t) return;
        var next = Sessions;
        Find(next, _activeId)!.Title = t;
        Commit(next, _activeId);
    }

    public ReadingMaterial AddText(string? text)
    {
        Writable();
        string trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0) throw new ArgumentException("请加入非空文字。");
        if (trimmed.Length > ReadingLimits.MaxTextChars) throw new ArgumentException("阅读文字合计最多 24000 字符。");
        var cur = Find(_sessions, _activeId);
        if (cur is not null)
            foreach (var e in cur.Materials)
                if (e.Image is null && e.Text == trimmed) return e.Clone();

        var next = Sessions;
        string? targetId = _activeId;
        var target = EnsureActive(next, ref targetId);
        if (target.NextMaterialId == int.MaxValue) throw new ArgumentException("材料编号已达上限。");
        var mat = new ReadingMaterial { Id = "M" + target.NextMaterialId++, Text = trimmed };
        target.Materials.Add(mat);
        ValidateMaterials(target.Materials);
        target.Turns.Clear();
        Commit(next, targetId);
        return mat.Clone();
    }

    public ReadingMaterial AddImage(ImagePayload image) => AddImages([image])[0];

    public List<ReadingMaterial> AddImages(IEnumerable<ImagePayload> images)
    {
        Writable();
        ArgumentNullException.ThrowIfNull(images);
        var incoming = new List<ImagePayload>();
        foreach (var img in images)
        {
            if (incoming.Count >= ReadingLimits.MaxImages) throw new ArgumentException("每次最多加入 4 张图片。");
            ValidateImage(img);
            incoming.Add(img.Clone());
        }
        var result = new List<ReadingMaterial>();
        if (incoming.Count == 0) return result;
        var next = Sessions;
        string? targetId = _activeId;
        var cur = EnsureActive(next, ref targetId);
        var byHash = new Dictionary<string, ReadingMaterial>(StringComparer.Ordinal);
        foreach (var m in cur.Materials)
            if (m.Image is not null && !byHash.ContainsKey(m.Image.Hash)) byHash[m.Image.Hash] = m;

        bool changed = false;
        foreach (var img in incoming)
        {
            if (!byHash.TryGetValue(img.Hash, out var m))
            {
                if (cur.NextMaterialId == int.MaxValue) throw new ArgumentException("材料编号已达上限。");
                m = new ReadingMaterial { Id = "M" + cur.NextMaterialId++, Image = img };
                cur.Materials.Add(m);
                byHash[img.Hash] = m;
                changed = true;
            }
            result.Add(m.Clone());
        }
        if (changed)
        {
            ValidateMaterials(cur.Materials);
            cur.Turns.Clear();
            Commit(next, targetId);
        }
        return result;
    }

    public void Remove(string materialId)
    {
        Writable();
        var cur = Find(_sessions, _activeId);
        if (cur is null || !cur.Materials.Exists(m => m.Id == materialId)) return;
        var next = Sessions;
        cur = Find(next, _activeId)!;
        cur.Materials.RemoveAll(m => m.Id == materialId);
        cur.Turns.Clear();
        Commit(next, _activeId);
    }

    public void Clear()
    {
        Writable();
        var cur = Find(_sessions, _activeId);
        if (cur is null || (cur.Materials.Count == 0 && cur.Turns.Count == 0)) return;
        var next = Sessions;
        cur = Find(next, _activeId)!;
        cur.Materials.Clear();
        cur.Turns.Clear();
        Commit(next, _activeId);
    }

    public void Complete(string question, string answer)
    {
        Writable();
        ValidateTurn(question, answer);
        var cur = RequireActive();
        if (cur.Materials.Count == 0) throw new ArgumentException("请先加入阅读材料。");
        var next = Sessions;
        cur = Find(next, _activeId)!;
        cur.Turns.Add(new ReadingTurn { Question = question, Answer = answer });
        if (cur.Turns.Count > ReadingLimits.MaxTurns) cur.Turns.RemoveAt(0);
        Commit(next, _activeId);
    }

    public ReadingSnapshot? Snapshot()
    {
        var c = Active;
        return c is null ? null : new ReadingSnapshot { Title = c.Title, SessionId = c.Id, Version = Version, Materials = c.Materials, Turns = c.Turns };
    }

    private ReadingSession EnsureActive(List<ReadingSession> next, ref string? targetId)
    {
        var cur = Find(next, targetId);
        if (cur is not null) return cur;
        if (next.Count >= ReadingLimits.MaxSessions) throw new ArgumentException("最多保存 8 个阅读专题。");
        cur = new ReadingSession { Id = Guid.NewGuid().ToString("N"), Title = "本次阅读" };
        next.Add(cur);
        targetId = cur.Id;
        return cur;
    }

    private void Writable() { if (IsReadOnly) throw new IOException("阅读对话文件无法读取，当前禁止保存。"); }
    private ReadingSession RequireActive() => Find(_sessions, _activeId) ?? throw new ArgumentException("请先加入材料。");

    private void Commit(List<ReadingSession> next, string? nextActive)
    {
        int nextVersion;
        try
        {
            nextVersion = checked(Version + 1);
            if (_path is not null)
            {
                byte[] json = JsonSerializer.SerializeToUtf8Bytes(ToStored(next, nextActive, nextVersion), LocalVault.WriteJson);
                if (json.Length > ReadingLimits.MaxJsonBytes) throw new InvalidDataException();
                byte[] enc = LocalVault.Protect(json);
                if (enc.Length > ReadingLimits.MaxEncryptedBytes) throw new InvalidDataException();
                _persist(_path, enc);
            }
        }
        catch { throw new IOException("阅读对话保存失败，之前内容已保留。"); }
        _sessions = next;
        _activeId = nextActive;
        Version = nextVersion;
    }

    private static string NormalizeTitle(string? title)
    {
        string t = (title ?? "").Trim();
        if (t.Length == 0) t = "本次阅读";
        if (t.Length > ReadingLimits.MaxTitleChars) throw new ArgumentException("专题名称最多 64 字符。");
        return t;
    }

    private static ReadingSession? Find(List<ReadingSession> values, string? id) =>
        id is null ? null : values.Find(s => s.Id == id);

    private static void ValidateImage(ImagePayload? i)
    {
        if (i is null || i.Png.Length == 0) throw new ArgumentException("请加入非空图片。");
        if (i.Png.Length > ReadingLimits.MaxImageBytes || i.Width < 1 || i.Height < 1 || Math.Max(i.Width, i.Height) > ReadingLimits.MaxImageSide)
            throw new ArgumentException("单图最多 6 MiB，最长边最多 2048 像素。");
        if (i.Question.Length > ReadingLimits.MaxQuestionChars) throw new ArgumentException("图片补充问题最多 6000 字符。");
        if (i.Action is not ("explain" or "translate" or "formula" or "chart")) throw new ArgumentException("图片操作无效。");
    }

    private static void ValidateTurn(string q, string a)
    {
        if (string.IsNullOrWhiteSpace(q) || string.IsNullOrWhiteSpace(a) || q.Length > ReadingLimits.MaxQuestionChars || a.Length > ReadingLimits.MaxAnswerChars)
            throw new ArgumentException("问题或回答超出长度限制。");
    }

    private static void ValidateMaterials(List<ReadingMaterial> materials)
    {
        if (materials.Count > ReadingLimits.MaxMaterials) throw new ArgumentException("每个对话最多 12 份材料。");
        int text = 0, images = 0, bytes = 0;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in materials)
        {
            if (m is null || !ids.Add(m.Id)) throw new ArgumentException("材料编号无效。");
            if (m.Image is not null)
            {
                if (!string.IsNullOrEmpty(m.Text)) throw new ArgumentException("图片材料格式无效。");
                ValidateImage(m.Image); images++; bytes += m.Image.Png.Length;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(m.Text) || m.Text != m.Text.Trim()) throw new ArgumentException("文字材料格式无效。");
                text += m.Text.Length;
            }
        }
        if (text > ReadingLimits.MaxTextChars) throw new ArgumentException("阅读文字合计最多 24000 字符。");
        if (images > ReadingLimits.MaxImages || bytes > ReadingLimits.MaxSessionImageBytes) throw new ArgumentException("每个对话最多 4 张图片、合计 12 MiB。");
    }

    private static StoredLibrary ToStored(List<ReadingSession> values, string? active, int version) => new()
    {
        Schema = 1,
        Version = version,
        ActiveId = active,
        Sessions = values.Select(s => new StoredSession
        {
            Id = s.Id,
            Title = s.Title,
            NextMaterialId = s.NextMaterialId,
            Turns = s.Turns,
            Materials = s.Materials.Select(m => new StoredMaterial
            {
                Id = m.Id,
                Text = m.Text,
                Image = m.Image is null ? null : new StoredImage
                {
                    Png = Convert.ToBase64String(m.Image.Png),
                    Width = m.Image.Width,
                    Height = m.Image.Height,
                    Action = m.Image.Action,
                    Question = m.Image.Question
                }
            }).ToList()
        }).ToList()
    };

    private static List<ReadingSession> Restore(StoredLibrary? data)
    {
        if (data is null || data.Schema != 1 || data.Version < 0 || data.Sessions is null || data.Sessions.Count > ReadingLimits.MaxSessions)
            throw new InvalidDataException();
        var values = new List<ReadingSession>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var st in data.Sessions)
        {
            if (st is null || !Guid.TryParseExact(st.Id, "N", out _) || !ids.Add(st.Id) || st.Title != NormalizeTitle(st.Title)
                || st.Materials is null || st.Materials.Count > ReadingLimits.MaxMaterials
                || st.Turns is null || st.Turns.Count > ReadingLimits.MaxTurns || st.NextMaterialId < 1)
                throw new InvalidDataException();
            var s = new ReadingSession { Id = st.Id, Title = st.Title, NextMaterialId = st.NextMaterialId };
            foreach (var m in st.Materials)
            {
                if (m is null || string.IsNullOrEmpty(m.Id) || m.Id[0] != 'M'
                    || !int.TryParse(m.Id[1..], out int n) || n < 1 || m.Id != "M" + n || n >= st.NextMaterialId)
                    throw new InvalidDataException();
                var i = m.Image;
                if (i is not null && (i.Png is null || i.Png.Length > ((ReadingLimits.MaxImageBytes + 2) / 3) * 4))
                    throw new InvalidDataException();
                s.Materials.Add(new ReadingMaterial
                {
                    Id = m.Id,
                    Text = m.Text,
                    Image = i is null ? null : new ImagePayload(Convert.FromBase64String(i.Png!), i.Width, i.Height, i.Action, i.Question)
                });
            }
            ValidateMaterials(s.Materials);
            foreach (var t in st.Turns) { if (t is null) throw new InvalidDataException(); ValidateTurn(t.Question, t.Answer); s.Turns.Add(t.Clone()); }
            if (s.Materials.Count == 0 && s.Turns.Count != 0) throw new InvalidDataException();
            values.Add(s);
        }
        if ((values.Count == 0 && data.ActiveId is not null) || (values.Count > 0 && Find(values, data.ActiveId) is null))
            throw new InvalidDataException();
        return values;
    }
}
