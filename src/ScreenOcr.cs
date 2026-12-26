using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Globalization;
using Forms=System.Windows.Forms;

namespace QuickDict {
    sealed partial class Floating {
        readonly DispatcherTimer holdOcr=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(560)};
        bool OrbOcrEnabled {get{return prefs.OcrEnabled && prefs.OcrHold;}}
        bool capturing,pickingArea;
        CancellationTokenSource captureCancel;
        // Hide both HWNDs before freezing the desktop. Stage opacity alone leaves
        // the native glass backdrop visible and the pin timer can raise it again.
        async Task<Bitmap> PickOcrArea(int ticket,CancellationToken token,Func<Bitmap> pick){
            bool restore=IsVisible;
            pickingArea=true;
            try{
                StopLighting();
                if(restore)Hide();
                UpdateGlass();
                await Task.Delay(55,token);
                if(ticket!=shortcutEpoch || closed || !prefs.OcrEnabled)return null;
                return pick();
            }finally{
                pickingArea=false;
                if(!closed && restore && prefs.ShowOrb){
                    Show(); // ShowActivated is false. IsVisibleChanged restores pinning and glass.
                    StartLighting();
                    if(backdrop==null)InitializeGlass();
                }else if(!closed)SyncOrb();
            }
        }
        internal async void StartOcr(bool fromOrb){
            if(capturing || closed || pointerDown || !prefs.OcrEnabled || (fromOrb && !OrbOcrEnabled) || Packs.Busy)return;
            capturing=true;
            int ticket=++shortcutEpoch;
            var source=captureCancel=new CancellationTokenSource();
            try{
                if(expanded)Fold();
                if(fixedBar!=null && fixedBar.expanded)fixedBar.Fold();
                for(int i=0;moving && i<45;i++)await Task.Delay(16,source.Token);
                if(closed || ticket!=shortcutEpoch || moving)return;
                var crop=await PickOcrArea(ticket,source.Token,CaptureSheet.Pick);
                if(crop==null)return;
                using(crop){
                    if(closed || ticket!=shortcutEpoch || !prefs.OcrEnabled || Packs.Busy)return;
                    SummonText(null,fromOrb,true);
                    var target=!fromOrb && fixedBar!=null && fixedBar.expanded?fixedBar:this;
                    if(!target.expanded || target.input.Text.Length!=0)return;
                    int before=target.generation;
                    target.Status("正在识别…");
                    bool enhanced=prefs.OcrEnhanced && Packs.Ocr;
                    string text;
                    try{
                        text=await Task.Run(()=>ScreenOcr.Read(crop,enhanced,source.Token));
                    }catch(Exception ex){
                        if(before==target.generation && !source.IsCancellationRequested)
                            target.Status(ex is NotSupportedException?"缺少 Windows 语言包，可改用 RapidOCR":enhanced?"RapidOCR 识别失败，请检查组件":"Windows OCR 识别失败，可改用 RapidOCR");
                        return;
                    }
                    if(target.closed || !target.expanded || before!=target.generation || target.input.Text.Length!=0 ||
                        ticket!=shortcutEpoch || !prefs.OcrEnabled || source.IsCancellationRequested)return;
                    bool truncated=text.Length>target.input.MaxLength;
                    if(truncated){
                        int limit=target.input.MaxLength;
                        if(char.IsHighSurrogate(text[limit-1]))--limit;
                        text=text.Substring(0,limit).TrimEnd();
                    }
                    if(text.Length!=0)target.SummonText(text,false,true);
                    target.Status(text.Length==0?"未识别到文字":truncated?"内容过长，已截取前 512 个字符":"");
                }
            }catch(OperationCanceledException){}
            catch(Exception){
                if(!closed && ticket==shortcutEpoch){Summon();(fixedBar!=null && fixedBar.expanded?fixedBar:this).Status("无法截取该区域");}
            }finally{source.Dispose();captureCancel=null;capturing=false;}
        }
    }

    // Freeze once on the virtual desktop, then select in physical pixels throughout.
    sealed class CaptureSheet : Forms.Form {
        [DllImport("user32.dll")]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")]static extern int GetSystemMetrics(int index);
        readonly Bitmap frame;
        readonly Rectangle hint;
        internal static Rectangle HintBounds(Rectangle monitor,Rectangle desktop){
            return new Rectangle(monitor.Right-desktop.Left-272,monitor.Bottom-desktop.Top-58,260,46);
        }
        internal static Rectangle CancelBounds(Rectangle rect){
            return new Rectangle(rect.Right-46,rect.Top,46,rect.Height);
        }
        Point anchor;
        Rectangle area;
        bool drawing;
        CaptureSheet(Bitmap pixels,Rectangle bounds){
            frame=pixels;
            hint=HintBounds(Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds,bounds);
            AutoScaleMode=Forms.AutoScaleMode.None;
            FormBorderStyle=Forms.FormBorderStyle.None;StartPosition=Forms.FormStartPosition.Manual;
            ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;Cursor=Forms.Cursors.Cross;
            Bounds=bounds;
            Shown+=delegate{Bounds=bounds;Activate();};
            KeyDown+=delegate(object sender,Forms.KeyEventArgs e){if(e.KeyCode==Forms.Keys.Escape)Close();};
            Deactivate+=delegate{if(Visible)Close();};
            MouseDown+=delegate(object sender,Forms.MouseEventArgs e){
                if(e.Button!=Forms.MouseButtons.Left){Close();return;}
                anchor=e.Location;drawing=Capture=true;
            };
            MouseMove+=delegate(object sender,Forms.MouseEventArgs e){if(drawing)SelectArea(e.Location);};
            MouseUp+=delegate(object sender,Forms.MouseEventArgs e){
                if(!drawing)return;
                SelectArea(e.Location);drawing=Capture=false;
                if(area.Width>=4 && area.Height>=4)DialogResult=Forms.DialogResult.OK;
                else if(CancelBounds(hint).Contains(anchor) && CancelBounds(hint).Contains(e.Location))Close();
            };
        }
        void SelectArea(Point point){
            area=Rectangle.Intersect(ClientRectangle,Rectangle.FromLTRB(Math.Min(anchor.X,point.X),Math.Min(anchor.Y,point.Y),
                Math.Max(anchor.X,point.X),Math.Max(anchor.Y,point.Y)));
            Invalidate();
        }
        protected override void OnPaint(Forms.PaintEventArgs e){
            var g=e.Graphics;
            g.DrawImageUnscaled(frame,0,0);
            using(var shade=new SolidBrush(Color.FromArgb(108,0,0,0))){
                g.ExcludeClip(area);g.FillRectangle(shade,ClientRectangle);g.ResetClip();
                if(drawing){
                    using(var pen=new Pen(Color.FromArgb(81,169,255),2))g.DrawRectangle(pen,area);
                }else{
                    using(var font=new Font("MiSans",16,FontStyle.Regular,GraphicsUnit.Pixel)){
                        g.FillRectangle(shade,hint);
                        using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
                            var cancel=CancelBounds(hint);
                            var text=new Rectangle(hint.Left,hint.Top,hint.Width-cancel.Width,hint.Height);
                            g.DrawString("拖动框选文字    Esc 取消",font,Brushes.White,text,format);
                            g.DrawString("×",font,Brushes.White,cancel,format);
                        }
                    }
                }
            }
        }
        internal static Bitmap Pick(){
            IntPtr old=IntPtr.Zero;
            try{
                try{old=SetThreadDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
                var screen=new Rectangle(GetSystemMetrics(76),GetSystemMetrics(77),GetSystemMetrics(78),GetSystemMetrics(79));
                using(var pixels=new Bitmap(screen.Width,screen.Height,PixelFormat.Format32bppArgb)){
                    using(var g=Graphics.FromImage(pixels))g.CopyFromScreen(screen.Location,Point.Empty,screen.Size);
                    using(var sheet=new CaptureSheet(pixels,screen)){
                        if(sheet.ShowDialog()!=Forms.DialogResult.OK)return null;
                        return pixels.Clone(sheet.area,PixelFormat.Format32bppArgb);
                    }
                }
            }finally{if(old!=IntPtr.Zero)SetThreadDpiAwarenessContext(old);}
        }
    }

    static class ScreenOcr {
        internal static string Read(Bitmap crop,bool enhanced,CancellationToken token){
            token.ThrowIfCancellationRequested();
            string text=enhanced?Enhanced(crop,token):SystemRead(crop,token);
            text=Regex.Replace(text.Trim(),@"\s+"," ");
            return Regex.Replace(text,@"(?<=[\u3400-\u9fff]) (?=[\u3400-\u9fff，。？！])|(?<=[，。？！]) (?=[\u3400-\u9fff])","");
        }
        static byte[] Pixels(Bitmap image){
            var rect=new Rectangle(0,0,image.Width,image.Height);
            var data=image.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                byte[] bytes=new byte[checked(rect.Width*rect.Height*4)];
                for(int i=0;i<rect.Height;i++)Marshal.Copy(IntPtr.Add(data.Scan0,i*data.Stride),bytes,i*rect.Width*4,rect.Width*4);
                return bytes;
            }finally{image.UnlockBits(data);}
        }
        static string Enhanced(Bitmap crop,CancellationToken token){
            string dir=Path.Combine(Packs.Root,"ocr");
            if(crop.Width*(long)crop.Height>32000000)throw new InvalidDataException();
            using(var proc=Process.Start(new ProcessStartInfo(Path.Combine(dir,"ocr.exe")){
                UseShellExecute=false,WorkingDirectory=dir,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8
            }))
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
                timeout.CancelAfter(30000);
                using(timeout.Token.Register(()=>{try{proc.Kill();proc.WaitForExit(500);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}})){
                    using(var output=new BinaryWriter(proc.StandardInput.BaseStream)){
                        output.Write(crop.Width);output.Write(crop.Height);output.Write(Pixels(crop));
                    }
                    string result=proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit();
                    timeout.Token.ThrowIfCancellationRequested();
                    if(proc.ExitCode!=0)throw new IOException();
                    return result;
                }
            }
        }
        static string SystemRead(Bitmap crop,CancellationToken token){
            var en=OcrEngine.TryCreateFromLanguage(new Language("en-US"));
            var zh=OcrEngine.TryCreateFromLanguage(new Language("zh-Hans-CN"));
            if(en==null && zh==null)throw new NotSupportedException();
            double scale=Math.Min(2.0,(OcrEngine.MaxImageDimension-32.0)/Math.Max(crop.Width,crop.Height));
            int w=Math.Max(1,(int)(crop.Width*scale)),h=Math.Max(1,(int)(crop.Height*scale));
            using(var resized=new Bitmap(w+32,h+32,PixelFormat.Format32bppArgb))
            using(var stream=new Windows.Storage.Streams.DataWriter()){
                using(var g=Graphics.FromImage(resized)){
                    g.Clear(crop.GetPixel(0,0));g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    g.DrawImage(crop,16,16,w,h);
                }
                stream.WriteBytes(Pixels(resized));
                using(var bitmap=SoftwareBitmap.CreateCopyFromBuffer(stream.DetachBuffer(),BitmapPixelFormat.Bgra8,w+32,h+32,BitmapAlphaMode.Ignore)){
                    string chinese=zh==null?"":Recognize(zh,bitmap,token);
                    if(en==null || Regex.IsMatch(chinese,@"[\u3400-\u9fff]"))return chinese;
                    var english=Recognize(en,bitmap,token);
                    return english.Length>0?english:chinese;
                }
            }
        }
        static string Recognize(OcrEngine engine,SoftwareBitmap bitmap,CancellationToken token){
            token.ThrowIfCancellationRequested();
            var read=engine.RecognizeAsync(bitmap);
            var ready=new TaskCompletionSource<bool>();
            read.Completed=(operation,state)=>ready.TrySetResult(true);
            if(!ready.Task.Wait(TimeSpan.FromSeconds(12))){read.Cancel();throw new TimeoutException();}
            token.ThrowIfCancellationRequested();
            return String.Join(" ",read.GetResults().Lines.Select(line=>line.Text));
        }
    }
}
