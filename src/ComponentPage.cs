using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace QuickDict {
    sealed partial class Settings {
        ComponentJobs jobs=new ComponentJobs();
        Button packStop;
        StackPanel componentPage;
        TextBlock packNote;
        ProgressBar packProgress;
        StackPanel packRows;
        Action componentBack;
        string componentFocus;
        void ShowComponents(){OpenComponents(null,ShowStartup);}
        void ReturnFromComponents(){(componentBack??ShowStartup)();}
        void OpenComponents(string key,Action back){
            componentFocus=key;componentBack=back;
            var page=componentPage=new StackPanel{Margin=new Thickness(24,16,24,12)};
            page.Children.Add(PageHeader("组件管理",ReturnFromComponents));
            packRows=new StackPanel();
            page.Children.Add(packRows);
            packProgress=new ProgressBar{Minimum=0,Maximum=1,Height=4,Visibility=Visibility.Collapsed,Foreground=UI.Ink,Background=UI.Line,BorderThickness=new Thickness(0)};
            page.Children.Add(packProgress);
            packNote=LookupHint("");
            page.Children.Add(packNote);
            page.Children.Add(packStop=PackButton("取消任务",CancelComponent));
            RefreshPacks();
            SwitchPage(page);
        }
        static Button PackButton(string title,Action run,bool filled=false){
            var label=Center(title,14,filled?UI.Paper:UI.Ink,true);
            label.HorizontalAlignment=HorizontalAlignment.Center;
            var b=UI.Button(label,run,title,42,filled?UI.Ink:UI.Paper,12);
            b.Margin=new Thickness(2,3,2,3);return b;
        }
        void RefreshPacks(){
            if(packRows==null)return;
            packRows.Children.Clear();
            ShowPackProgress();
            var row=UI.Columns(-1,-1);
            UI.Add(row,PackButton("本地导入",ImportPacks),0);
            UI.Add(row,PackButton("导出已安装",ExportPacks),1);
            foreach(Button b in row.Children){
                string key=Grid.GetColumn(b)==0?"import":"export";
                b.IsEnabled=!jobs.Contains(key);b.Opacity=b.IsEnabled?1:.45;
            }
            row.Margin=new Thickness(0,12,0,0);
            packRows.Children.Add(row);
            packRows.Children.Add(HelpHeading("可选组件","如何迁移组件",TransferGuide));
            long total=0;
            foreach(string name in new[]{"translation","hy","ocr","voice","runtime"}.OrderBy(x=>x==componentFocus?0:1)) {
                string k=name;
                bool installed=Packs.Present(Packs.Root,k);
                string line=installed?"已安装":k=="hy"?"未安装  ·  约 443 MB":k=="ocr"?"未安装  ·  约 34 MB":"未安装";
                try {
                    var m=Packs.Receipt(Packs.Root,k).Index;
                    long size=m.files.Sum(x=>installed?x.size:x.packed);
                    if(m.asset!=null)size+=m.asset.Length;
                    if(installed)total+=size;
                    line+="  ·  "+m.version+"  ·  "+(installed?"":"约 ")+UpdateService.Size(size);
                }catch{if(installed)line+="  ·  请重新导入";}
                var panel=new StackPanel();
                panel.Children.Add(UI.Text(Packs.Title(k),15,UI.Ink,true));
                panel.Children.Add(UI.Text(line,12,UI.Muted));
                panel.VerticalAlignment=VerticalAlignment.Center;
                var item=UI.Columns(-1,installed?68:0,installed?78:92);
                UI.Add(item,panel);
                if(installed){
                    var remove=PackButton("卸载",()=>ConfirmRemove(k));
                    remove.IsEnabled=!jobs.Contains(k) && (k!="runtime" || (!Packs.Voice && !Packs.Local));
                    if(!remove.IsEnabled)remove.Opacity=.35;
                    UI.Add(item,remove,1);
                }
                Action install=()=>jobs.Enqueue(k,(installed?"检查更新 · ":"安装")+Packs.Title(k),
                    async (ct,report,write)=>{
                        if(!installed && Packs.Present(Packs.Root,k))return Packs.Title(k)+"已安装";
                        bool changed=await Packs.Acquire(Packs.Root,Packs.Root,k,installed,ct,report,write);
                        return Packs.Title(k)+(changed?"已安装":"已是最新版本");
                    });
                var action=PackButton(installed?"检查更新":"安装",delegate{
                    if(k!="hy" || installed){install();return;}
                    var license=UI.Button(Center("查看模型许可 ↗",14,UI.Link,true),delegate{
                        try{System.Diagnostics.Process.Start("https://huggingface.co/tencent/Hy-MT1.5-1.8B-1.25bit/blob/main/LICENSE");}
                        catch{packNote.Text="无法打开模型许可页面";}
                    },"查看模型许可",36);
                    Ask("安装混元翻译 1.5？","将从 Hugging Face 下载模型，约 443 MB。模型在本机运行，内存占用较高。许可不适用于欧盟、英国和韩国。","同意并安装",install,"取消",license);
                },!installed);
                action.IsEnabled=!jobs.Contains(k);action.Opacity=action.IsEnabled?1:.45;
                UI.Add(item,action,2);
                var card=Card(item);if(k==componentFocus)card.BorderBrush=UI.Link;card.Padding=new Thickness(12,9,8,9);
                card.Margin=new Thickness(0,0,0,8);packRows.Children.Add(card);
            }
            if(!Packs.Local || !Packs.Voice){
                var all=PackButton("安装缺少的基础组件",()=>jobs.Enqueue("all","安装缺少的组件",async (ct,progress,write)=>{
                    foreach(string k in Packs.Basic)if(!Packs.Present(Packs.Root,k))
                        await Packs.Acquire(Packs.Root,Packs.Root,k,false,ct,progress,write);
                    return "组件安装完成";
                }));
                all.IsEnabled=!jobs.Contains("all");all.Opacity=all.IsEnabled?1:.45;
                packRows.Children.Add(all);
            }
            packRows.Children.Add(LookupHint("组件占用 "+UpdateService.Size(total)+"。OPUS-MT 和 Edge 语音共用运行库，会自动安装。卸载组件不会清除个人设置。"));
        }
        void ShowPackProgress(){
            if(packNote==null)return;
            packProgress.Visibility=packStop.Visibility=jobs.Active?Visibility.Visible:Visibility.Collapsed;
            packStop.IsEnabled=!jobs.Cancelling;
            packProgress.Value=jobs.Fraction;
            packNote.Text=jobs.Active?jobs.Label+(jobs.Pending>0?"  ·  排队 "+jobs.Pending+" 项":""):jobs.Result;
        }
        void ConfirmRemove(string k) {
            Ask("卸载"+Packs.Title(k)+"？","将移除本地组件文件，保留个人设置。之后可以重新安装。","卸载",()=>
                jobs.Enqueue(k,"卸载"+Packs.Title(k),(ct,report,write)=>{
                    write();Packs.Remove(Packs.Root,k);return Task.FromResult(Packs.Title(k)+"已卸载");
                }));
        }
        void ImportPacks(){
            var picker=new Microsoft.Win32.OpenFileDialog{Filter="QuickDict 组件|*.qdpkg",Multiselect=true};
            if(picker.ShowDialog(this)!=true)return;
            var files=picker.FileNames;
            jobs.Enqueue("import","导入组件",(ct,progress,write)=>{
                write();
                foreach(string file in files.OrderBy(path=>Path.GetFileName(path)=="runtime.qdpkg"?0:1))
                    Packs.Import(file,Packs.Root,null,ct,n=>progress("导入 "+Path.GetFileName(file),n));
                return Task.FromResult("导入完成");
            });
        }
        void ExportPacks(){
            if(!Packs.Names.Any(k=>Packs.Present(Packs.Root,k))){packNote.Text="尚未安装可选组件";return;}
            using(var dialog=new Forms.FolderBrowserDialog{Description="选择空目录导出已安装的组件"}) {
                if(dialog.ShowDialog()!=Forms.DialogResult.OK)return;
                string dest=dialog.SelectedPath;
                jobs.Enqueue("export","导出组件",(ct,progress,write)=>{
                    foreach(string k in Packs.Names)if(Packs.Present(Packs.Root,k)){
                        progress("导出"+Packs.Title(k),0);Packs.Export(Packs.Root,dest,k,ct);
                    }
                    return Task.FromResult("导出完成");
                });
            }
        }
    }
}
