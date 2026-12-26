using System;
using System.Linq;

namespace Zero
{
    internal sealed class EfficiencyTool
    {
        internal readonly string Id,Name,Hint,Icon,Keywords,Group,GroupKey;
        internal readonly int Category;
        internal EfficiencyTool(int category,string id,string name,string hint,string aliases,string icon)
        {
            Id=id; Name=name; Hint=hint; Icon=icon; Category=category;
            Group=category==1 ? "屏幕" : category==2 ? "文件" : "文字";
            GroupKey=category==1 ? "ScreenTools" : category==2 ? "FileTools" : "WordTools";
            Keywords=Group+"工具 "+id+" "+hint+" "+aliases;
        }
        internal bool Matches(string[] terms)
        {
            string search=Name+" "+Keywords;
            return terms.All(w=>search.IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0);
        }
    }

    internal sealed partial class EfficiencyPage
    {
        // Keep the catalog rows, workspace tabs and command palette on a single vocabulary.
        internal static readonly EfficiencyTool[] Tools={
            new EfficiencyTool(1,"capture","选区截图","框选区域，复制或保存 PNG","截屏 截图 区域截图 snip screenshot screen capture",
                "M2,8 V3 H8 M14,3 H20 V8 M20,14 V19 H14 M8,19 H2 V14 M6,7 H16 V15 H6 Z"),
            new EfficiencyTool(1,"pin","贴图置顶","把图片悬浮在其他窗口上","钉图 置顶截图 钉住 浮窗 图片剪贴板 pin image always on top",
                "M4,4 H10 M18,12 V19 H2 V4 H4 M13,3 L20,10 M14,4 L10,8 7,9 14,16 15,13 19,9 M10,13 L6,17"),
            new EfficiencyTool(1,"color","屏幕取色","查看像素的 HEX 和 RGB","取色器 拾色 吸管 颜色 色值 colour picker eyedropper",
                "M5,14 L14,5 17,8 8,17 3,19 Z M11,4 L18,11 M14,5 L17,2 Q21,0 21,5 L17,8 M3,20 H11"),
            new EfficiencyTool(1,"ocr","英文 OCR 提字","从选区离线提取英文","英文提字 英文ocr 文字识别 截图识字 提取文字 english text extractor",
                "M2,7 V3 H7 M15,3 H20 V7 M20,15 V19 H15 M7,19 H2 V15 M7,9 V7 H15 V9 M11,7 V15 M9,15 H13"),
            new EfficiencyTool(2,"folders","双目录对比","按相对路径比对两边的文件","文件夹对比 目录比较 文件比较 folder compare directory",
                "M1,8 V4 H7 L9,6 H20 V9 M20,15 V19 H1 V13 M4,10 H16 L13,7 M17,14 H5 L8,17"),
            new EfficiencyTool(2,"hash","文件校验","计算并核对 SHA-256 等摘要","校验和 哈希 散列 文件验证 SHA256 SHA512 SHA1 SHA-1 SHA-512 MD5 checksum digest",
                "M11,2 L19,5 V11 Q19,17 11,21 Q3,17 3,11 V5 Z M7,11 L10,14 15,8"),
            new EfficiencyTool(2,"diff","文本差异对照","并排查看新增、删除和修改的行","文本对比 文本比较 差异比对 文本差异 文件差异 text compare winmerge",
                "M9,3 H3 V19 H9 M13,3 H19 V19 H13 M6,8 H10 M13,13 H17 M15,11 V15 M11,3 V19"),
            new EfficiencyTool(3,"sort","去重排序","删除重复行，按需排序","行去重 重复行 升序 降序 排序 整理 去重复 unique dedup sort lines",
                "M5,3 V18 M2,15 L5,18 8,15 M10,5 H20 M10,10 H17 M10,15 H14"),
            new EfficiencyTool(3,"space","清理空白","修剪空格、制表符和空行","空白清理 删除空行 清理空格 去空格 trim clean whitespace spaces",
                "M2,14 V18 H20 V14 M8,4 H14 M11,4 V12 M8,12 H14"),
            new EfficiencyTool(3,"links","提取链接","收集文中的网页地址","提取网址 链接提取 URL HTTP HTTPS 网址 link extract",
                "M9,6 L11,4 A5,5 0 0 1 18,11 L15,14 A5,5 0 0 1 8,14 M13,16 L11,18 A5,5 0 0 1 4,11 L7,8 A5,5 0 0 1 14,8"),
            new EfficiencyTool(3,"stats","字数统计","统计汉字、单词与字符数","计数 字符统计 汉字数 字节 行数 word count length",
                "M3,19 V11 H6 V19 Z M10,19 V4 H13 V19 Z M17,19 V8 H20 V19 Z")
        };
    }
}
