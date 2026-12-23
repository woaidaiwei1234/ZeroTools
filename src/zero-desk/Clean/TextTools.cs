using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Zero
{
    internal sealed class TextRules
    {
        internal bool Trim, Compact, RemoveEmpty, Unique, IgnoreCase, Join;
    }
    internal sealed class TextOutput
    {
        internal string Value;
        internal int DuplicateCount, Joined, EmptyRemoved;
    }
    internal static class TextTools
    {
        internal const int MaxLength=250000;
        static readonly Regex Item = new Regex(@"^(?:[-+*•]\s|[#>]|[0-9]{1,5}[.、)](?:\s|[^\d])|[（(][0-9一二三四五六七八九十]{1,5}[)）]|[一二三四五六七八九十]{1,4}、)",
            RegexOptions.CultureInvariant);
        static readonly Regex Spaces = new Regex(@"[ \t\u3000]+");
        internal static string Newlines(string original)
        {
            return original.Replace("\r\n","\n").Replace('\r','\n').Replace('\u2028','\n').Replace('\u2029','\n');
        }
        static bool Cjk(char c)
        {
            return (c>='\u2E80' && c<='\u9FFF') || (c>='\uAC00' && c<='\uD7A3') ||
                (c>='\uF900' && c<='\uFAFF') || (c>='\uFF01' && c<='\uFF60') || Char.IsSurrogate(c);
        }
        static bool InsertSpace(char left, char right)
        {
            if (Cjk(left) || Cjk(right) || Char.IsWhiteSpace(left) || Char.IsWhiteSpace(right)) return false;
            if ("-‐—([{“\u2018/".IndexOf(left)>=0 || ".,!?;:)]}”\u2019".IndexOf(right)>=0) return false;
            return true;
        }
        static IEnumerable<string> JoinLines(IEnumerable<string> lines, TextOutput counts)
        {
            var run=new StringBuilder();
            foreach (var raw in lines)
            {
                string line=raw.Trim();
                if (line.Length==0 || Item.IsMatch(line))
                {
                    if (run.Length>0) { yield return run.ToString(); run.Clear(); }
                    if (line.Length==0) { yield return ""; continue; }
                }
                if (run.Length>0)
                {
                    if (InsertSpace(run[run.Length-1],line[0])) run.Append(' ');
                    counts.Joined++;
                }
                run.Append(line);
            }
            if (run.Length>0) yield return run.ToString();
        }
        internal static TextOutput Clean(string input, TextRules rules)
        {
            if (input.Length>MaxLength) throw new ArgumentException("请分段处理，每次最多 25 万个文本单元。");
            var result=new TextOutput();
            var initial=Newlines(input).Split('\n');
            var processed=new List<string>(initial.Length);
            foreach (var raw in initial)
            {
                string line=rules.Trim ? raw.Trim() : raw;
                if (rules.Compact) line=Spaces.Replace(line," ");
                processed.Add(line);
            }
            var distinct=new HashSet<string>(rules.IgnoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            var lines=rules.Join ? JoinLines(processed,result) : processed;
            var final=new List<string>();
            foreach (string line in lines)
            {
                if (String.IsNullOrWhiteSpace(line))
                {
                    if (rules.RemoveEmpty) { result.EmptyRemoved++; continue; }
                }
                else if (rules.Unique && !distinct.Add(line)) { result.DuplicateCount++; continue; }
                final.Add(line);
            }
            result.Value=String.Join("\r\n",final);
            return result;
        }
        internal static string Stats(string text)
        {
            if (text.Length==0) return "0 行   ·   0 字符";
            var normalized=Newlines(text);
            int lines = 1, count = 0;
            for (int i=0;i<normalized.Length;i++)
            {
                if (normalized[i]=='\n') { ++lines; continue; }
                if (Char.IsSurrogatePair(normalized,i)) ++i;
                ++count;
            }
            return lines.ToString("N0")+" 行   ·   "+count.ToString("N0")+" 字符";
        }
    }
}
