using System;
using System.Linq;

namespace Zero
{
    internal sealed class EfficiencyTool
    {
        static readonly string[] GroupNames={"全部","屏幕","文件","文字","收藏","桌面","日用","传送"};
        internal static readonly string[] GroupKeys={"AllTools","ScreenTools","FileTools","WordTools","FavoriteTools","DesktopTools","DailyTools","ParcelTools"};
        internal readonly string Id,Name,Hint,Icon,Keywords,Group,GroupKey;
        internal readonly int Category;
        internal EfficiencyTool(int category,string id,string name,string hint,string aliases,string icon)
        {
            Id=id; Name=name; Hint=hint; Icon=icon; Category=category;
            Group=GroupNames[category];
            GroupKey=GroupKeys[category];
            Keywords=Group+"工具 "+id+" "+hint+" "+aliases;
        }
        internal bool Matches(string[] terms)
        {
            string search=Name+" "+Keywords;
            return terms.All(w=>search.IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0);
        }
        internal int Rank(string[] terms)
        {
            if(terms.Length!=1)return 0;
            if(Name.StartsWith(terms[0],StringComparison.OrdinalIgnoreCase))return 2;
            return Keywords.Split(' ').Contains(terms[0],StringComparer.OrdinalIgnoreCase)?1:0;
        }
    }

    internal sealed partial class EfficiencyPage
    {
        // Keep the catalog rows, workspace tabs and command palette on a single vocabulary.
        internal static readonly EfficiencyTool[] Tools={
            new EfficiencyTool(5,"launch","快速启动","查找工具、应用和网页","启动器 快捷启动 应用启动 快捷方式 开始菜单 热键 launcher search",
                "M4,10 A7,7 0 1 1 18,10 A7,7 0 1 1 4,10 M16,15 L21,20 M8,10 H14 M11,7 L14,10 11,13"),
            new EfficiencyTool(5,"work","一键工作模式","按组打开常用项目","工作区 场景 一键启动 工作组 批量启动 工作模式 workspace routine",
                "M2,6 H20 V19 H2 Z M8,6 V3 H14 V6 M2,11 H7 M15,11 H20 M10,9 L14,12 10,15 Z"),
            new EfficiencyTool(5,"windows","窗口管理","分屏、置顶或调节透明度","窗口 分屏 排列 透明度 左半屏 右半屏 window snap opacity",
                "M2,4 H20 V18 H2 Z M11,4 V18 M5,8 H8 M14,8 H17"),
            new EfficiencyTool(5,"game","游戏助手","手动备份存档，查看系统负载","游戏 游戏存档 存档备份 备份存档 性能监测 性能浮窗 game save backup",
                "M7,5 H15 Q19,5 20,12 Q22,21 17,17 L14,14 H8 L5,17 Q0,21 2,12 Q3,5 7,5 Z M5,10 H9 M7,8 V12 M14,11 H14.3 M16,9 H16.3"),
            new EfficiencyTool(5,"orb","龙娘悬浮球","把常用操作放在桌面上","悬浮球 龙娘 悬浮窗 小零 头像 浮动工具栏 orb floating",
                "M4,8 L3,2 9,5 Q11,4 13,5 L19,2 18,8 A9,8 0 1 1 4,8 Z M8,10 V12 M14,10 V12 M10,15 Q11,16 12,15"),
            new EfficiencyTool(6,"notes","桌面便签","记录待办，设置定时提醒","便签 便利贴 记事 提醒事项 笔记 倒计时 提醒 闹钟 待办事项 清单 sticky todo reminder timer",
                "M3,3 H19 V14 L13,20 H3 Z M13,20 V14 H19 M7,8 H15 M7,12 H10"),
            new EfficiencyTool(6,"clip","剪贴板历史","按需记录文字、图片和文件路径","剪切板 剪贴板 剪贴板管理 复制历史 粘贴 clipboard history",
                "M7,5 H4 V20 H18 V5 H15 M8,3 H14 V7 H8 Z M8,11 H14 M8,15 H12"),
            new EfficiencyTool(6,"qr","二维码","生成或识别图片中的二维码","扫码 扫一扫 二维码生成 识别二维码 qrcode QR code",
                "M2,2 H9 V9 H2 Z M13,2 H20 V9 H13 Z M2,13 H9 V20 H2 Z M13,13 H16 V16 H20 V20 M13,17 V20 H16 M20,13 V13.2"),
            new EfficiencyTool(1,"capture","选区截图","框选区域，复制或保存 PNG","截屏 截图 屏幕截图 区域截图 snip screenshot screen capture",
                "M2,8 V3 H8 M14,3 H20 V8 M20,14 V19 H14 M8,19 H2 V14 M6,7 H16 V15 H6 Z"),
            new EfficiencyTool(1,"studio","截图增强","拼长图、画箭头、打马赛克","长截图 长截屏 滚动截屏 滚动截图 截长图 拼图 拼接 图片标注 马赛克 编辑截图 stitch mosaic",
                "M10,3 H3 V19 H19 V12 M12,10 L20,2 M13,2 H20 V9 M6,12 H10 V16 H6 Z M14,15 H16"),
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
            new EfficiencyTool(2,"pdf","PDF 工具","合并、拆分、提取或图片转 PDF","PDF合并 合并PDF 拆分PDF 提取页面 图片转PDF 文档 merge split",
                "M4,2 H13 L18,7 V20 H4 Z M13,2 V7 H18 M8,11 H14 M8,15 H12"),
            new EfficiencyTool(7,"parcel","文件中转站","收集文件，复制、移动或打包","文件暂存 中转站 拖放 压缩 打包 zip shelf",
                "M2,12 L5,5 H8 M14,5 H17 L20,12 V19 H2 V12 H7 L9,15 H13 L15,12 H20 M11,2 V11 M8,8 L11,11 14,8"),
            new EfficiencyTool(7,"organize","下载整理","按文件类型预览分类，支持撤销","下载文件夹 自动分类 文件整理 文件归类 downloads sort files",
                "M2,6 V4 H9 L11,6 H20 V18 H2 V6 M6,10 H16 M6,14 H13"),
            new EfficiencyTool(7,"transfer","局域网互传","与同一网络的手机收发文件","局域网 互传 文件传输 手机传文件 无线传输 文件分享 Wi-Fi wifi LAN share",
                "M2,5 H10 V17 H2 Z M14,3 H20 V19 H14 Z M5,9 H17 M14,6 L17,9 14,12 M6,15 H6.2 M17,16 H17.2"),
            new EfficiencyTool(3,"sort","去重排序","删除重复行，按需排序","行去重 重复行 升序 降序 排序 整理 去重复 unique dedup sort lines",
                "M5,3 V18 M2,15 L5,18 8,15 M10,5 H20 M10,10 H17 M10,15 H14"),
            new EfficiencyTool(3,"space","清理空白","修剪空格、制表符和空行","空白清理 删除空行 清理空格 去空格 trim clean whitespace spaces",
                "M2,14 V18 H20 V14 M8,4 H14 M11,4 V12 M8,12 H14"),
            new EfficiencyTool(3,"links","提取链接","收集文中的网页地址","提取网址 链接提取 URL HTTP HTTPS link extract",
                "M9,6 L11,4 A5,5 0 0 1 18,11 L15,14 A5,5 0 0 1 8,14 M13,16 L11,18 A5,5 0 0 1 4,11 L7,8 A5,5 0 0 1 14,8"),
            new EfficiencyTool(3,"stats","字数统计","统计汉字、单词与字符数","计数 字符统计 汉字数 字节 行数 word count length",
                "M3,19 V11 H6 V19 Z M10,19 V4 H13 V19 Z M17,19 V8 H20 V19 Z"),
            new EfficiencyTool(4,"sites","官网收藏","查找国内外官网，管理个人收藏","网站 网址 网址管理 网站收藏 收藏夹 书签 浏览器书签 管理书签 导入书签 导出书签 查重 网页 我的收藏 常用网站 官方网站 网站导航 常用网址 国外网站 国内网站 海外网站 bookmarks favorites website",
                "M5,20 V4 Q5,2 7,2 H15 Q17,2 17,4 V20 L11,16 Z M8,7 H14"),
            new EfficiencyTool(4,"maps","地图与路线","收藏地点，查询出行路线","地理位置 地点收藏 路线查询 路径规划 导航 出行 地图 高德地图 百度地图 地址 起点 终点 公交 步行 驾车 amap baidu map places route",
                "M11,20 Q3,12 3,9 A8,8 0 1 1 19,9 Q19,12 11,20 Z M14,9 A3,3 0 1 1 8,9 A3,3 0 1 1 14,9")
        };
    }
}
