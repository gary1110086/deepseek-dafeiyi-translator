using System.Text;
using System.Text.RegularExpressions;

namespace DaFeiYi.Core;

public sealed record PdfHealResult(string Text, bool WasHealed);

public static class PdfTextHealer
{
    private static readonly Regex ListOrStructPrefix = new(
        @"^(?:#{1,6}\s|>\s?|[-*+•▪◦]\s|\d+[.)]\s|\(\d+\)\s|\[\d+\]\s|\||```|~~~|\$\$|\\\[)",
        RegexOptions.Compiled);

    private static readonly Regex CodeStart = new(
        @"^(?:using\s+|import\s+|from\s+\S+\s+import|def\s+|class\s+|struct\s+|enum\s+|interface\s+|public\s+|private\s+|protected\s+|internal\s+|static\s+|const\s+|let\s+|var\s+|function\s+|return\b|if\s*\(|for\s*\(|while\s*\(|switch\s*\(|#include\b|#define\b|@)",
        RegexOptions.Compiled);

    public static PdfHealResult Heal(string? raw)
    {
        if (string.IsNullOrEmpty(raw) || (!raw.Contains('\n') && !raw.Contains('\r')))
            return new(raw ?? "", false);

        string normalized = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] lines = normalized.Split('\n');
        if (lines.Length <= 1) return new(raw, false);

        // Quick bail-out if the selection is clearly source code or structured markup
        int codeSignals = 0, nonEmpty = 0;
        foreach (string l in lines)
        {
            if (string.IsNullOrWhiteSpace(l)) continue;
            nonEmpty++;
            if (LooksLikeCodeLine(l)) codeSignals++;
        }
        if (nonEmpty >= 2 && codeSignals * 2 >= nonEmpty)
            return new(raw, false);

        var sb = new StringBuilder(normalized.Length);
        bool inFence = false;
        bool healed = false;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            string trimmed = line.Trim();

            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                if (sb.Length > 0 && sb[^1] != '\n') sb.Append('\n');
                sb.Append(line);
                if (i < lines.Length - 1) sb.Append('\n');
                inFence = !inFence;
                continue;
            }

            if (inFence)
            {
                sb.Append(line);
                if (i < lines.Length - 1) sb.Append('\n');
                continue;
            }

            // Preserve paragraph breaks (blank lines)
            if (trimmed.Length == 0)
            {
                while (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
                if (sb.Length > 0 && !EndsWithDoubleNewline(sb))
                {
                    if (sb[^1] != '\n') sb.Append('\n');
                    sb.Append('\n');
                }
                continue;
            }

            if (sb.Length == 0 || sb[^1] == '\n')
            {
                sb.Append(trimmed);
                continue;
            }

            // Decide whether previous accumulated line should join with current line
            string prevRaw = lines[i - 1];
            string prev = prevRaw.Trim();
            if (ShouldKeepBreak(prev, trimmed))
            {
                sb.Append('\n').Append(trimmed);
                continue;
            }

            // De-hyphenate wrapped lowercase Latin words: "algo-\nrithm" -> "algorithm"
            if (prev.Length >= 2 && prev[^1] == '-' && IsAsciiLetter(prev[^2]) && IsAsciiLower(trimmed[0]))
            {
                sb.Length -= 1; // drop trailing hyphen
                sb.Append(trimmed);
                healed = true;
                continue;
            }

            // Keep intentional hyphen for capitalized/numeric compound wraps ("X-\nRay" -> "X-Ray")
            if (prev.Length >= 2 && prev[^1] == '-' && (char.IsLetterOrDigit(prev[^2])) && char.IsLetterOrDigit(trimmed[0]))
            {
                sb.Append(trimmed);
                healed = true;
                continue;
            }

            // Join CJK-to-CJK without inserting bogus spaces; otherwise insert single space
            char lastChar = prev[^1];
            char nextChar = trimmed[0];
            if (IsCjkOrCjkPunct(lastChar) && IsCjkOrCjkPunct(nextChar))
                sb.Append(trimmed);
            else
                sb.Append(' ').Append(trimmed);

            healed = true;
        }

        string output = sb.ToString();
        return healed && output != raw ? new(output, true) : new(raw, false);
    }

    private static bool ShouldKeepBreak(string prev, string next)
    {
        if (prev.Length == 0 || next.Length == 0) return true;
        if (ListOrStructPrefix.IsMatch(prev) || ListOrStructPrefix.IsMatch(next)) return true;
        if (LooksLikeCodeLine(prev) || LooksLikeCodeLine(next)) return true;

        char end = prev[^1];
        // Colon usually introduces a list or equation; preserve break
        if (end is ':' or '：') return true;
        // Short line ending in sentence punctuation is likely a paragraph end or heading
        if (prev.Length < 28 && end is '.' or '。' or '!' or '！' or '?' or '？') return true;
        return false;
    }

    private static bool LooksLikeCodeLine(string line)
    {
        if (line.StartsWith("  ", StringComparison.Ordinal) || line.StartsWith('\t')) return true;
        string t = line.Trim();
        if (t.Length == 0) return false;
        if (CodeStart.IsMatch(t)) return true;
        if (t.EndsWith('{') || t.EndsWith('}') || t.EndsWith(';') || t.EndsWith("=>", StringComparison.Ordinal) || t.StartsWith("//", StringComparison.Ordinal))
            return true;
        int codePunct = 0;
        foreach (char c in t)
            if (c is '{' or '}' or ';' or '=' or '<' or '>' or '[' or ']') codePunct++;
        return t.Length >= 6 && codePunct >= 4 && codePunct * 5 >= t.Length;
    }

    private static bool EndsWithDoubleNewline(StringBuilder sb) =>
        sb.Length >= 2 && sb[^1] == '\n' && sb[^2] == '\n';

    private static bool IsAsciiLetter(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');
    private static bool IsAsciiLower(char c) => c is >= 'a' and <= 'z';
    private static bool IsCjkOrCjkPunct(char c) =>
        c is (>= '\u3000' and <= '\u303f')
          or (>= '\u3400' and <= '\u9fff')
          or (>= '\uf900' and <= '\ufaff')
          or (>= '\uff00' and <= '\uffef');
}

public enum DiffOp { Equal, Delete, Insert }

public sealed record DiffSegment(DiffOp Op, string Text);

public sealed record DiffSummary(IReadOnlyList<DiffSegment> Segments, int Deletions, int Insertions)
{
    public bool HasChanges => Deletions > 0 || Insertions > 0;
}

public static class InlineDiffEngine
{
    private const long MaxFineMatrixCells = 160_000;

    public static DiffSummary Compare(string? original, string? revised)
    {
        string a = original ?? "";
        string b = revised ?? "";
        if (a == b)
            return new(a.Length == 0 ? [] : [new(DiffOp.Equal, a)], 0, 0);
        if (a.Length == 0)
            return new([new(DiffOp.Insert, b)], 0, 1);
        if (b.Length == 0)
            return new([new(DiffOp.Delete, a)], 1, 0);

        var tokA = Tokenize(a);
        var tokB = Tokenize(b);

        // Trim identical prefix & suffix before DP
        int prefix = 0;
        int minLen = Math.Min(tokA.Count, tokB.Count);
        while (prefix < minLen && tokA[prefix] == tokB[prefix]) prefix++;

        int suffix = 0;
        while (suffix < minLen - prefix && tokA[tokA.Count - 1 - suffix] == tokB[tokB.Count - 1 - suffix]) suffix++;

        int midA = tokA.Count - prefix - suffix;
        int midB = tokB.Count - prefix - suffix;

        var raw = new List<DiffSegment>();
        if (prefix > 0)
            raw.Add(new(DiffOp.Equal, JoinRange(tokA, 0, prefix)));

        if (midA == 0 && midB > 0)
        {
            raw.Add(new(DiffOp.Insert, JoinRange(tokB, prefix, midB)));
        }
        else if (midB == 0 && midA > 0)
        {
            raw.Add(new(DiffOp.Delete, JoinRange(tokA, prefix, midA)));
        }
        else if (midA > 0 && midB > 0)
        {
            if ((long)midA * midB <= MaxFineMatrixCells)
            {
                ComputeLcs(tokA, prefix, midA, tokB, prefix, midB, raw);
            }
            else
            {
                // Coarse sentence/line fallback for very large texts
                var coarseA = TokenizeCoarse(JoinRange(tokA, prefix, midA));
                var coarseB = TokenizeCoarse(JoinRange(tokB, prefix, midB));
                if ((long)coarseA.Count * coarseB.Count <= MaxFineMatrixCells)
                    ComputeLcs(coarseA, 0, coarseA.Count, coarseB, 0, coarseB.Count, raw);
                else
                {
                    raw.Add(new(DiffOp.Delete, JoinRange(tokA, prefix, midA)));
                    raw.Add(new(DiffOp.Insert, JoinRange(tokB, prefix, midB)));
                }
            }
        }

        if (suffix > 0)
            raw.Add(new(DiffOp.Equal, JoinRange(tokA, tokA.Count - suffix, suffix)));

        return MergeAndSummarize(raw);
    }

    private static void ComputeLcs(List<string> a, int offA, int lenA, List<string> b, int offB, int lenB, List<DiffSegment> output)
    {
        int[,] dp = new int[lenA + 1, lenB + 1];
        for (int i = lenA - 1; i >= 0; i--)
        {
            for (int j = lenB - 1; j >= 0; j--)
            {
                dp[i, j] = a[offA + i] == b[offB + j]
                    ? dp[i + 1, j + 1] + 1
                    : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            }
        }

        int ia = 0, ib = 0;
        while (ia < lenA && ib < lenB)
        {
            if (a[offA + ia] == b[offB + ib])
            {
                output.Add(new(DiffOp.Equal, a[offA + ia]));
                ia++; ib++;
            }
            else if (dp[ia + 1, ib] >= dp[ia, ib + 1])
            {
                output.Add(new(DiffOp.Delete, a[offA + ia]));
                ia++;
            }
            else
            {
                output.Add(new(DiffOp.Insert, b[offB + ib]));
                ib++;
            }
        }
        while (ia < lenA) output.Add(new(DiffOp.Delete, a[offA + ia++]));
        while (ib < lenB) output.Add(new(DiffOp.Insert, b[offB + ib++]));
    }

    private static DiffSummary MergeAndSummarize(List<DiffSegment> raw)
    {
        var merged = Coalesce(raw);

        // Semantic cleanup: absorb pure-whitespace Equal bridges flanked by edits
        // so English phrase rewrites stay grouped instead of chopping word-by-word on spaces.
        bool changed = true;
        while (changed)
        {
            changed = false;
            var next = new List<DiffSegment>(merged.Count + 2);
            for (int i = 0; i < merged.Count; i++)
            {
                if (i > 0 && i < merged.Count - 1
                    && merged[i].Op == DiffOp.Equal
                    && string.IsNullOrWhiteSpace(merged[i].Text)
                    && !merged[i].Text.Contains('\n')
                    && merged[i - 1].Op != DiffOp.Equal
                    && merged[i + 1].Op != DiffOp.Equal)
                {
                    next.Add(new(DiffOp.Delete, merged[i].Text));
                    next.Add(new(DiffOp.Insert, merged[i].Text));
                    changed = true;
                }
                else
                {
                    next.Add(merged[i]);
                }
            }
            merged = CanonicalizeEditRuns(Coalesce(next));
        }

        int dels = 0, ins = 0;
        foreach (var s in merged)
        {
            if (string.IsNullOrWhiteSpace(s.Text)) continue;
            if (s.Op == DiffOp.Delete) dels++;
            else if (s.Op == DiffOp.Insert) ins++;
        }
        return new(merged.AsReadOnly(), dels, ins);
    }

    private static List<DiffSegment> Coalesce(List<DiffSegment> items)
    {
        var merged = new List<DiffSegment>(items.Count);
        foreach (var seg in items)
        {
            if (seg.Text.Length == 0) continue;
            if (merged.Count > 0 && merged[^1].Op == seg.Op)
                merged[^1] = new(seg.Op, merged[^1].Text + seg.Text);
            else
                merged.Add(seg);
        }
        return merged;
    }

    // Group any contiguous Delete/Insert run into a single Delete followed by a single Insert,
    // preserving exact original/revised reconstruction losslessly.
    private static List<DiffSegment> CanonicalizeEditRuns(List<DiffSegment> items)
    {
        var result = new List<DiffSegment>(items.Count);
        var del = new StringBuilder();
        var ins = new StringBuilder();
        void Flush()
        {
            if (del.Length > 0) { result.Add(new(DiffOp.Delete, del.ToString())); del.Clear(); }
            if (ins.Length > 0) { result.Add(new(DiffOp.Insert, ins.ToString())); ins.Clear(); }
        }
        foreach (var seg in items)
        {
            if (seg.Op == DiffOp.Equal)
            {
                Flush();
                result.Add(seg);
            }
            else if (seg.Op == DiffOp.Delete) del.Append(seg.Text);
            else ins.Append(seg.Text);
        }
        Flush();
        return result;
    }

    private static List<string> Tokenize(string text)
    {
        var list = new List<string>(text.Length / 2 + 4);
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                list.Add("\r\n");
                i += 2;
            }
            else if (c is '\n' or '\r')
            {
                list.Add(c.ToString());
                i++;
            }
            else if (c is ' ' or '\t')
            {
                int start = i;
                while (i < text.Length && text[i] is ' ' or '\t') i++;
                list.Add(text[start..i]);
            }
            else if (IsLatinWordChar(c))
            {
                int start = i;
                while (i < text.Length && IsLatinWordChar(text[i])) i++;
                list.Add(text[start..i]);
            }
            else
            {
                // Individual CJK ideograph or single punctuation mark
                list.Add(c.ToString());
                i++;
            }
        }
        return list;
    }

    private static List<string> TokenizeCoarse(string text)
    {
        var list = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '\n' or '.' or '。' or '!' or '！' or '?' or '？' or ';' or '；')
            {
                list.Add(text[start..(i + 1)]);
                start = i + 1;
            }
        }
        if (start < text.Length) list.Add(text[start..]);
        return list;
    }

    private static string JoinRange(List<string> list, int offset, int count)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++) sb.Append(list[offset + i]);
        return sb.ToString();
    }

    private static bool IsLatinWordChar(char c) =>
        c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '\'';
}
