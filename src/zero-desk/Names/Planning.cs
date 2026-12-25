using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Zero
{
    internal sealed class NamedFile
    {
        public string Path;
        public Stamp Stamp;
        public bool Example;
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
    }

    internal sealed class Rules
    {
        public bool Number, KeepOriginal, ByTime;
        public string Find = "", Replace = "", Prefix = "", Suffix = "", Label = "";
        public int Start = 1, Digits = 3;

        public static void Split(string name, out string stem, out string ext)
        {
            int i = name.LastIndexOf('.');
            stem = i > 0 ? name.Substring(0,i) : name;
            ext = i > 0 ? name.Substring(i) : "";
        }
        public string Format(string name, int i)
        {
            string stem, ext;
            Split(name,out stem,out ext);
            string changed;
            if (Number)
                changed = Label + (Start+i).ToString("D"+Digits,CultureInfo.InvariantCulture) + (KeepOriginal ? "_" + stem : "");
            else
                changed = Prefix + (Find.Length == 0 ? stem : stem.Replace(Find,Replace)) + Suffix;
            // Do not retain or lay out long expansions in every preview row.
            if (changed.Length + ext.Length > 255) throw new ArgumentException("文件名过长");
            string result = changed + ext;
            string fresh, nextExt;
            Split(result,out fresh,out nextExt);
            if (String.IsNullOrWhiteSpace(changed) || !String.Equals(nextExt,ext,StringComparison.Ordinal))
                throw new ArgumentException("空名称或扩展名改变");
            return result;
        }
    }

    internal sealed class Change
    {
        public NamedFile File;
        public Stamp? After;
        public string From { get { return File.Name; } }
        public string To { get; set; }
        public string Reason = "";
        public string Destination { get { return Path.Combine(Path.GetDirectoryName(File.Path),To); } }
        public bool Needed { get { return From != To; } }
        public string Status { get { return Reason.Length > 0 ? Reason : Needed ? "可以改名" : "未变化"; } }
        public string Tone { get { return Reason.Length > 0 ? "#AE3749" : Needed ? "#117762" : "#6A718D"; } }
        public Change Reverse()
        {
            return new Change {
                File = new NamedFile { Path=Destination, Stamp=After ?? File.Stamp, Example=File.Example }, To=From
            };
        }
    }

    internal static class Planning
    {
        public const int Limit = 300;
        static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        static readonly Regex Device = new Regex(@"^(?:CON|PRN|AUX|NUL|CLOCK\$|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³])$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int StrCmpLogicalW(string first,string second);
        static int Order(string a, string b)
        {
            int rank = StrCmpLogicalW(a,b);
            return rank == 0 ? StringComparer.Ordinal.Compare(a,b) : rank;
        }
        public static string Problem(string name)
        {
            if (String.IsNullOrWhiteSpace(name)) return "文件名为空";
            if (name.Length > 255) return "文件名过长";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Any(c => Char.IsControl(c) ||
                (c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069'))) return "含无效字符";
            if (name.EndsWith(".",StringComparison.Ordinal) || name.EndsWith(" ",StringComparison.Ordinal)) return "末尾有点或空格";
            if (Device.IsMatch(name.Split('.')[0].TrimEnd())) return "系统保留名";
            return "";
        }
        public static List<NamedFile> Read(IEnumerable<string> selected)
        {
            var paths = selected.Take(Limit+1).ToList();
            if (paths.Count == 0 || paths.Count > Limit) throw new ArgumentException("每次请选择 1 到 300 个文件。");
            string directory = null, input = null;
            var files = new List<NamedFile>();
            var seen = new HashSet<string>(IgnoreCase);
            foreach (var path in paths)
            {
                string full = LocalFiles.LocalPath(path);
                string dir = Path.GetDirectoryName(full);
                string name = Path.GetFileName(full);
                if (String.IsNullOrEmpty(dir) || Problem(name) != "") throw new ArgumentException("不支持此文件名，请重新选择。");
                if (directory == null) { input=dir; directory=LocalFiles.DirectoryPath(dir); }
                if (!String.Equals(input,dir,StringComparison.Ordinal)) throw new ArgumentException("请只选择同一个目录中的文件。");
                if (!seen.Add(name)) throw new ArgumentException("同一文件被选择了两次，或名称仅大小写不同。");
                string actual = Path.Combine(directory,name);
                if (actual.Length >= 260) throw new ArgumentException("路径过长，请选择较短路径下的文件。");
                var stamp = LocalFiles.Inspect(actual);
                if (!Allowed(stamp)) throw new IOException("不处理系统、只读、多硬链接或身份不明的文件。请排除 " + name);
                files.Add(new NamedFile { Path=actual, Stamp=stamp });
            }
            return files;
        }
        public static bool Allowed(Stamp stamp)
        {
            return stamp.Index != 0 && stamp.Links == 1 &&
                (stamp.Flags & (uint)(FileAttributes.ReadOnly | FileAttributes.System)) == 0;
        }
        public static string ValidateTarget(Change item, HashSet<string> movingSources = null)
        {
            string problem = Problem(item.To);
            if (problem != "") return problem;
            if (!item.Needed) return "";
            if (IgnoreCase.Equals(item.From,item.To)) return "仅大小写改变";
            if (item.Destination.Length >= 260) return "完整路径过长";
            string stem, originalExt, finalExt;
            Rules.Split(item.From,out stem,out originalExt);
            Rules.Split(item.To,out stem,out finalExt);
            if (originalExt != finalExt) return "扩展名改变";
            bool willVacate = movingSources != null && movingSources.Contains(item.To);
            if (!item.File.Example && !willVacate && (File.Exists(item.Destination) || Directory.Exists(item.Destination))) return "目标已存在";
            return "";
        }
        public static List<Change> Preview(IList<NamedFile> files, Rules rules)
        {
            if (rules.Number && (rules.Digits < 1 || rules.Digits > 6 || rules.Start < 0 || rules.Start > 999999))
                throw new ArgumentException("起始编号需为 0 到 999999，位数为 1 到 6。");
            var ordered = files.ToList();
            ordered.Sort((a,b) => rules.ByTime && a.Stamp.Modified != b.Stamp.Modified
                ? a.Stamp.Modified.CompareTo(b.Stamp.Modified) : Order(a.Name,b.Name));
            var plan = new List<Change>();
            foreach (var file in ordered)
            {
                var step = new Change { File=file, To=file.Name };
                try { step.To = rules.Format(file.Name,plan.Count); }
                catch (ArgumentException err) { step.Reason = err.Message; }
                plan.Add(step);
            }
            var movingSources = new HashSet<string>(plan.Where(s => s.Needed && s.Reason == "").Select(s => s.From), IgnoreCase);
            foreach (var step in plan)
                if (step.Reason == "") step.Reason = ValidateTarget(step, movingSources);
            foreach (var conflict in plan.GroupBy(step => step.To,IgnoreCase).Where(g => g.Count() > 1))
                foreach (var step in conflict)
                    if (step.Needed && step.Reason == "") step.Reason = "新名称重复";
            return plan;
        }
    }
}
