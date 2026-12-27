using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Zero
{
    // Public entries are part of the suite. Never consult a local override, history or the network.
    internal static class OfficialSites
    {
        internal static readonly Favorite[] All=ReadDirectory();

        static Favorite[] ReadDirectory()
        {
            var entries=new List<Favorite>();
            using(var stream=typeof(OfficialSites).Assembly.GetManifestResourceStream("OfficialSites"))
            using(var reader=new StreamReader(stream,new UTF8Encoding(false,true)))
            {
                if(reader.ReadLine()!="Region\tCategory\tName\tUrl\tAliases")
                    throw new InvalidDataException("内置官网目录格式无效。");
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    var fields=line.Split('\t');
                    if(fields.Length!=5 || (fields[0]!="国内" && fields[0]!="国外") ||
                        !fields[3].StartsWith("https://",StringComparison.Ordinal))
                        throw new InvalidDataException("内置官网目录第 "+(entries.Count+2)+" 行无效。");
                    entries.Add(Favorite.Official(fields[2],fields[3],fields[1],fields[0],fields[4]));
                }
            }
            return entries.ToArray();
        }
    }
}
