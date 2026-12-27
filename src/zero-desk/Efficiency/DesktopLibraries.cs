using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Zero
{
    // Keep the suite portable. No files are extracted or probed by this resolver.
    internal static class DesktopLibraries
    {
        static readonly Dictionary<string,Assembly> Cache=new Dictionary<string,Assembly>(StringComparer.OrdinalIgnoreCase);
        static readonly Assembly Suite=typeof(DesktopLibraries).Assembly;

        internal static void Attach()
        {
            AppDomain.CurrentDomain.AssemblyResolve+=Resolve;
        }
        static Assembly Resolve(object sender,ResolveEventArgs args)
        {
            string key=new AssemblyName(args.Name).Name;
            string resource=Suite.GetManifestResourceNames().FirstOrDefault(name=>
                String.Equals(name,"DeskKit."+key+".dll",StringComparison.OrdinalIgnoreCase));
            if(resource==null)return null;
            lock(Cache)
            {
                Assembly result;
                if(!Cache.TryGetValue(key,out result))
                {
                    using(var reader=new BinaryReader(Suite.GetManifestResourceStream(resource)))
                        result=Assembly.Load(reader.ReadBytes(checked((int)reader.BaseStream.Length)));
                    Cache.Add(key,result);
                }
                return result;
            }
        }
    }
}
