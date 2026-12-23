using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;

namespace Zero
{
    internal static class Ui
    {
        public static object Resource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new InvalidDataException("缺少界面资源 " + name);
                return XamlReader.Load(s);
            }
        }
        public static Brush Paint(string value)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            brush.Freeze();
            return brush;
        }
        public static string Bytes(long bytes)
        {
            if (bytes < 0) return "—";
            string[] units = {"B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"};
            double size = bytes;
            int unit = 0;
            while (size >= 1024 && unit < units.Length - 1) { size /= 1024; ++unit; }
            return size.ToString(unit == 0 ? "0" : size >= 100 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + " " + units[unit];
        }
        public static string Pct(double value)
        {
            return value < 0 || Double.IsNaN(value) ? "—" : value.ToString("0.0", CultureInfo.InvariantCulture) + "%";
        }
        public static void Column(DataGrid table, string title, string property, double width, string tip = null, string color = null)
        {
            var style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            style.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(tip ?? property)));
            if (color != null)
            {
                var tone = new MultiBinding { Converter = new ToneConverter(), Mode = BindingMode.OneWay };
                tone.Bindings.Add(new Binding(color));
                tone.Bindings.Add(new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor,typeof(DataGrid),1) });
                style.Setters.Add(new Setter(TextBlock.ForegroundProperty, tone));
            }
            table.Columns.Add(new DataGridTextColumn {
                Header = title, Binding = new Binding(property), ElementStyle = style,
                Width = new DataGridLength(Math.Abs(width), width < 0 ? DataGridLengthUnitType.Star : DataGridLengthUnitType.Pixel)
            });
        }
        public static void SelectTab(Button active, params Button[] choices)
        {
            foreach (var b in choices) b.Tag = b == active ? "selected" : null;
        }
        public static void ShowInfo(FrameworkElement owner, string title, string text)
        {
            MessageBox.Show(Window.GetWindow(owner), text, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        public static bool Confirm(FrameworkElement owner, string title, string text)
        {
            return MessageBox.Show(Window.GetWindow(owner), text, title, MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }
        public static void OpenExplorer(FrameworkElement owner, string path)
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path))
                    throw new IOException("路径已变化。请刷新后再试。");
                if (path.Contains("\"")) throw new IOException("路径格式不可用。");
                string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                Process.Start(new ProcessStartInfo(exe, "/select,\"" + path + "\"") { UseShellExecute = false });
            }
            catch (Exception err) { ShowInfo(owner, "无法定位", err.Message); }
        }
        public static bool FileError(Exception err)
        {
            return err is IOException || err is UnauthorizedAccessException || err is System.Security.SecurityException ||
                   err is ArgumentException || err is NotSupportedException || err is Win32Exception;
        }
        public static string Line(string message)
        {
            return (message ?? "").Replace('\r',' ').Replace('\n',' ');
        }
    }

    internal abstract class ToolPage : IDisposable
    {
        public readonly Grid View;
        public readonly string ToolKey, Title, Description, Icon;
        internal Desk Owner;
        public virtual bool Writing { get { return false; } }
        public virtual string ExitNotice { get { return ""; } }
        public abstract string Help { get; }
        protected ToolPage(string key, string title, string description, string icon)
        {
            ToolKey = key; Title = title; Description = description; Icon = icon;
            View = (Grid)Ui.Resource(key);
        }
        internal T Get<T>(string key) where T: FrameworkElement
        {
            var item = View.FindName(key) as T;
            if (item == null) throw new InvalidOperationException(ToolKey + ": 找不到 " + key);
            return item;
        }
        protected Button Btn(string id) { return Get<Button>(id); }
        protected TextBlock Text(string id) { return Get<TextBlock>(id); }
        protected TextBox Field(string id) { return Get<TextBox>(id); }
        protected void SetText(string id, string value)
        {
            var text = Text(id);
            text.Text = value; text.ToolTip = value;
        }
        protected void Note(string id, string value, bool alert)
        {
            var text = Text(id);
            text.Text = value;
            text.ToolTip = value;
            text.SetResourceReference(TextBlock.ForegroundProperty, alert ? "Danger" : "Quiet");
        }
        public virtual void ThemeChanged() {}
        public virtual void SetActive(bool active) {}
        public virtual void Dispose() {}
    }
}
