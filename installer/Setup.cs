using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using Forms=System.Windows.Forms;

namespace QuickDict {
    sealed class Setup : Window {
        internal static string Source=AppDomain.CurrentDomain.BaseDirectory;
        static ZipArchive Core() {
            return new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("Portable"),ZipArchiveMode.Read);
        }
        internal static void InstallCore(string folder,CancellationToken ct,Action<double> progress) {
            string root=Path.GetFullPath(folder);
            if(root.TrimEnd('\\')==Path.GetPathRoot(root).TrimEnd('\\'))throw new IOException("请选择独立文件夹");
            if(Directory.Exists(root)){
                if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new IOException("请选择普通目录");
                string exe=Maintenance.Program(root);
                if(File.Exists(exe)) {
                    var info=FileVersionInfo.GetVersionInfo(exe);
                    if(info.ProductName!="QuickDict" || ReleaseNumber.IsUpgrade(info.ProductVersion,Release.Version))throw new IOException("不能覆盖其他程序或更高版本");
                    if(Maintenance.Running(root))throw new IOException("请先从托盘退出 QuickDict，再重试");
                }else if(Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("请选择一个空目录");
            }
            using(var zip=Core())Bundle.Read(zip,"base").Install(zip,root,ct,progress);
        }
        static void Prepare(string path) {
            var assets=Path.Combine(path,"assets");Directory.CreateDirectory(assets);
            using(var zip=Core())foreach(string file in new[]{"QuickDict.ico","MiSans-Regular.ttf","MiSans-Semibold.ttf"})
                using(var input=zip.GetEntry("QuickDict/assets/"+file).Open())
                using(var output=File.Create(Path.Combine(assets,file)))input.CopyTo(output);
            AppDomain.CurrentDomain.SetData("QuickDict.UI",path+Path.DirectorySeparatorChar);
        }
        static string DefaultFolder {get{return Maintenance.Registered??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","QuickDict");}}
        [STAThread] static int Main(string[] args){
            string temp=null;
            try{
                if(args.Contains("/silent")) {
                    string custom=args.FirstOrDefault(a=>a.StartsWith("/dir="));
                    string root=custom==null?DefaultFolder:Path.GetFullPath(custom.Substring(5));
                    InstallCore(root,CancellationToken.None,n=>{});
                    Maintenance.Register(root,!args.Contains("/nostartup"),args.Contains("/desktop"));
                    if(args.Contains("/full"))foreach(var k in Packs.Names) Packs.Acquire(root,Source,k,false,CancellationToken.None,(s,n)=>{}).GetAwaiter().GetResult();
                    return 0;
                }
                temp=Bundle.Temp(Path.GetTempPath());Prepare(temp);
                var app=new Application();UI.Theme(0);
                var win=new Setup();
                return app.Run(win);
            }catch(Exception e){Trace.WriteLine(e);return 1;}
            finally{Bundle.Clean(temp);}
        }
        string folder=DefaultFolder;
        bool startup=true,desktop,translation,voice;
        bool installed;
        readonly Grid host=new Grid();
        StackPanel page,footer;
        TextBlock notice;
        CancellationTokenSource job;
        Action goBack;
        Grid current;
        internal Setup(){
            Width=488;Height=Math.Min(666,SystemParameters.WorkArea.Height);
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Title="QuickDict 安装";Icon=UI.Logo;AllowsTransparency=true;Background=Brushes.Transparent;
            UseLayoutRounding=true;FontFamily=UI.Font;
            System.Windows.Input.Stylus.SetIsPressAndHoldEnabled(this,false);
            System.Windows.Input.Stylus.SetIsTapFeedbackEnabled(this,false);
            System.Windows.Input.Stylus.SetIsTouchFeedbackEnabled(this,false);
            host.SizeChanged+=delegate {
                host.Clip=new RectangleGeometry(new Rect(1,1,Math.Max(0,host.ActualWidth-2),Math.Max(0,host.ActualHeight-2)),23,23);
            };
            Content=new SettingsFrame{Margin=new Thickness(14),Padding=new Thickness(1),Child=host};
            installed=File.Exists(Maintenance.Program(folder));
            if(installed){
                var prefs=new Preferences();prefs.Load();startup=prefs.Startup;desktop=Maintenance.Desktop;
            }
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(job!=null){job.Cancel();e.Cancel=true;}};
            PreviewKeyDown+=(s,e)=>{
                if(e.Key!=System.Windows.Input.Key.Escape)return;
                e.Handled=true;
                if(job!=null)job.Cancel();
                else if(goBack!=null)goBack();
                else Close();
            };
            Welcome();
        }
        static TextBlock Center(string text,double size=15,bool bold=false,Brush ink=null){
            var t=UI.Text(text,size,ink??UI.Ink,bold);t.TextAlignment=TextAlignment.Center;
            t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;return t;
        }
        static Button ActionButton(string label,Action click,bool filled=false){
            return UI.Button(Center(label,15,true,filled?UI.Paper:UI.Ink),click,label,46,
                filled?UI.Ink:UI.Paper,14,!filled,true);
        }
        void StartPage(string title,Action back=null,bool returning=false){
            var previous=current;
            if(previous!=null)previous.BeginAnimation(OpacityProperty,null);
            goBack=back;
            var shell=current=new Grid {Background=UI.Base};
            shell.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            shell.RowDefinitions.Add(new RowDefinition());
            shell.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var header=UI.Columns(back==null?0:44,-1,44);
            header.Margin=new Thickness(24,16,24,0);header.Background=Brushes.Transparent;
            header.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed)DragMove();};
            if(back!=null)UI.Add(header,UI.ActionIcon(UI.Back,back,"返回",22,true));
            UI.Add(header,UI.Text(title,21,UI.Ink,true),1);
            UI.Add(header,UI.ActionIcon(UI.Close,Close,"关闭",20,true),2);
            shell.Children.Add(header);
            page=new StackPanel{Margin=new Thickness(24,0,24,0)};
            var viewport=new ScrollViewer{Content=page,Focusable=false,FocusVisualStyle=null,PanningMode=PanningMode.VerticalOnly,
                VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            Grid.SetRow(viewport,1);shell.Children.Add(viewport);
            var fade=new Border{Height=20,VerticalAlignment=VerticalAlignment.Bottom,IsHitTestVisible=false,
                Background=new LinearGradientBrush(Color.FromArgb(0,UI.Base.Color.R,UI.Base.Color.G,UI.Base.Color.B),UI.Base.Color,90),
                Visibility=Visibility.Collapsed};
            Grid.SetRow(fade,1);shell.Children.Add(fade);
            viewport.ScrollChanged+=delegate {
                fade.Visibility=viewport.ScrollableHeight-viewport.VerticalOffset>1?Visibility.Visible:Visibility.Collapsed;
            };
            footer=new StackPanel{Margin=new Thickness(24,10,24,24)};
            Grid.SetRow(footer,2);shell.Children.Add(footer);
            host.Children.Add(shell);
            if(previous==null)return;
            if(host.Children.Count>2) {
                foreach(var child in host.Children.Cast<Grid>().ToArray())
                    if(child!=previous && child!=shell)host.Children.Remove(child);
            }
            previous.IsHitTestVisible=false;
            Panel.SetZIndex(previous,returning?1:-1);
            var width=host.ActualWidth;
            if(width<=0){host.Children.Remove(previous);return;}
            if(back!=null || returning){
                shell.IsHitTestVisible=false;
                var arriving=new TranslateTransform();
                var leaving=new TranslateTransform();
                previous.RenderTransform=leaving;shell.RenderTransform=arriving;
                UI.Animate(leaving,TranslateTransform.XProperty,0,returning?width:-width*.27,310);
                UI.Animate(arriving,TranslateTransform.XProperty,returning?-width*.27:width,0,310);
                UI.Animate(shell,OpacityProperty,returning?.78:1,1,295,()=>{if(current==shell)shell.IsHitTestVisible=true;});
                UI.Animate(previous,OpacityProperty,1,returning?1:.76,310,()=>host.Children.Remove(previous));
            }else{
                UI.Animate(shell,OpacityProperty,0,1,170,()=>host.Children.Remove(previous));
            }
        }
        void Gap(int y){page.Children.Add(new Border{Height=y});}
        // Vector artwork scales with device DPI. Keep the metal rim and glass
        // separate so the lettering underneath stays visible through the lens.
        static LinearGradientBrush Shade(double degrees,params string[] stops){
            var gradient=new LinearGradientBrush();
            double x=Math.Cos(degrees*Math.PI/180)*.5,y=Math.Sin(degrees*Math.PI/180)*.5;
            gradient.StartPoint=new Point(.5-x,.5-y);gradient.EndPoint=new Point(.5+x,.5+y);
            for(int i=0;i<stops.Length;i++)
                gradient.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#"+stops[i]),i/(stops.Length-1.0)));
            gradient.Freeze();return gradient;
        }
        static Border Layer(Canvas art,double x,double y,double w,double h,double radius,Brush paint){
            var b=UI.Box(paint,radius);b.Width=w;b.Height=h;
            Canvas.SetLeft(b,x);Canvas.SetTop(b,y);art.Children.Add(b);return b;
        }
        static void Shadow(Canvas art,double x,double y,double w,double h,double radius,double blur,double alpha){
            var shade=Layer(art,x,y,w,h,radius,Brushes.Black);shade.Opacity=alpha;
            shade.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=blur};
        }
        static Canvas Letter(bool latin){
            var tile=new Canvas{Width=124,Height=130,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(latin?-11:12)};
            Shadow(tile,4,17,117,116,29,19,latin?.29:.17);
            Layer(tile,0,5,124,124,29,latin?Shade(0,"19191B","3C3C40","151516","0D0D0E","343438","171718"):
                Shade(0,"B3B3B7","E0E0E3","B8B8BD","D2D2D6","F5F5F7","B0B0B4"));
            Layer(tile,0,0,124,124,29,latin?Shade(65,"A1A1A5","4F4F52","131315","48484B"):Shade(75,"FFFFFF","FFFFFF","D6D6D9","AFAFB3"));
            Layer(tile,1,1,122,122,28,latin?Shade(62,"505054","303033","171719","101011"):
                Shade(65,"FFFFFF","FDFDFE","F4F4F6","E6E6E9"));
            var face=Layer(tile,2,2,120,120,27,latin?Shade(70,"49494E","303033","1B1B1D","151516"):
                Shade(65,"FFFFFF","FAFAFC","F3F3F6","ECECF0"));
            var glyph=Center(latin?"A":"文",latin?78:60,false,latin?Brushes.White:Brushes.Black);
            if(latin)glyph.FontFamily=new FontFamily("Georgia");
            glyph.Margin=latin?new Thickness(0,-5,0,0):new Thickness(7,-16,0,0);
            face.Child=glyph;
            return tile;
        }
        static FrameworkElement Art(double height){
            var art=new Canvas{Width=320,Height=232,IsHitTestVisible=false};
            Shadow(art,56,179,203,12,6,19,UI.Dark?.48:.14);
            var right=Letter(false);Canvas.SetLeft(right,138);Canvas.SetTop(right,16);art.Children.Add(right);
            var left=Letter(true);Canvas.SetLeft(left,45);Canvas.SetTop(left,42);art.Children.Add(left);
            var lens=new Canvas{Width=90,Height=90,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(42)};
            Canvas.SetLeft(lens,155);Canvas.SetTop(lens,98);art.Children.Add(lens);
            Shadow(lens,5,8,88,88,44,11,.18);
            Shadow(lens,99,43,49,14,7,8,.29);
            Layer(lens,84,39,24,12,3,Shade(90,"47474B","F9F9FC","AAAAAE","37373B","808082"));
            Layer(lens,100,35,57,20,10,Shade(90,"141416","505054","252528","101012","080809","46464A"));
            Layer(lens,101,36,4,18,2,Shade(90,"55555B","FDFDFE","666669","171719","9D9DA1"));
            var rim=Layer(lens,2,3,90,90,45,Brushes.Transparent);
            rim.BorderThickness=new Thickness(7);rim.BorderBrush=Shade(50,"4A4A4C","DFDFE3","58585C","202024","AAAAAC");
            var glass=Layer(lens,0,0,90,90,45,Shade(35,"DCFFFFFF","58FFFFFF","20FFFFFF","59FFFFFF","BFFFFFFF"));
            glass.BorderThickness=new Thickness(6);glass.BorderBrush=Shade(87,"8A8A90","F6F6FA","ABABAF","FFFFFF","D8D8DD","79797F","F9F9FB","A0A0A4");
            var inner=Layer(lens,5,5,80,80,40,Brushes.Transparent);
            inner.BorderThickness=new Thickness(2);inner.BorderBrush=Shade(34,"414144","96969C","FAFAFC","858589");
            var highlight=Layer(lens,10,10,70,70,35,Brushes.Transparent);
            highlight.BorderBrush=Shade(0,"EEFFFFFF","00FFFFFF","00FFFFFF","A0FFFFFF");highlight.BorderThickness=new Thickness(2);
            return new Viewbox{Child=art,Height=height,HorizontalAlignment=HorizontalAlignment.Center,
                CacheMode=new BitmapCache{RenderAtScale=1.5}};
        }
        static Button LinkButton(string caption,Action action,bool arrow){
            var line=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            line.Children.Add(UI.Text(caption,14,UI.Ink));
            if(arrow){
                var next=UI.Icon("M9 5 L16 12 L9 19",14,UI.Muted);
                next.Margin=new Thickness(3,1,0,0);line.Children.Add(next);
            }
            var link=UI.Button(line,action,caption,44,Brushes.Transparent,12,false,true);
            link.Width=144;return link;
        }
        void Intro(string title,string subtitle,bool back=false){
            StartPage("",null,back);
            page.VerticalAlignment=VerticalAlignment.Center;
            page.Children.Add(Art(Height<600?134:194));Gap(16);
            var heading=Center(title,title=="QuickDict"?33:26,true);
            heading.Height=46;page.Children.Add(heading);Gap(5);
            notice=Center(subtitle,14,false,UI.Muted);
            page.Children.Add(notice);
            footer.Margin=new Thickness(54,6,54,25);footer.MinHeight=152;
        }
        void Welcome(){
            Intro("QuickDict","英汉词典与翻译    ·    版本 "+Release.Version,goBack!=null);
            if(installed){
                var note=Center("更新或修复时保留现有设置和组件",13,false,UI.Muted);
                note.Height=40;footer.Children.Add(note);
            }else{
                var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
                var check=UI.Box(null,5,UI.Icon(UI.Check,14,UI.Paper,2.5));
                check.Width=check.Height=18;check.BorderThickness=new Thickness(1);
                Action refresh=()=>{
                    check.Background=startup?UI.Ink:UI.Paper;check.BorderBrush=startup?UI.Ink:UI.Muted;
                    check.Child.Opacity=startup?1:0;
                };
                refresh();row.Children.Add(check);
                var caption=UI.Text("开机时启动 QuickDict",14,UI.Muted);caption.Margin=new Thickness(8,0,0,0);
                row.Children.Add(caption);
                var option=UI.Button(row,()=>{startup=!startup;refresh();},"开机启动",40,null,12,false,true);
                option.Width=204;footer.Children.Add(option);
            }
            var install=ActionButton(installed?"更新或修复":"快速安装",()=>Run(false),true);
            install.Margin=new Thickness(0,12,0,6);install.Height=50;
            footer.Children.Add(install);
            var links=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            links.Children.Add(LinkButton("自定义安装",Options,true));
            if(installed)links.Children.Add(LinkButton("卸载 QuickDict",()=>{
                Process.Start(new ProcessStartInfo(Maintenance.Program(folder),"--uninstall"){UseShellExecute=false});Close();
            },false));
            footer.Children.Add(links);
        }
        void Choice(StackPanel group,string caption,Func<bool> get,Action toggle,bool present=false,string description=null){
            if(group.Children.Count>0)group.Children.Add(Settings.Divider());
            var row=UI.Columns(-1,58);row.Height=40;
            if(description==null)UI.Add(row,UI.Text(caption,15));
            else {
                row.Height=48;
                var body=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                body.Children.Add(UI.Text(caption,15,UI.Ink,true));
                var detail=UI.Text(description,12,UI.Muted);
                detail.Margin=new Thickness(0,2,0,0);body.Children.Add(detail);
                UI.Add(row,body);
            }
            if(present)UI.Add(row,Center("已安装",13,false,UI.Muted),1);
            else UI.Add(row,Settings.Toggle(caption,get,toggle),1);
            group.Children.Add(row);
        }
        void Options(){
            string originalFolder=folder;
            bool originalStartup=startup,originalDesktop=desktop;
            StartPage("自定义安装",()=>{
                folder=originalFolder;startup=originalStartup;desktop=originalDesktop;
                installed=File.Exists(Maintenance.Program(folder));
                Welcome();
            });
            page.Children.Add(Settings.Label("安装位置"));
            var path=UI.Text(folder,13);path.ToolTip=folder;
            path.TextWrapping=TextWrapping.Wrap;path.MaxHeight=40;
            var field=UI.Columns(30,-1,20);field.Margin=new Thickness(16,0,16,0);
            var icon=UI.Icon("M3 6 Q3 4 5 4 H10 L12 7 H19 Q21 7 21 9 V18 Q21 20 19 20 H5 Q3 20 3 18 Z M3 10 H21",20);
            icon.HorizontalAlignment=HorizontalAlignment.Left;
            UI.Add(field,icon);UI.Add(field,path,1);UI.Add(field,UI.Icon("M9 5 L16 12 L9 19",16,UI.Muted),2);
            var group=new StackPanel();
            Action components=()=>{
                group.Children.Clear();
                Choice(group,"离线翻译",()=>translation,()=>{translation=!translation;Estimate();},Packs.Present(folder,"translation"),"无需联网即可翻译中英文句子");
                Choice(group,"Edge 语音",()=>voice,()=>{voice=!voice;Estimate();},Packs.Present(folder,"voice"),"朗读时需要联网");
            };
            page.Children.Add(UI.Button(field,()=>{
                using(var pick=new Forms.FolderBrowserDialog{Description="选择安装目录，自动创建 QuickDict 子目录",SelectedPath=folder}){
                    if(pick.ShowDialog()!=Forms.DialogResult.OK)return;
                    folder=pick.SelectedPath.TrimEnd('\\');
                    if(!String.Equals(Path.GetFileName(folder),"QuickDict",StringComparison.OrdinalIgnoreCase))folder=Path.Combine(folder,"QuickDict");
                    path.Text=folder;path.ToolTip=folder;components();Estimate();
                }
            },"更改安装位置",56,UI.Paper,18,true,true));
            page.Children.Add(Settings.Label("可选组件"));components();
            page.Children.Add(Settings.Card(group));
            page.Children.Add(Settings.Label("安装选项"));
            var opts=new StackPanel();
            Choice(opts,"开机启动",()=>startup,()=>startup=!startup);
            Choice(opts,"创建桌面快捷方式",()=>desktop,()=>desktop=!desktop);
            page.Children.Add(Settings.Card(opts));
            notice=Center("",13,false,UI.Muted);notice.Margin=new Thickness(0,0,0,12);
            footer.Children.Add(notice);Estimate();
            footer.Children.Add(ActionButton("开始安装",()=>Run(true),true));
        }
        void Estimate(){
            int disk=96;
            double download=0;
            foreach(string k in Packs.Names)if(Want(k) && !Packs.Present(folder,k)){
                disk+=k=="translation"?272:k=="runtime"?26:4;
                if(!File.Exists(Path.Combine(Source,"Components",k+".qdpkg")))download+=k=="translation"?174:k=="runtime"?13.6:1.4;
            }
            notice.Text="预计占用 "+disk+" MB    ·    "+(download==0?"无需下载":"需下载 "+download.ToString("0.#")+" MB");
        }
        bool Want(string k){return k=="runtime"?translation||voice:k=="translation"?translation:voice;}
        void ProgressPage(out Action<string,double> update){
            Intro("正在安装 QuickDict","正在验证安装包…");
            var info=notice;
            var fill=UI.Box(UI.Ink,3);
            var scale=new ScaleTransform(0,1);fill.RenderTransform=scale;
            var bar=UI.Box(UI.Line,3,fill);bar.Height=6;bar.Margin=new Thickness(0,56,0,26);
            footer.Children.Add(bar);
            footer.Children.Add(LinkButton("取消安装",()=>{if(job!=null)job.Cancel();},false));
            update=(s,n)=>Dispatcher.BeginInvoke(new Action(()=>{
                info.Text=s+"   "+n.ToString("P0");
                UI.Animate(scale,ScaleTransform.ScaleXProperty,scale.ScaleX,Math.Max(0,Math.Min(1,n)),130);
            }));
        }
        void Result(bool core,string error){
            Intro(core?(error==null?"安装完成":"基础程序已安装"):"安装未完成",
                error==null?"点击悬浮按钮查词，从托盘打开设置":(core?"部分组件未安装，可稍后在组件管理中导入。\n":"")+error);
            var message=notice;
            footer.Children.Add(new Border{Height=52});
            if(core)footer.Children.Add(ActionButton("立即使用",()=>{
                Mutex running;
                if(Mutex.TryOpenExisting(@"Local\QuickDict.Desktop",out running)){
                    running.Dispose();message.Text="请先退出正在运行的 QuickDict。";return;
                }
                Process.Start(new ProcessStartInfo(Maintenance.Program(folder)){WorkingDirectory=folder,UseShellExecute=false});Close();
            },true));
            if(error!=null){
                var retry=core?LinkButton("重新选择",Options,false):ActionButton("重新选择",Options,true);
                if(core)retry.Margin=new Thickness(0,6,0,0);
                footer.Children.Add(retry);
            }else footer.Children.Add(LinkButton("关闭",Close,false));
        }
        async void Run(bool custom){
            if(job!=null)return;
            Action<string,double> update;
            ProgressPage(out update);
            job=new CancellationTokenSource();
            var ct=job.Token;
            bool core=false;string error=null;
            try{
                await Task.Run(()=>{
                    InstallCore(folder,ct,n=>update("安装基础文件",n));
                    Maintenance.Register(folder,startup,desktop);core=true;
                    if(custom)foreach(var k in Packs.Names)if(Want(k) && !Packs.Present(folder,k)){
                        ct.ThrowIfCancellationRequested();
                        Packs.Acquire(folder,Source,k,false,ct,update).GetAwaiter().GetResult();
                    }
                });
            }catch(Exception ex){error=ct.IsCancellationRequested?"已取消":ex.GetBaseException().Message;}
            finally{job.Dispose();job=null;}
            installed=core||File.Exists(Maintenance.Program(folder));
            Result(core,error);
        }
    }
}
