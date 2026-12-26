using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Markup;

namespace ZeroLens
{
    internal sealed class TermEditor
    {
        internal Window View {get;private set;}
        readonly Glossary data;
        readonly string current;
        readonly List<string> scopes=new List<string>();
        readonly TextBox en,zh,search;
        readonly ListBox rows;
        readonly ComboBox scope;
        readonly CheckBox keep;
        readonly TextBlock info;
        bool updating;
        string filled="";
        internal bool Changed {get;private set;}
        T Item<T>(string key) where T:class{return (T)View.FindName(key);}
        Button B(string key){return Item<Button>(key);}
        internal TermEditor(Window host,Glossary glossary,string app,Mark suggestion){
            data=glossary;current=app??"";
            using(var stream=Asset.Open("TermEditor"))View=(Window)XamlReader.Load(stream);
            if(host.IsVisible)View.Owner=host;
            View.Icon=host.Icon;
            // The editor inherits the suite theme from Application.Resources.
            WindowChrome.SetWindowChrome(View,new WindowChrome{GlassFrameThickness=new Thickness(0),CaptionHeight=0,ResizeBorderThickness=new Thickness(0),UseAeroCaptionButtons=false});
            View.SourceInitialized+=(s,e)=>Win.Round(new WindowInteropHelper(View).Handle);
            var area=SystemParameters.WorkArea;
            if(area.Width<View.Width||area.Height<View.Height){
                var child=Item<Grid>("EditorContent");child.Width=View.Width;child.Height=View.Height;
                View.Content=null;View.Content=new Viewbox{Stretch=Stretch.Uniform,Child=child};
                View.Width=Math.Min(View.Width,area.Width);View.Height=Math.Min(View.Height,area.Height);
            }
            Item<Grid>("DragBar").MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed)View.DragMove();};
            en=Item<TextBox>("English");zh=Item<TextBox>("Chinese");search=Item<TextBox>("SearchTerm");
            rows=Item<ListBox>("Entries");keep=Item<CheckBox>("Keep");scope=Item<ComboBox>("Scope");info=Item<TextBlock>("Message");
            data.Reload();
            AddScope("");if(current!="")AddScope(current);
            foreach(var group in data.Entries.Select(x=>x.Scope).Distinct(StringComparer.OrdinalIgnoreCase))AddScope(group);
            B("Dismiss").Click+=(s,e)=>Cancel();B("CancelTerm").Click+=(s,e)=>Cancel();
            B("NewTerm").Click+=(s,e)=>{rows.SelectedIndex=-1;Fill("","","");en.Focus();};
            B("ApplyTerm").Click+=(s,e)=>Save(false);
            B("RemoveTerm").Click+=(s,e)=>Save(true);
            View.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape && !scope.IsDropDownOpen){e.Handled=true;Cancel();}
                else if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;Save(false);}
            };
            search.TextChanged+=(s,e)=>Filter();
            rows.SelectionChanged+=(s,e)=>{
                var item=rows.SelectedItem as Term;
                if(item!=null)Fill(item.English,item.Chinese,item.Scope);
            };
            keep.Checked+=(s,e)=>{zh.IsEnabled=false;};
            keep.Unchecked+=(s,e)=>{zh.IsEnabled=true;};
            en.TextChanged+=(s,e)=>{if(!updating)Describe();};
            scope.SelectionChanged+=(s,e)=>{
                if(updating)return;
                string value=data.Exact(en.Text.Trim(),Scope);
                if(value!=null){zh.Text=value;keep.IsChecked=value==en.Text.Trim();}
                Describe();
            };
            Filter();
            if(suggestion!=null){
                var word=suggestion.From.Text;
                var local=data.Exact(word,current);
                var global=data.Exact(word,"");
                var areaName=local==null && global!=null?"":current;
                Fill(word,local??global??suggestion.To??"",areaName);
            }else Fill("","","");
            View.ContentRendered+=(s,e)=>{if(en.Text.Length==0)en.Focus();else if(zh.IsEnabled){zh.Focus();zh.SelectAll();}};
        }
        string Scope{get{return scope.SelectedIndex<0?"":scopes[scope.SelectedIndex];}}
        void AddScope(string name){
            if(scopes.Contains(name,StringComparer.OrdinalIgnoreCase))return;
            scopes.Add(name);scope.Items.Add(name.Length==0?"所有程序":"仅 "+name+".exe（同名进程）");
        }
        void Filter(){
            var query=search.Text.Trim();
            Item<TextBlock>("SearchHint").Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
            var list=data.Entries.Where(t=>t.ToString().IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)
                .OrderBy(t=>t.English,StringComparer.OrdinalIgnoreCase).ThenBy(t=>t.Scope).ToList();
            rows.ItemsSource=list;
            Item<TextBlock>("TermCount").Text="我的术语  "+data.Count;
            Item<StackPanel>("NoEntries").Visibility=list.Count==0?Visibility.Visible:Visibility.Collapsed;
            Item<TextBlock>("NoTermText").Text=data.Count==0?"还没有保存的术语":"没有匹配的术语";
        }
        void Fill(string eng,string translated,string area){
            updating=true;
            filled=eng;en.Text=eng;zh.Text=translated;keep.IsChecked=eng.Length!=0 && translated==eng;
            scope.SelectedIndex=scopes.FindIndex(x=>string.Equals(x,area,StringComparison.OrdinalIgnoreCase));
            updating=false;Describe();
        }
        void Describe(){
            B("RemoveTerm").IsEnabled=data.Exact(en.Text.Trim(),Scope)!=null;
            info.SetResourceReference(TextBlock.ForegroundProperty,"Quiet");
            info.Text="只把手动保存的词条写入本机 glossary.tsv。移除后恢复原有译法。";
            if(data.Problem.Length>0)Warn(data.Problem);
        }
        void Warn(string text){info.SetResourceReference(TextBlock.ForegroundProperty,"Danger");info.Text=text;}
        void Save(bool remove){
            string src=en.Text.Trim();
            if(remove){
                if(data.Exact(src,Scope)==null){Warn("请选择要移除的规则。");return;}
            }else{
                string clean=Words.Clean(src);
                if(clean==null){Warn("请填写单行英文界面文字。路径、网址和含中文的原文无法匹配。");en.Focus();return;}
                // A label from a captured menu already has its mnemonic removed.
                if(src!=filled && data.Exact(src,Scope)==null)src=clean;
            }
            var dest=keep.IsChecked==true?src:zh.Text.Trim();
            if(!remove && dest.Length==0){Warn("请填写译文，或开启「保留原文」。");zh.Focus();return;}
            try{
                data.Save(src,remove?null:dest,Scope);
                Changed=true;
                if(View.IsVisible)View.Close();
            }catch(ArgumentException e){Warn(e.Message);}
            catch(InvalidDataException e){Warn(e.Message);}
            catch(InvalidOperationException e){Warn(e.Message);}
            catch(UnauthorizedAccessException){Warn("没有写入该文件夹的权限。未保存。");}
            catch(IOException){Warn("术语表正被占用或无法写入。请稍后重试。");}
        }
        void Cancel(){if(View.IsVisible)View.Close();}
    }
}
