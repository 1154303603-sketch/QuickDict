using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickDict {
    sealed partial class Settings {
        readonly LookupShortcut lookupShortcut,ocrShortcut;
        bool editingOcr;
        Action<int> rebindShortcut;
        int CurrentBinding {get{return editingOcr?prefs.OcrKey:prefs.Shortcut;}}
        LookupShortcut BindingService {get{return editingOcr?ocrShortcut:lookupShortcut;}}
        TextBlock keyLabel,keyHint;
        Button keyStatus;
        Border statusDot;
        string shortcutHint;
        const string BusyHint="快捷键被占用";
        bool recording;
        // Only the current page owns the shortcut recorder. Both bindings use the
        // same conflict feedback and reserve the new key before releasing the old.
        StackPanel ShortcutEditor(bool ocr) {
            EndRecording();
            editingOcr=ocr;
            rebindShortcut=ChangeShortcut;
            var details=new StackPanel();
            keyLabel=UI.Text("",14,UI.Ink,true);
            keyLabel.HorizontalAlignment=HorizontalAlignment.Center;
            var keys=UI.Columns(66,36,-1,78);
            UI.Add(keys,UI.Text(ocr?"快捷键":"唤出查词",15));
            statusDot=UI.Box(Brushes.Transparent,5);
            statusDot.Width=statusDot.Height=10;
            keyStatus=UI.Button(statusDot,delegate {
                keyHint.Text=shortcutHint=BusyHint;
            },BusyHint,40);
            keyStatus.MouseEnter+=delegate {if(keyStatus.IsEnabled)keyHint.Text=BusyHint;};
            keyStatus.MouseLeave+=delegate {keyHint.Text=shortcutHint;};
            UI.Add(keys,keyStatus,1);
            UI.Add(keys,UI.Box(UI.Base,12,UI.Button(keyLabel,delegate {
                recording=!recording;
                RefreshShortcut(null);
            },ocr?"录制截图快捷键":"录制唤出快捷键")),2);
            var reset=UI.Text("恢复默认",13,UI.Muted);
            reset.HorizontalAlignment=HorizontalAlignment.Center;
            UI.Add(keys,UI.Button(reset,delegate {
                rebindShortcut(ocr?Preferences.OcrDefault:LookupShortcut.Initial);
            },ocr?"恢复默认截图快捷键":"恢复默认快捷键"),3);
            details.Children.Add(keys);
            keyHint=UI.Text("",13,UI.Muted);
            keyHint.Margin=new Thickness(0,10,0,0);
            keyHint.TextWrapping=TextWrapping.Wrap;keyHint.LineHeight=21;
            details.Children.Add(keyHint);
            RefreshShortcut(null);
            return details;
        }
        void RefreshShortcut(string error,int? rejected=null) {
            bool busy=rejected.HasValue || (BindingService!=null && !BindingService.Active);
            keyStatus.IsEnabled=busy;
            statusDot.Background=new SolidColorBrush(busy?Color.FromRgb(240,64,59):Color.FromRgb(40,185,93));
            System.Windows.Automation.AutomationProperties.SetName(keyStatus,busy?BusyHint:"快捷键已启用");
            keyLabel.Text=recording?"请按下快捷键…":LookupShortcut.Label(rejected??CurrentBinding);
            if(rejected.HasValue && BindingService!=null && BindingService.Active)
                error="组合键被占用，仍使用 "+LookupShortcut.Label(CurrentBinding)+"。";
            keyHint.Text=shortcutHint=error??(recording?"按下组合键即可保存，按 Esc 取消。":
                busy?
                "快捷键暂不可用，请点按组合键重新设置。":
                editingOcr?"":"仅在 QuickDict 运行时可用。点按组合键即可修改。");
            keyHint.Visibility=keyHint.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        }
        Canvas locationMap;
        Border locationBar,guideX,guideY;
        void AddLocationCard(StackPanel page) {
            page.Children.Add(Label("弹出位置"));
            var group=new StackPanel();
            var editor=new StackPanel();
            var mode=Segments(new[]{"悬浮窗位置","固定位置"},prefs.UseFixedLookup?1:0,delegate(int index) {
                if(!prefs.ShowOrb && index==0) return;
                EndRecording();
                prefs.FixedLookup=index==1;
                editor.Visibility=prefs.FixedLookup?Visibility.Visible:Visibility.Collapsed;
                if(prefs.FixedLookup) UI.Animate(editor,OpacityProperty,0,1,170);
                Save();
            },false,prefs.ShowOrb?-1:0);
            group.Children.Add(mode);
            if(!prefs.ShowOrb) group.Children.Add(LookupHint("悬浮按钮已隐藏，快捷键将从固定位置唤出查词窗口。"));
            var info=UI.Columns(-1,82);
            UI.Add(info,UI.Text("点按或拖动，靠近中线自动吸附",12,UI.Muted));
            var restore=UI.Text("恢复默认",13);
            restore.HorizontalAlignment=HorizontalAlignment.Center;
            UI.Add(info,UI.Button(restore,delegate {
                prefs.LookupX=Preferences.CenterX;prefs.LookupY=Preferences.UpperY;
                DrawLocation();Save();
            },"恢复默认位置",36),1);
            editor.Children.Add(info);
            locationMap=new Canvas {Height=142,Background=System.Windows.Media.Brushes.Transparent,Cursor=Cursors.Hand};
            guideX=UI.Box(UI.Muted,0);guideY=UI.Box(UI.Muted,0);
            guideX.Width=guideY.Height=1;
            locationMap.Children.Add(guideX);locationMap.Children.Add(guideY);
            locationBar=UI.Box(UI.Ink,9,UI.Icon(UI.Search,12,UI.Paper));
            locationBar.Width=82;locationBar.Height=18;
            locationMap.Children.Add(locationBar);
            locationMap.SizeChanged+=delegate {DrawLocation();};
            locationMap.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e) {
                EndRecording();
                if(locationMap.CaptureMouse()) MoveLocation(e.GetPosition(locationMap));
                e.Handled=true;
            };
            locationMap.MouseMove+=delegate(object sender,MouseEventArgs e) {
                if(locationMap.IsMouseCaptured) MoveLocation(e.GetPosition(locationMap));
            };
            locationMap.MouseLeftButtonUp+=delegate {
                if(locationMap.IsMouseCaptured) locationMap.ReleaseMouseCapture();
            };
            locationMap.LostMouseCapture+=delegate {Save();};
            Stylus.SetIsPressAndHoldEnabled(locationMap,false);
            Stylus.SetIsFlicksEnabled(locationMap,false);
            editor.Children.Add(UI.Box(UI.Base,12,locationMap));
            editor.Visibility=prefs.UseFixedLookup?Visibility.Visible:Visibility.Collapsed;
            group.Children.Add(editor);
            page.Children.Add(Card(group));
        }
        void MoveLocation(Point p) {
            prefs.LookupX=SnapCenter(p.X,Math.Max(1,locationMap.ActualWidth),prefs.LookupX);
            prefs.LookupY=SnapCenter(p.Y,locationMap.Height,prefs.LookupY);
            DrawLocation();
        }
        static int SnapCenter(double position,double span,int previous) {
            // A slightly wider release distance prevents jitter when dragging along a guide.
            if(Math.Abs(position-span/2)<=(previous==500?12:8)) return 500;
            return (int)Math.Round(1000*Placement.Clamp(position/span,0,1));
        }
        void DrawLocation() {
            var area=new Rect(0,0,locationMap.ActualWidth,locationMap.Height);
            if(area.Width<=0) return;
            Canvas.SetLeft(guideX,area.Width/2);guideX.Height=area.Height;
            Canvas.SetTop(guideY,area.Height/2);guideY.Width=area.Width;
            guideX.Opacity=prefs.LookupX==500?.83:.22;
            guideY.Opacity=prefs.LookupY==500?.83:.22;
            locationBar.Width=Math.Min(area.Width,Math.Max(38,area.Width*prefs.LookupWidth*prefs.Zoom/Math.Max(1,SystemParameters.WorkArea.Width)));
            Canvas.SetLeft(locationBar,Placement.Clamp(area.Width*prefs.LookupX/1000.0-locationBar.Width/2,0,area.Width-locationBar.Width));
            Canvas.SetTop(locationBar,Placement.Clamp(area.Height*prefs.LookupY/1000.0-9,0,area.Height-18));
        }
        bool SaveOcrShortcut(int value) {
            int old=prefs.OcrKey;
            prefs.OcrKey=value;
            if(prefs.Save())return true;
            prefs.OcrKey=old;
            return false;
        }
        void ChangeShortcut(int value) {
            Func<int,bool> save=editingOcr?(Func<int,bool>)SaveOcrShortcut:prefs.SaveShortcut;
            string error=BindingService==null?"快捷键服务不可用":BindingService.Apply(value,save);
            recording=false;
            if(error==null) feedback.Text="";
            RefreshShortcut(error,error==LookupShortcut.Conflict?(int?)value:null);
        }
        void EndRecording() {
            if(!recording) return;
            recording=false;RefreshShortcut(null);
        }
        public bool FinishCurrentShortcut(int pressed) {
            if(!recording) return false;
            recording=false;
            if(pressed==CurrentBinding)RefreshShortcut(null);
            else RefreshShortcut(LookupShortcut.Conflict,pressed);
            return true;
        }
        void CaptureShortcut(KeyEventArgs e) {
            e.Handled=true;
            if(e.IsRepeat) return;
            var key=e.Key==Key.System?e.SystemKey:e.Key==Key.ImeProcessed?e.ImeProcessedKey:e.Key;
            if(key==Key.Escape) {EndRecording();return;}
            if(key==Key.LeftCtrl || key==Key.RightCtrl || key==Key.LeftShift || key==Key.RightShift ||
                key==Key.LeftAlt || key==Key.RightAlt || key==Key.LWin || key==Key.RWin) return;
            int value=LookupShortcut.Enabled|((int)Keyboard.Modifiers<<8)|KeyInterop.VirtualKeyFromKey(key);
            if(!LookupShortcut.Valid(value)) {
                RefreshShortcut("请按 Ctrl、Alt 或 Win 加字母或数字，也可单独按 F1 至 F11。按 Esc 取消。");
                return;
            }
            rebindShortcut(value);
        }
    }
}
