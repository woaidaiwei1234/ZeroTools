using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Zero
{
    internal sealed partial class LaunchPane
    {
        LaunchGroups library;
        List<LaunchTarget> draft;
        LaunchGroup original;
        ComboBox Groups {get {return Part<ComboBox>("Groups");}}
        ListBox Members {get {return Part<ListBox>("Members");}}
        LaunchGroup Selected {get {return Groups.SelectedItem as LaunchGroup;}}
        const string WorkHint="只打开列表中的项目。退出工具箱不会关闭已启动的程序。";

        void WireWork()
        {
            Groups.SelectionChanged+=delegate {
                if(draft==null){RefreshMembers();Status(WorkHint);}
            };
            Members.SelectionChanged+=delegate {Btn("Remove").IsEnabled=Members.SelectedIndex>=0;};
            Field("Address").TextChanged+=delegate {Show("Hint",Field("Address").Text.Length==0);};
            Field("Address").PreviewKeyDown+=(sender,e)=>{
                if(e.Key==Key.Enter){e.Handled=true;Try(AddWeb);}
            };
            Click("New",()=>EditGroup(null));
            Click("Edit",()=>EditGroup(Selected));
            Click("Cancel",delegate {
                draft=null;original=null;
                LoadWork();
            });
            Click("AddUrl",()=>Try(AddWeb));
            Click("Save",()=>Try(SaveGroup));
            Click("Delete",()=>Try(RemoveGroup));
            Click("Remove",delegate {
                if(draft==null || Members.SelectedIndex<0)return;
                int i=Members.SelectedIndex;
                draft.RemoveAt(i);RefreshMembers();
                Members.SelectedIndex=Math.Min(i,draft.Count-1);
                Status("已从列表移除。保存后生效，原文件不受影响。");
            });
            Click("Run",RunGroup);
        }
        void LoadWork()
        {
            string last=Selected==null?null:Selected.Name;
            library=null;
            Groups.ItemsSource=null;
            RefreshMembers();
            Try(delegate {
                var data=workFile.Load();
                data.Validate();
                library=data;
                SelectGroup(data.Groups.FirstOrDefault(g=>g.Name==last));
                Status(WorkHint);
            });
        }
        void SelectGroup(LaunchGroup selection)
        {
            draft=null;original=null;
            Groups.ItemsSource=library.Groups;
            Groups.SelectedItem=selection??library.Groups.FirstOrDefault();
            RefreshMembers();
        }
        void EditGroup(LaunchGroup group)
        {
            original=group;
            draft=group==null?new List<LaunchTarget>():new List<LaunchTarget>(group.Items);
            Field("GroupName").Text=group==null?"":group.Name;
            Field("Address").Clear();
            RefreshMembers();
            Status("最多添加 "+LaunchGroup.Limit+" 项。请只选择可信的文件和网址。");
            Field("GroupName").Focus();
            Field("GroupName").SelectAll();
        }
        void AddWeb()
        {
            AddMembers(new[]{LaunchTarget.Web(Field("Address").Text)});
            Field("Address").Clear();
            Field("Address").Focus();
        }
        void AddMembers(IEnumerable<LaunchTarget> items)
        {
            if(draft==null)return;
            var next=new List<LaunchTarget>(draft);
            foreach(var item in items)
                if(!next.Any(existing=>existing.Same(item)))next.Add(item);
            if(next.Count>LaunchGroup.Limit)throw new ArgumentException("每组最多保存 "+LaunchGroup.Limit+" 项。");
            int added=next.Count-draft.Count;
            if(added==0)throw new ArgumentException("此项目已在当前工作组中。");
            draft=next;
            RefreshMembers();
            Members.SelectedIndex=next.Count-1;
            Members.ScrollIntoView(Members.SelectedItem);
            Status("已添加 "+added+" 项，保存工作组后生效。");
        }
        void SaveGroup()
        {
            if(draft==null)return;
            string name=Favorite.Field(Field("GroupName").Text,50,"工作组名称",true);
            if(library.Groups.Any(g=>g!=original && String.Equals(g.Name,name,StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("这个工作组名称已经存在。");
            if(!String.IsNullOrWhiteSpace(Field("Address").Text))
                throw new ArgumentException("输入的网址还未加入列表。请先点击「添加网址」或清空输入框。");
            if(draft.Count==0)throw new ArgumentException("请至少添加一个项目。");
            var group=new LaunchGroup {Name=name,Items=draft};
            var next=new LaunchGroups {Groups=new List<LaunchGroup>(library.Groups)};
            if(original==null)next.Groups.Add(group);
            else next.Groups[next.Groups.IndexOf(original)]=group;
            next.Validate();
            workFile.Save(next);
            library=next;
            SelectGroup(group);
            Status("已保存「"+group.Name+"」。"+WorkHint);
        }
        void RemoveGroup()
        {
            var group=Selected;
            if(group==null || !Ui.Confirm(View,"删除工作组","删除「"+group.Name+"」？只移除工作组记录，原文件不受影响。"))return;
            var next=new LaunchGroups {Groups=library.Groups.Where(x=>x!=group).ToList()};
            workFile.Save(next);
            library=next;
            SelectGroup(null);
            Status("已删除工作组。");
        }
        void RunGroup()
        {
            var group=Selected;
            if(group==null || draft!=null)return;
            Btn("Run").IsEnabled=false;
            try
            {
                var messages=group.Run(context,openFile);
                RefreshMembers(messages);
                int failed=messages.Count(m=>m.Length!=0);
                Status("已请求打开 "+(messages.Count-failed)+" 项"+(failed==0?"。":"，"+failed+" 项失败。悬停查看原因。"),failed>0);
            }
            finally {Btn("Run").IsEnabled=true;}
        }
        void RefreshMembers(List<string> messages=null)
        {
            var editing=draft!=null;
            var group=Selected;
            Show("Browse",!editing);Show("Run",!editing);
            Show("Editor",editing);Show("WebEditor",editing);Show("EditActions",editing);
            Btn("New").IsEnabled=library!=null;
            Groups.IsEnabled=Btn("Run").IsEnabled=Btn("Edit").IsEnabled=Btn("Delete").IsEnabled=group!=null && !editing;
            Btn("Remove").IsEnabled=false;
            var items=draft??(group==null?new List<LaunchTarget>():group.Items);
            var rows=new List<LaunchRow>();
            for(int i=0;i<items.Count;i++)
            {
                var item=items[i];
                var row=LaunchRow.Entry(item,item.Kind=="site"?"网址":item.Kind=="folder"?"文件夹":"本机文件");
                if(messages!=null)
                {
                    row.Message=messages[i];
                    row.Source=row.Failed?"打开失败":"已请求";
                }
                rows.Add(row);
            }
            Members.ItemsSource=rows;
            Show("Empty",rows.Count==0);
            Text("EmptyTitle").Text=editing?"为工作组添加项目":"还没有工作组";
            Text("EmptyHint").Text=editing?"选择上方的本机文件、文件夹，或输入网址。":"把常用程序、文件夹和网址放在一组，一次打开。";
            Text("Count").Text=editing?rows.Count+" / "+LaunchGroup.Limit+" 项":"共 "+rows.Count+" 项";
        }
    }
}
