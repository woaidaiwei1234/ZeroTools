using System;
using System.Drawing;
using System.Windows.Forms;

namespace ZeroLens
{
    // A real independent sample window. No disk operation, device access or networking.
    internal static class Sample
    {
        static Color ink=Color.FromArgb(34,43,66),soft=Color.FromArgb(94,106,132),purple=Color.FromArgb(91,72,205);
        static Label Line(Control parent,string text,int x,int y,int w,int h, Color color,float pt,bool bold){
            var l=new Label{Text=text,Location=new Point(x,y),Size=new Size(w,h),AutoSize=false,
                ForeColor=color,Font=new Font("Segoe UI",pt,bold?FontStyle.Bold:FontStyle.Regular),BackColor=Color.Transparent,
                TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
            parent.Controls.Add(l);return l;
        }
        static Button Press(Control parent,string text,int x,int y,int w,bool primary){
            var b=new Button{Text=text,Location=new Point(x,y),Size=new Size(w,38),FlatStyle=FlatStyle.Flat,
                BackColor=primary?purple:Color.FromArgb(242,243,250),ForeColor=primary?Color.White:ink,
                Cursor=Cursors.Hand,Font=new Font("Segoe UI",10f,FontStyle.Regular)};
            b.FlatAppearance.BorderSize=0;parent.Controls.Add(b);return b;
        }
        internal static Form Preferences(bool hidden,bool remember){
            var form=new Form{
                Text="Display preferences",StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
                BackColor=Color.White,ClientSize=new Size(425,233),MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,
                AutoScaleMode=AutoScaleMode.None,Font=new Font("Segoe UI",10f),Icon=Icon.ExtractAssociatedIcon(Probe.Exe)
            };
            Line(form,"Display preferences",22,17,377,33,ink,14,true);
            var first=new CheckBox{Name="Hidden",Text="Show hidden files",Location=new Point(25,66),Size=new Size(370,27),Checked=hidden,ForeColor=ink};
            var second=new CheckBox{Name="Remember",Text="Remember the last opened folder",Location=new Point(25,106),Size=new Size(370,27),Checked=remember,ForeColor=ink};
            form.Controls.AddRange(new Control[]{first,second});
            form.Controls.Add(new Panel{BackColor=Color.FromArgb(227,231,240),Location=new Point(23,154),Size=new Size(378,1)});
            var cancel=Press(form,"Cancel",159,174,103,false);
            var apply=Press(form,"Save changes",274,174,126,true);
            cancel.DialogResult=DialogResult.Cancel;apply.DialogResult=DialogResult.OK;
            form.AcceptButton=apply;form.CancelButton=cancel;
            Scale(form);return form;
        }
        static void Scale(Form form){
            using(var graphic=form.CreateGraphics()){
                float zoom=graphic.DpiX/96f;
                if(zoom>1.02f)form.Scale(new SizeF(zoom,zoom));
            }
        }
        internal static void Show(){
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var f=new Form()){
                f.Text="Northwind  ·  Workspace";f.BackColor=Color.White;f.StartPosition=FormStartPosition.CenterScreen;
                f.FormBorderStyle=FormBorderStyle.FixedSingle;f.MaximizeBox=false;f.AutoScaleMode=AutoScaleMode.None;
                f.ClientSize=new Size(530,366);
                f.Icon=Icon.ExtractAssociatedIcon(Probe.Exe);
                f.Font=new Font("Segoe UI",10f);
                var menu=new MainMenu();
                var status=Line(f,"Ready",25,302,215,40,soft,10f,false);
                int tests=0;
                Action test=()=>{tests++;status.Text=tests%2==1?"Connection successful":"Ready";};
                var files=new MenuItem("&File");
                files.MenuItems.Add(new MenuItem("Save settings",(s,e)=>status.Text="Settings saved"));
                files.MenuItems.Add(new MenuItem("E&xit",(s,e)=>f.Close()));
                menu.MenuItems.Add(files);
                var view=new MenuItem("&View");
                view.MenuItems.Add(new MenuItem("Refresh",(s,e)=>status.Text="Ready"));
                view.MenuItems.Add(new MenuItem("Test connection",(s,e)=>test()));
                menu.MenuItems.Add(view);
                var help=new MenuItem("&Help");
                help.MenuItems.Add(new MenuItem("About",(s,e)=>status.Text="This is a demo window"));
                menu.MenuItems.Add(help);f.Menu=menu;
                Line(f,"Workspace settings",25,19,325,33,ink,15,true);
                Line(f,"Choose how files are displayed in this workspace.",26,56,455,25,soft,10,false);
                var rule=new Panel{BackColor=Color.FromArgb(227,231,240),Location=new Point(25,97),Size=new Size(480,1)};
                f.Controls.Add(rule);
                Label group=Line(f,"File browser",26,110,320,30,ink,11f,true);
                var hidden=new CheckBox{Text="Show hidden files",Location=new Point(26,151),Size=new Size(210,25),ForeColor=ink};
                var preserve=new CheckBox{Text="Remember the last opened folder",Checked=true,Location=new Point(26,185),Size=new Size(292,25),ForeColor=ink};
                f.Controls.AddRange(new Control[]{hidden,preserve});
                EventHandler edited=(s,e)=>status.Text="Unsaved changes";
                hidden.CheckedChanged+=edited;preserve.CheckedChanged+=edited;
                var tip=new Panel{BackColor=Color.FromArgb(244,245,252),Location=new Point(25,231),Size=new Size(480,50)};f.Controls.Add(tip);
                Line(tip,"Changes only affect this preview.",13,10,430,30,soft,10,false);
                var connect=Press(f,"Test connection",248,302,132,false);
                connect.Click+=(s,e)=>test();
                var save=Press(f,"Save changes",390,302,115,true);
                save.Click+=(s,e)=>{status.Text="Settings saved";group.Text="File browser";};
                var settings=Press(f,"Preferences...",374,14,131,false);
                settings.Click+=(s,e)=>{
                    using(var dialog=Preferences(hidden.Checked,preserve.Checked)){
                        if(dialog.ShowDialog(f)==DialogResult.OK){
                            hidden.Checked=((CheckBox)dialog.Controls["Hidden"]).Checked;
                            preserve.Checked=((CheckBox)dialog.Controls["Remember"]).Checked;
                            status.Text="Settings saved";
                        }
                    }
                };
                Scale(f);
                Application.Run(f);
            }
        }
    }
}
