using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Zero
{
    // Workspaces are created on first use. Favorites load only their own local files.
    internal abstract class EfficiencyPane : IDisposable
    {
        internal readonly Grid View;
        protected readonly Desk Owner;
        protected EfficiencyPane(Desk owner,string resource)
        {
            Owner=owner;
            View=(Grid)Ui.Resource(resource);
        }
        protected T Part<T>(string name) where T:FrameworkElement
        {
            var item=View.FindName(name) as T;
            if(item==null)throw new InvalidOperationException("找不到控件 "+name);
            return item;
        }
        protected TextBox Field(string name){return Part<TextBox>(name);}
        protected TextBlock Text(string name){return Part<TextBlock>(name);}
        protected Button Btn(string name){return Part<Button>(name);}
        protected bool IsOn(string name){return Part<CheckBox>(name).IsChecked==true;}
        protected void Click(string name,Action action){Btn(name).Click+=delegate { action(); };}
        protected void Show(string name,bool show){Part<FrameworkElement>(name).Visibility=show?Visibility.Visible:Visibility.Collapsed;}
        protected void Status(string message,bool alert=false)
        {
            var label=Text("Status");
            label.Text=message;
            label.ToolTip=message;
            label.SetResourceReference(TextBlock.ForegroundProperty,alert?"Danger":"Quiet");
        }
        protected void Copy(string value)
        {
            if(String.IsNullOrEmpty(value))return;
            try { Clipboard.SetText(value); Status("已复制到剪贴板。"); }
            catch(ExternalException){Status("剪贴板正忙，请稍后再试。",true);}
        }
        internal virtual bool Busy { get { return false; } }
        internal virtual void Enter(string id) {}
        internal virtual void Leave() {}
        public virtual void Dispose() { Leave(); }
    }
}
