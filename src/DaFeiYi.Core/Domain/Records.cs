using System.Text;
using System.Text.RegularExpressions;

namespace DaFeiYi.Core;

public sealed class ConversationTurn
{
    public string Question { get; set; } = "";
    public string Answer { get; set; } = "";
}

public sealed class CachedResult
{
    public string Source { get; set; } = "";
    public string Answer { get; set; } = "";
    public string Mode { get; set; } = TranslateMode.Translate;
    public string Model { get; set; } = "";
    public string SystemPrompt { get; set; } = "";
    public string CreatedUtc { get; set; } = "";
    public string? UpdatedUtc { get; set; }
    public List<ConversationTurn> Turns { get; set; } = [];
    public List<SearchSource> Sources { get; set; } = [];
    public string TraceSummary { get; set; } = "";

    public string Transcript(bool englishUi = false)
    {
        var sb = new StringBuilder(Answer);
        if (Turns is null) return sb.ToString();
        for (int i = 0; i < Turns.Count; i++)
        {
            sb.Append("\n\n---\n\n### ")
              .Append(englishUi ? "Follow-up " : "追问 ")
              .Append(i + 1)
              .Append("\n\n")
              .Append(Turns[i].Question)
              .Append("\n\n")
              .Append(Turns[i].Answer);
        }
        return sb.ToString();
    }
}

public sealed class TermEntry
{
    public string Id { get; set; } = "";
    public string Term { get; set; } = "";
    public string Explanation { get; set; } = "";
    public string Context { get; set; } = "";
    public string Note { get; set; } = "";
    public string PreferredTranslation { get; set; } = "";
    public string CreatedUtc { get; set; } = "";
    public string UpdatedUtc { get; set; } = "";

    public string Preview => MakePreview(string.IsNullOrWhiteSpace(PreferredTranslation) ? Explanation : PreferredTranslation);

    public TermEntry Clone() => (TermEntry)MemberwiseClone();

    public static string MakePreview(string? raw)
    {
        string text = raw is null ? "" : raw.Length > 1000 ? raw[..1000] : raw;
        text = Regex.Replace(text, @"[\r\n\t]+", " ");
        text = Regex.Replace(text, @"[\*`#>|]", "");
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length > 80 ? text[..80] + "…" : text;
    }
}

public sealed record TermMatch(int Start, int Length, TermEntry Entry);

public sealed class ReadingMaterial
{
    public string Id { get; set; } = "";
    public string? Text { get; set; }
    public ImagePayload? Image { get; set; }
    public ReadingMaterial Clone() => new() { Id = Id, Text = Text, Image = Image?.Clone() };
}

public sealed class ReadingTurn
{
    public string Question { get; set; } = "";
    public string Answer { get; set; } = "";
    public ReadingTurn Clone() => new() { Question = Question, Answer = Answer };
}

public sealed class ReadingSession
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public int NextMaterialId { get; set; } = 1;
    public List<ReadingMaterial> Materials { get; set; } = [];
    public List<ReadingTurn> Turns { get; set; } = [];

    public ReadingSession Clone() => new()
    {
        Id = Id,
        Title = Title,
        NextMaterialId = NextMaterialId,
        Materials = Materials.Select(m => m.Clone()).ToList(),
        Turns = Turns.Select(t => t.Clone()).ToList()
    };
}

public sealed class ReadingSnapshot
{
    public string Title { get; set; } = "";
    public string SessionId { get; set; } = "";
    public int Version { get; set; }
    public List<ReadingMaterial> Materials { get; set; } = [];
    public List<ReadingTurn> Turns { get; set; } = [];
}

public static class ReadingLimits
{
    public const int MaxSessions = 8;
    public const int MaxMaterials = 12;
    public const int MaxImages = 4;
    public const int MaxTextChars = 24000;
    public const int MaxImageBytes = 6 * 1024 * 1024;
    public const int MaxSessionImageBytes = 12 * 1024 * 1024;
    public const int MaxQuestionChars = 6000;
    public const int MaxAnswerChars = 16000;
    public const int MaxTurns = 6;
    public const int MaxTitleChars = 64;
    public const int MaxImageSide = 2048;
    public const int MaxJsonBytes = 160 * 1024 * 1024;
    public const int MaxEncryptedBytes = 180 * 1024 * 1024;
}

public static class ReadingNames
{
    public static string Label(IList<ReadingMaterial> materials, ReadingMaterial target, bool englishUi = false)
    {
        int n = 0;
        foreach (var item in materials)
        {
            if ((item.Image is null) == (target.Image is null)) n++;
            if (item.Id == target.Id) break;
        }
        return (target.Image is null ? (englishUi ? "Text" : "文字") : (englishUi ? "Image" : "图片")) + " " + n;
    }

    public static string Transcript(ReadingSession session, bool englishUi = false)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < session.Turns.Count; i++)
        {
            if (i > 0) sb.Append("\n\n---\n\n");
            sb.Append("### ")
              .Append(englishUi ? "Question " : "提问 ")
              .Append(i + 1)
              .Append("\n\n")
              .Append(session.Turns[i].Question)
              .Append("\n\n")
              .Append(session.Turns[i].Answer);
        }
        return sb.ToString();
    }
}

public sealed record RectBox(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public bool Contains(double px, double py) => px >= Left && px <= Right && py >= Top && py <= Bottom;
}

public sealed class RecognizedWord
{
    public string Text { get; set; } = "";
    public RectBox Bounds { get; set; } = new(0, 0, 0, 0);
    public int Line { get; set; }
}

public sealed class OcrDocument
{
    public List<RecognizedWord> Words { get; set; } = [];

    private int FindAt(double x, double y)
    {
        int best = -1;
        double dist = 12;
        for (int i = 0; i < Words.Count; i++)
        {
            var b = Words[i].Bounds;
            double dx = Math.Max(Math.Max(b.Left - x, x - b.Right), 0);
            double dy = Math.Max(Math.Max(b.Top - y, y - b.Bottom), 0);
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d <= dist) { best = i; dist = d; if (d == 0) break; }
        }
        return best;
    }

    public IList<int> Indices(double x1, double y1, double x2, double y2, bool rectangle)
    {
        var found = new List<int>();
        if (rectangle)
        {
            var box = new RectBox(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
            for (int i = 0; i < Words.Count; i++)
            {
                var b = Words[i].Bounds;
                if (box.Contains(b.Left + b.Width / 2, b.Top + b.Height / 2)) found.Add(i);
            }
            return found;
        }
        int s = FindAt(x1, y1), e = FindAt(x2, y2);
        if (s < 0 || e < 0) return found;
        for (int i = Math.Min(s, e); i <= Math.Max(s, e); i++) found.Add(i);
        return found;
    }

    private static bool IsHan(char c) => c is >= '\u3400' and <= '\u9fff';

    public string Text(IEnumerable<int> indices)
    {
        var sb = new StringBuilder();
        int lastLine = -1;
        foreach (int i in indices)
        {
            var w = Words[i];
            if (string.IsNullOrEmpty(w.Text)) continue;
            if (sb.Length > 0)
            {
                if (lastLine != w.Line) sb.Append('\n');
                else if (!(IsHan(sb[^1]) && IsHan(w.Text[0]))) sb.Append(' ');
            }
            sb.Append(w.Text);
            lastLine = w.Line;
        }
        return sb.ToString();
    }

    public string Select(double x1, double y1, double x2, double y2, bool rectangle) =>
        Text(Indices(x1, y1, x2, y2, rectangle));
}
