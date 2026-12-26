using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Zero
{
    // Adapted from ZeroTools v1.1.0 Clean/TextTools.cs. Keep line operations
    // ordinal and deterministic even when the Windows display language changes.
    internal static class TextTools
    {
        internal const int MaxLength=250000;
        static readonly Regex Spaces=new Regex(@"[^\S\n\r]+",RegexOptions.CultureInvariant);
        static readonly Regex Addresses=new Regex(
            @"(?<![a-z0-9_@./])(?:https?://|www\.)",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));
        static readonly Regex English=new Regex(@"[a-zA-Z]+(?:['’][a-zA-Z]+)*",RegexOptions.CultureInvariant);
        internal static string Newlines(string input)
        {
            return input.Replace("\r\n","\n").Replace('\r','\n').Replace('\u2028','\n').Replace('\u2029','\n');
        }
        internal static string[] Lines(string input)
        {
            if(input.Length>MaxLength)throw new ArgumentException("内容过长，请分成 25 万个文本单元以内的小段。");
            return input.Length==0?new string[0]:Newlines(input).Split('\n');
        }
        internal static string Sort(string input,bool unique,bool ignoreCase,bool skipBlank,int order)
        {
            var comparer=ignoreCase?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
            IEnumerable<string> lines=Lines(input);
            if(skipBlank)lines=lines.Where(line=>!String.IsNullOrWhiteSpace(line));
            if(unique)
            {
                var seen=new HashSet<string>(comparer);
                lines=lines.Where(line=>seen.Add(line));
            }
            if(order==1)lines=lines.OrderBy(s=>s,comparer);
            if(order==2)lines=lines.OrderByDescending(s=>s,comparer);
            return String.Join("\r\n",lines);
        }
        internal static string Clean(string input,bool trim,bool compact,bool removeEmpty)
        {
            var result=new List<string>();
            foreach(var raw in Lines(input))
            {
                var line=trim?raw.Trim():raw;
                if(removeEmpty && String.IsNullOrWhiteSpace(line))continue;
                result.Add(compact?Spaces.Replace(line," "):line);
            }
            return String.Join("\r\n",result);
        }
        static bool HasWebPrefix(string text,int start)
        {
            return String.Compare(text,start,"https://",0,8,StringComparison.OrdinalIgnoreCase)==0 ||
                String.Compare(text,start,"http://",0,7,StringComparison.OrdinalIgnoreCase)==0 ||
                String.Compare(text,start,"www.",0,4,StringComparison.OrdinalIgnoreCase)==0;
        }
        static int AddressEnd(string text,int start)
        {
            int parens=0,braces=0,brackets=0;
            int i=start;
            for(;i<text.Length;i++)
            {
                char c=text[i];
                if(Char.IsWhiteSpace(c) || "<>\"'“”‘’（）。，、！？；：〈〉《》【】「」".IndexOf(c)>=0)break;
                // Stop at the closing delimiter of an enclosing Markdown link,
                // but allow IPv6 addresses and balanced punctuation in a path.
                if(c=='(')parens++;
                if(c==')' && --parens<0)break;
                if(c=='[')brackets++;
                if(c==']' && --brackets<0)break;
                if(c=='{')braces++;
                if(c=='}' && --braces<0)break;
                if((c==',' || c==';') && HasWebPrefix(text,i+1))break;
            }
            return i;
        }
        internal static string Links(string input,bool unique)
        {
            var seen=new HashSet<string>(StringComparer.Ordinal);
            var result=new List<string>();
            int end=0;
            for(Match match=Addresses.Match(input);match.Success;match=Addresses.Match(input,end))
            {
                int start=match.Index+match.Length;
                end=AddressEnd(input,start);
                int last=end;
                while(last>start && ".,!;:?\u0060".IndexOf(input[last-1])>=0)last--;
                if(start==last)continue;
                var value=input.Substring(match.Index,last-match.Index);
                var full=value.StartsWith("www.",StringComparison.OrdinalIgnoreCase)?"https://"+value:value;
                Uri url;
                if(!Uri.TryCreate(full,UriKind.Absolute,out url) || String.IsNullOrEmpty(url.Host))continue;
                if(!unique || seen.Add(value))result.Add(value);
            }
            return String.Join("\r\n",result);
        }
        internal sealed class Counts
        {
            internal int Han,English,Characters,NonSpace,Lines,Bytes;
        }
        internal static Counts Count(string input)
        {
            var text=Newlines(input);
            var counts=new Counts{Lines=text.Length==0?0:1,English=English.Matches(text).Count,Bytes=Encoding.UTF8.GetByteCount(input)};
            for(int i=0;i<text.Length;i++)
            {
                if(text[i]=='\n'){counts.Lines++;continue;}
                counts.Characters++;
                if(!Char.IsWhiteSpace(text[i]))counts.NonSpace++;
                int code=Char.IsSurrogatePair(text,i)?Char.ConvertToUtf32(text,i++):text[i];
                if(code>=0x3400 && code<=0x4DBF || code>=0x4E00 && code<=0x9FFF ||
                    code>=0xF900 && code<=0xFAFF || code>=0x20000 && code<=0x2A6DF ||
                    code>=0x2A700 && code<=0x2EE5F || code>=0x2F800 && code<=0x2FA1F ||
                    code>=0x30000 && code<=0x3347F || code==0x3007)counts.Han++;
            }
            return counts;
        }
    }
}
