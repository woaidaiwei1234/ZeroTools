using System;
using System.Text.RegularExpressions;

namespace Zero
{
    // See docs/REFERENCES.md. Build links locally. Only a button handler
    // hands one to the operating system, never a change of mode or selection.
    internal static class MapLinks
    {
        const string Baidu="https://api.map.baidu.com/";
        const string BaiduOptions="&region=%E5%85%A8%E5%9B%BD&output=html&coord_type=";
        const string BaiduSource="&src=webapp.ZeroTools.desktop";
        const string AmapOptions="&src=ZeroTools&callnative=0";
        internal const string Picker="https://www.amap.com/ssr/coordinate-picker";

        static string BaiduText(string text)
        {
            // The gateway embeds a second query in the PC page's "s" value.
            // Preserve its delimiters across that extra decode, but keep UTF-8
            // characters and spaces at the normal encoding depth.
            return Uri.EscapeDataString(Regex.Replace(text,@"[&+#?%/|$=;]",m=>Uri.EscapeDataString(m.Value)));
        }

        internal static string Search(bool amap,string address)
        {
            string value=Favorite.Field(address,200,"地点或详细地址",true);
            if(NumericPair(value))
            {
                string point=Favorite.CoordinatePair(value),title=Uri.EscapeDataString("选定位置");
                if(amap)return "https://uri.amap.com/marker?position="+point+"&name="+title+AmapOptions;
                return Baidu+"marker?location="+LatitudeFirst(point)+"&title="+title+
                    "&content=ZeroTools&output=html&coord_type=gcj02"+BaiduSource;
            }
            if(!amap)return Baidu+"place/search?query="+BaiduText(value)+BaiduOptions+"bd09ll"+BaiduSource;
            string keyword=Uri.EscapeDataString(value);
            // The Amap URI gateway decodes reserved characters into its redirect.
            // Use the first-party web destination directly for these keywords.
            if(value.IndexOfAny(":/?#[]@!$&'()*+,;=%".ToCharArray())>=0)
                return "https://www.amap.com/search?query="+keyword+AmapOptions;
            return "https://uri.amap.com/search?keyword="+keyword+"&view=map"+AmapOptions;
        }
        static bool NumericPair(string value)
        {
            return Regex.IsMatch(value,@"^\s*[+-]?[0-9.]+\s*[,，]\s*[+-]?[0-9.]+\s*$");
        }
        internal static bool ValidStop(bool amap,string value)
        {
            if(String.IsNullOrWhiteSpace(value))return false;
            string pair;
            return (!amap && !NumericPair(value)) || Favorite.TryCoordinates(value,out pair);
        }
        static string BaiduStop(string value,ref bool coordinates)
        {
            if(!NumericPair(value))return BaiduText(value);
            coordinates=true;
            return LatitudeFirst(Favorite.CoordinatePair(value));
        }
        static string LatitudeFirst(string coordinates)
        {
            // A single, longitude-first input format in the UI. Baidu takes latitude first.
            string[] pair=coordinates.Split(',');
            return pair[1]+","+pair[0];
        }
        internal static string Route(bool amap,string mode,string from,string to)
        {
            string start=Favorite.Field(from,200,"起点",true);
            string end=Favorite.Field(to,200,"终点",true);
            if(mode!="driving" && mode!="transit" && mode!="walking")
                throw new ArgumentException("请选择驾车、公交或步行。");
            if(!amap)
            {
                bool coordinates=false;
                string origin=BaiduStop(start,ref coordinates),destination=BaiduStop(end,ref coordinates);
                return Baidu+"direction?origin="+origin+"&destination="+destination+"&mode="+mode+
                    BaiduOptions+(coordinates?"gcj02":"bd09ll")+BaiduSource;
            }
            string travel=mode=="driving"?"car":mode=="transit"?"bus":"walk";
            return "https://uri.amap.com/navigation?from="+Favorite.CoordinatePair(start)+
                "&to="+Favorite.CoordinatePair(end)+"&mode="+travel+AmapOptions;
        }
    }
}
