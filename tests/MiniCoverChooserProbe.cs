using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

sealed partial class WindowProbe
{
    // --icon-packs-probe --mini-cover-chooser-probe [--max-scale]
    int MiniCoverChooser()
    {
        Settings.CustomCoverPath="";
        Settings.Glass=false;
        var views=(System.Collections.IDictionary)Field("_views").GetValue(window)!;
        Type viewType=Field("_view").FieldType;
        FrameworkElement View(string name)=>(FrameworkElement)views[Enum.Parse(viewType,name)]!;
        void Navigate(string from,string buttonText,string dest)
        {
            Method("MorphTo").Invoke(window,[Enum.Parse(viewType,from)]);
            RenderFor(550);
            var button=PackDescendants<Button>(View(from)).FirstOrDefault(b=>PackDescendants<TextBlock>(b).Any(x=>x.Text==buttonText));
            if(button==null||!button.IsEnabled)throw new Exception("Unavailable: "+buttonText);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RenderFor(550);
            if(Field("_view").GetValue(window)?.ToString()!=dest)throw new Exception("Didn't reach "+dest);
        }
        Navigate("Settings","Мини-островок","MiniSettings");
        var mini=window.MiniSettingsView;
        if(mini.FindName("PickCustomCover")!=null || mini.FindName("CoverModes")!=null ||
           mini.FindName("MiniTimeStrip")==null || mini.Height!=244)throw new Exception("Cover stays out of Mini; clock intact");
        Navigate("Menu","Оформление","Look");
        var page=window.LookView;
        var collapse=(DelayedAction)Field("_collapseTimeout").GetValue(window)!;
        collapse.Cancel();
        if(page.Parent is Panel panel) panel.Children.Remove(page);
        else if(page.Parent is ContentControl owner) owner.Content=null;
        else if(page.Parent is Decorator decorator) decorator.Child=null;
        double scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.30:1;
        page.Visibility=Visibility.Visible;page.Opacity=1;page.RenderTransform=Transform.Identity;
        var board=new Border{Child=page,Width=page.Width,MinHeight=page.MinHeight,
            CornerRadius=new CornerRadius(34),Background=new SolidColorBrush(Color.FromRgb(32,32,36)),
            LayoutTransform=new ScaleTransform(scale,scale)};
        var host=new Window{Content=board,Width=page.Width*scale,SizeToContent=SizeToContent.Height,Resources=window.Resources,
            FontFamily=window.FontFamily,Foreground=Brushes.White,Left=SystemParameters.VirtualScreenLeft-5000,Top=SystemParameters.VirtualScreenTop-5000,
            WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize};
        string dir=Directory.CreateTempSubdirectory("MiniCoverFixture-").FullName;
        int n=3,calls=0;
        T E<T>(string name) where T:FrameworkElement=>(T)page.FindName(name);
        void Check(bool yes,string what){if(!yes)throw new Exception("Appearance cover: "+what);n++;}
        void Invoke(Button button){ ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();RenderFor(35);collapse.Cancel(); }
        void Wait(Func<bool> ok,string label){for(int i=0;i<60&&!ok();i++)RenderFor(30);Check(ok(),label);}
        Rect Bounds(FrameworkElement el)=>el.TransformToAncestor(page).TransformBounds(new Rect(el.RenderSize));
        string ImageFile(string file,Color color)
        {
            string path=Path.Combine(dir,file);
            const int side=64;
            var sz=new Rect(0,0,side,side);
            var draw=new DrawingVisual();
            using(var dc=draw.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.Multiply(color,.55f)),null,sz);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(237,182,156)),null,new Point(44,23),10,10);
                var landscape=new StreamGeometry();
                using(var geo=landscape.Open())
                {
                    geo.BeginFigure(new Point(0,53),true,true);
                    geo.PolyLineTo([new Point(19,31),new Point(32,46),new Point(44,36),new Point(64,58),new Point(64,64),new Point(0,64)],true,false);
                }
                dc.DrawGeometry(new SolidColorBrush(color),null,landscape);
            }
            var image=new RenderTargetBitmap(side,side,96,96,PixelFormats.Pbgra32);
            image.Render(draw);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using var fs=File.Create(path);png.Save(fs);return path;
        }

        try
        {
            host.Show();RenderFor(100);
            var modes=E<Segments>("CoverModes");
            var choose=E<Button>("PickCustomCover"); var remove=E<Button>("RemoveCustomCover");
            var rows=E<RowList>("LookRows");
            var coverRow=E<FrameworkElement>("CoverActionRow");
            var iconPacks=E<Button>("OpenIconPacks");
            Check(ReferenceEquals(rows.Children[^1],coverRow)&&Bounds(coverRow).Top>page.ActualHeight&&
                Math.Abs(VisualTreeHelper.GetOffset(iconPacks).Y+iconPacks.ActualHeight-VisualTreeHelper.GetOffset(coverRow).Y)<=1,
                "cover is the last appearance row, immediately after icon packs");
            for(int i=0;i<9;i++)
                window.Root.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-120) {RoutedEvent=Mouse.MouseWheelEvent});
            Wait(()=>Bounds(coverRow).Top>=0&&Bounds(coverRow).Bottom<=page.ActualHeight-3,
                "normal wheel scrolling reveals the complete cover row at the bottom of Appearance");
            Check(ReferenceEquals(RowList.GetHoverButton(coverRow),choose),"cover frame is a single hover row, independent actions remain inside");
            var hoverApply=typeof(RowList).GetMethod("ApplyHover",BindingFlags.Instance|BindingFlags.NonPublic)!;
            var hoverAdvance=typeof(RowList).GetMethod("Advance",BindingFlags.Instance|BindingFlags.NonPublic)!;
            var shape=(RectangleGeometry)typeof(RowList).GetField("_shape",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(rows)!;
            var fill=(SolidColorBrush)typeof(RowList).GetField("_fill",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(rows)!;
            void Animate(FrameworkElement? to,int frames)
            {
                hoverApply.Invoke(rows,[to]);
                for(int i=0;i<frames;i++)hoverAdvance.Invoke(rows,[1.0/60]);
            }
            Animate(iconPacks,40);
            Animate(coverRow,4);
            Check(fill.Opacity>=.11,"native row highlight stays lit between neighboring rows");
            Animate(coverRow,40);
            Check(Math.Abs(shape.Rect.Width-rows.ActualWidth)<2,"native hover bounds cover the whole row");
            Animate(null,65);
            Check(fill.Opacity<.01,"highlight disappears on leaving");
            var placeholder=E<FrameworkElement>("CoverPlaceholder");
            var cluster=E<FrameworkElement>("CoverCluster");
            var sample=E<Border>("CoverSample");
            var emptyMode=E<Button>("CoverFallbackButton");
            var alwaysMode=E<Button>("CoverAlwaysButton");
            Check(new[]{"MiniCoverDisclosure","MiniCoverActions","MiniCoverChevron"}.All(x=>page.FindName(x)==null),
                "no disclosure, arrow or separate actions survive");
            Check(modes.Labels=="Запасная|Всегда","native modes are labelled as in the visual scheme");
            var caption=E<Button>("CoverLabel");
            var glyph=E<FrameworkElement>("CoverRemoveGlyph");
            var badgeScale=(ScaleTransform)glyph.RenderTransform;
            bool ClocksCleared()=>!remove.HasAnimatedProperties&&!badgeScale.HasAnimatedProperties;
            bool animated=SystemParameters.ClientAreaAnimation&&!Settings.GameMode;
            Check((string)caption.Content=="Обложка","label is a native readably named button");
            bool Hits(FrameworkElement el,Point point)=>page.InputHitTest(point) is Visual target &&
                (ReferenceEquals(target,el)||el.IsAncestorOf(target));
            Point At(FrameworkElement el,double x=.5,double y=.5)
            {
                Rect rect=Bounds(el);return new(rect.Left+rect.Width*x,rect.Top+rect.Height*y);
            }
            foreach(double width in new[]{352d,300d,338d,352d})
            {
                rows.Width=width-20;page.Width=width;board.Width=width;host.Width=width*scale;host.UpdateLayout();
                Check(Bounds(choose).Right<Bounds(caption).Left&&Bounds(caption).Right<Bounds(modes).Left&&
                    Math.Abs(At(choose).Y-At(modes).Y)<3&&Math.Abs(Bounds(modes).Right-(Bounds(coverRow).Right-12))<1.1,
                    $"plus/thumbnail, caption and segments share a single aligned row at {width}: thumb={Bounds(choose)} label={Bounds(caption)}/{caption.DesiredSize} segments={Bounds(modes)}");
                Check(Bounds(choose).Width>=25&&Bounds(emptyMode).Width>=55&&Bounds(alwaysMode).Width>=55&&
                    Bounds(modes).Bottom<=page.ActualHeight-3&&Bounds(coverRow).Bottom<=page.ActualHeight,
                    "click targets comfortably fit, row does not clip at "+width);
                Check(Hits(choose,At(choose))&&Hits(caption,At(caption))&&Hits(emptyMode,At(emptyMode))&&Hits(alwaysMode,At(alwaysMode)),
                    "the four independent hit areas are clickable at "+width);
            }

            var mouseKey=(DependencyPropertyKey)typeof(UIElement).GetField("IsMouseOverPropertyKey",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            var keyboardKey=(DependencyPropertyKey)typeof(UIElement).GetField("IsKeyboardFocusWithinPropertyKey",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            // Drive the same WPF dependency properties used by the template without moving the system cursor or focus.
            void Simulate(DependencyPropertyKey key,bool enabled,int step=195)
            {
                if(enabled)cluster.SetValue(key,true);
                else cluster.ClearValue(key);
                if(key==mouseKey)cluster.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount) {RoutedEvent=enabled?Mouse.MouseEnterEvent:Mouse.MouseLeaveEvent});
                else page.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(page),Environment.TickCount,Key.Tab)
                    {RoutedEvent=Keyboard.PreviewKeyDownEvent});
                if(step>0)RenderFor(step);
            }
            var picked=typeof(Segments).GetField("_picked",BindingFlags.Instance|BindingFlags.NonPublic)!;
            int Picked()=>(int)picked.GetValue(modes)!;
            bool Mode(bool replace)=>Settings.ReplaceCover==replace&&Picked()==(replace?1:0)&&modes.Opacity==1;
            bool Saved(bool replace)
            {
                using var settings=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey);
                return settings?.GetValue(nameof(Settings.ReplaceCover)) is int saved&&saved==(replace?1:0);
            }
            double initialHeight=page.ActualHeight;
            Check(placeholder.IsVisible&&!remove.IsVisible&&Mode(false)&&emptyMode.IsEnabled&&alwaysMode.IsEnabled&&
                PackDescendants<Viewbox>(placeholder).Count()==1,"empty state shows a photo picker glyph and an active fallback mode");
            Simulate(mouseKey,true);
            Check(!remove.IsVisible,"hovering an empty thumbnail cannot show the close badge");
            Simulate(mouseKey,false);

            string? outdir=Environment.GetEnvironmentVariable("DYNAMICISLAND_MINI_PREVIEW");
            var snapshots=new List<(string Name,BitmapSource Image)>();
            void Snapshot(string caption,bool standalone=false)
            {
                if(string.IsNullOrEmpty(outdir))return;
                RenderFor(430);
                int w=(int)Math.Ceiling(board.ActualWidth*scale),h=(int)Math.Ceiling(board.ActualHeight*scale);
                var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
                bmp.Render(board);
                int left=(int)Math.Floor(Bounds(coverRow).Left*scale);
                int top=(int)Math.Floor(Bounds(coverRow).Top*scale)-3;
                int width=Math.Min(w-left,(int)Math.Ceiling(Bounds(coverRow).Width*scale));
                int height=Math.Min(h-top,(int)Math.Ceiling(Bounds(coverRow).Height*scale)+6);
                var rowImage=new CroppedBitmap(bmp,new Int32Rect(left,top,width,height));
                if(standalone)
                {
                    Directory.CreateDirectory(outdir);
                    var preview=new PngBitmapEncoder();preview.Frames.Add(BitmapFrame.Create(rowImage));
                    using var rowFile=File.Create(Path.Combine(outdir,$"Appearance-Cover-Empty-Always-{Math.Round(scale*100)}.png"));
                    preview.Save(rowFile);
                    return;
                }
                snapshots.Add((caption,rowImage));
                if(snapshots.Count==3)
                {
                    Directory.CreateDirectory(outdir);
                    int inset=22, gap=26, rowHeight=height+gap*2;
                    var sheet=new DrawingVisual();
                    using(var dc=sheet.RenderOpen())
                    {
                        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(23,23,26)),null,new Rect(0,0,width+inset*2,rowHeight*3+12));
                        for(int i=0;i<snapshots.Count;i++)
                        {
                            var (title,photo)=snapshots[i];
                            int y=12+i*rowHeight;
                            var label=new FormattedText(title,System.Globalization.CultureInfo.GetCultureInfo("ru-RU"),FlowDirection.LeftToRight,
                                new Typeface("Segoe UI"),13,Brushes.Gainsboro,1);
                            dc.DrawText(label,new Point(inset,y));
                            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(32,32,36)),null,
                                new Rect(inset,y+gap,width,height),12,12);
                            dc.DrawImage(photo,new Rect(inset,y+gap,width,height));
                        }
                    }
                    var pngImage=new RenderTargetBitmap(width+inset*2,rowHeight*3+12,96,96,PixelFormats.Pbgra32);
                    pngImage.Render(sheet);
                    var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(pngImage));
                    using var fs=File.Create(Path.Combine(outdir,$"Appearance-Cover-Scheme-{Math.Round(scale*100)}.png"));enc.Save(fs);
                    var panel=new PngBitmapEncoder();panel.Frames.Add(BitmapFrame.Create(bmp));
                    using var full=File.Create(Path.Combine(outdir,$"Appearance-Cover-Panel-{Math.Round(scale*100)}.png"));panel.Save(full);
                }
            }
            Check(ClocksCleared()&&!remove.IsHitTestVisible&&!remove.IsEnabled,"initially hidden badge has no hit target or animation");
            Snapshot("Обложка не выбрана · «Запасная»");
            string original=ImageFile("первая.png",Colors.MediumVioletRed),newfile=ImageFile("другая обложка с длинным именем.png",Colors.SeaGreen);
            var paths=new Queue<string?>(new string?[]{null,null,original,null,null,newfile});
            window.ChooseCustomCoverFile=_=>{calls++;return paths.Dequeue();};
            Invoke(alwaysMode);
            Check(calls==0&&Settings.CustomCoverPath.Length==0&&Mode(true)&&Saved(true),
                "always without art selects and immediately persists; no picker");
            Snapshot("Обложка не выбрана · «Всегда»",standalone:true);
            Invoke(emptyMode);
            Check(calls==0&&Settings.CustomCoverPath.Length==0&&Mode(false)&&Saved(false),
                "fallback without art selects and immediately persists; no picker");
            Invoke(alwaysMode);
            Invoke(caption);
            Check(calls==1&&Settings.CustomCoverPath.Length==0&&Mode(true)&&Saved(true),
                "empty label opens chooser; cancel preserves empty artwork and chosen always mode");
            Invoke(choose);
            Check(calls==2&&Settings.CustomCoverPath.Length==0&&Mode(true)&&Saved(true),
                "empty thumbnail opens chooser; cancel preserves empty artwork and chosen always mode");
            Invoke(choose);
            Wait(()=>Settings.CustomCoverPath==original&&!placeholder.IsVisible&&sample.Background is ImageBrush&&Mode(true)&&Saved(true),
                "successful chooser selection from thumbnail keeps the mode selected before artwork");
            Check(calls==3&&!remove.IsVisible&&Math.Abs(page.ActualHeight-initialHeight)<1,
                "one row gains a thumbnail without disclosure or a height change");

            var oldImage=((ImageBrush)sample.Background).ImageSource;
            Invoke(choose);
            Check(calls==4&&Settings.CustomCoverPath==original&&ReferenceEquals(oldImage,((ImageBrush)sample.Background).ImageSource),
                "canceling change on thumbnail keeps original path and picture");
            Invoke(caption);
            Check(calls==5&&Settings.CustomCoverPath==original&&Mode(true)&&ReferenceEquals(oldImage,((ImageBrush)sample.Background).ImageSource),
                "canceling change on the label keeps original path, picture and mode");
            Invoke(caption);
            Wait(()=>Settings.CustomCoverPath==newfile&&!ReferenceEquals(oldImage,(sample.Background as ImageBrush)?.ImageSource)&&Mode(true),
                "clicking label successfully replaces picture in place and retains previously chosen mode");
            Invoke(emptyMode);
            Wait(()=>Mode(false)&&Saved(false),"fallback with art also persists without opening chooser");
            Animate(null,65);
            Snapshot("Обложка выбрана · «Запасная»");
            Invoke(alwaysMode);
            Check(calls==6&&Mode(true)&&Saved(true),"always with art also persists without opening chooser");
            Check(!remove.IsVisible,"other rows cannot reveal the badge");
            Simulate(mouseKey,true,0);
            Check(remove.IsVisible&&remove.IsHitTestVisible&&(!animated||(remove.HasAnimatedProperties&&badgeScale.HasAnimatedProperties)),
                $"enter animates visibility and scale from a visible, clickable start; over={cluster.IsMouseOver} visible={remove.IsVisible} hit={remove.IsHitTestVisible} opacity={remove.Opacity} scale={badgeScale.ScaleX} animation={remove.HasAnimatedProperties}/{badgeScale.HasAnimatedProperties}");
            Wait(()=>ClocksCleared()&&remove.Opacity==1&&badgeScale.ScaleX==1,"entrance settles and releases animation clocks");
            Check(remove.IsVisible&&Hits(remove,At(remove))&&Hits(choose,At(choose,.24,.68)),
                "hover reveals a hit-testable badge without covering the thumbnail chooser");
            Animate(coverRow,30);
            Snapshot("Курсор на миниатюре · «Всегда»");
            var pressKey=(DependencyPropertyKey)typeof(ButtonBase).GetField("IsPressedPropertyKey",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            remove.SetValue(pressKey,true);
            Check(PackDescendants<System.Windows.Shapes.Ellipse>(glyph).Last().Opacity>=.18,"native press state gives visible feedback");
            remove.ClearValue(pressKey);
            Simulate(mouseKey,false,30);
            Check(!remove.IsHitTestVisible&&!remove.IsEnabled&&!Hits(remove,At(remove))&&(!animated||remove.Opacity>0),
                "leaving thumbnail disables click immediately while exit fades");
            Simulate(mouseKey,true,45);
            Wait(()=>remove.IsVisible&&remove.IsHitTestVisible&&remove.Opacity==1&&ClocksCleared(),"re-entering mid-fade safely reverses old transition");
            Simulate(mouseKey,false);
            Check(!remove.IsVisible&&ClocksCleared(),"steady hidden badge is collapsed with no animation clocks");
            Simulate(keyboardKey,true);
            Check(remove.IsVisible&&remove.Focusable&&choose.Focusable&&emptyMode.Focusable&&alwaysMode.Focusable&&
                new ButtonAutomationPeer(remove).GetName().Length>0,
                "keyboard focus within thumbnail reveals an accessible remove control");
            cluster.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left)
                {RoutedEvent=Mouse.PreviewMouseDownEvent});
            Wait(()=>!remove.IsVisible,"mouse-origin focus alone cannot leave the badge stuck after exiting the thumbnail");
            page.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(page),Environment.TickCount,Key.Tab)
                {RoutedEvent=Keyboard.PreviewKeyDownEvent});
            RenderFor(35);
            Check(remove.IsVisible,"keyboard input reveals badge again when focus remains in thumbnail cluster");
            page.Visibility=Visibility.Collapsed;
            Check(!remove.IsVisible&&ClocksCleared()&&!remove.IsHitTestVisible,"leaving appearance cancels active animation");
            page.Visibility=Visibility.Visible;
            Wait(()=>remove.IsVisible&&ClocksCleared(),"re-entering appearance is stable");
            Invoke(remove);
            Wait(()=>Settings.CustomCoverPath.Length==0&&placeholder.IsVisible&&!remove.IsVisible&&Mode(true)&&Saved(true),
                "X clears only custom artwork, restores the photo picker glyph, and retains the selected always mode");
            Simulate(keyboardKey,false);
            Check(calls==6&&Settings.ReplaceCover&&File.Exists(newfile)&&File.Exists(original)&&Math.Abs(page.ActualHeight-initialHeight)<1,
                "remove never opens a picker, deletes no original files and retains mode and height");
            page.Visibility=Visibility.Collapsed;RenderFor(30);page.Visibility=Visibility.Visible;RenderFor(40);
            Check(placeholder.IsVisible&&!remove.IsVisible&&Mode(true)&&Saved(true),"reopening remembers mode even without artwork");
            Invoke(emptyMode);
            Check(calls==6&&Mode(false)&&Saved(false)&&Settings.CustomCoverPath.Length==0,
                "fallback still changes without reopening chooser after removal");

            Console.WriteLine($"PASS {n} Appearance cover assertions {scale:P0}; isolated real WPF controls, injected file selection/cancel, no desktop or media service.");
            return 0;
        }
        finally
        {
            Method("StopCustomCover").Invoke(window,null);
            host.Close();
            foreach(string path in Directory.EnumerateFiles(dir))File.Delete(path);
            Directory.Delete(dir,false);
        }
    }
}
