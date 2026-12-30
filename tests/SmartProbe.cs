using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

sealed partial class WindowProbe
{
    // A silent test process owns the only session we modify. No endpoint volume writes.
    void SilentSessionProbe()
    {
        using var pcm = new MemoryStream();
        using var writer = new BinaryWriter(pcm);
        writer.Write("RIFF"u8); writer.Write(16036); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1);
        writer.Write(8000); writer.Write(16000); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(16000); writer.Write(new byte[16000]);
        pcm.Position=0;
        using var player = new System.Media.SoundPlayer(pcm);
        player.PlayLooping();
        RenderFor(400);
        using var audio = new AudioService();
        int Level() => AudioService.ApplicationChannels().Single(c=>c.ProcessId==Environment.ProcessId).Percent;
        string source = Path.GetFileName(Environment.ProcessPath)!;
        if (!SourceApp.OwnsProcess(source,(uint)Environment.ProcessId) || !source.StartsWith("DynamicIsland.Lyrics.Tests"))
            throw new Exception("Test process expected");
        int before=Level();
        if (before<=2 || !audio.TryGetVolume(out var master,out var muted)) throw new Exception("No test audio output");
        void Fade(string name,int step)
        {
            var task=audio.FadeSourceAsync(name,step);
            RenderFor(800);
            if (!task.IsCompletedSuccessfully) throw new Exception("Fade did not finish");
        }
        Fade(source,2);
        int middle=Level();
        Fade("",0);
        if (!audio.TryGetVolume(out var after,out var mute) || muted!=mute || master!=after ||
            Level()!=before || Math.Abs(middle-before/2d)>1) throw new Exception($"Audio mismatch {before}/{middle}/{Level()}");
        Console.WriteLine($"OK audio session {before} -> {middle} -> {Level()}, endpoint unchanged");
    }

    void SmartProbe(Action<string> report)
    {
        void Need(bool condition, string what)
        {
            if (!condition) throw new Exception(what);
            Console.WriteLine("OK " + what);
        }
        void Go(string name)
        {
            Method("MorphTo").Invoke(window, [Enum.Parse(Field("_view").FieldType, name)]);
            RenderFor(620);
            report(name);
        }
        void Icons()
        {
            if (!Environment.GetCommandLineArgs().Contains("--smart-shots")) return;
            var kinds = new (string Label, Glyph Kind)[] {
                ("Папка", Glyph.Folder), ("Полка", Glyph.Tray), ("Вывод", Glyph.Headphones),
                ("Звук", Glyph.Mid), ("OBS", Glyph.Vpn), ("Музыка", Glyph.Note), ("Заряд", Glyph.Battery) };
            var sheet = new DrawingVisual();
            using (var dc = sheet.RenderOpen())
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(16,17,19)),null,new Rect(0,0,656,246),24,24);
                void Text(string s, double x, double y, double size, Brush color, bool center=false)
                {
                    var text = new FormattedText(s,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                        new Typeface(window.FontFamily,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),size,color,2);
                    dc.DrawText(text,new Point(x-(center?text.Width/2:0),y));
                }
                Text("Наборы иконок",22,20,16,Brushes.White);
                for (int i=0;i<kinds.Length;i++) Text(kinds[i].Label,188+i*71,24,12,Brushes.LightGray,true);
                string[] labels = ["Dynamic Island", "Animated Island", "PuffyPack"];
                foreach (var pack in Enum.GetValues<IslandIconPack>())
                {
                    int y=54+(int)pack*60;
                    dc.DrawRoundedRectangle(Brushes.Black,null,new Rect(12,y,632,53),17,17);
                    Text(labels[(int)pack],24,y+18,14,Brushes.White);
                    for (int i=0;i<kinds.Length;i++)
                    {
                        var icon = new Icon { Kind=kinds[i].Kind, OriginalStill=true, Fill=Brushes.White };
                        IconPackTheme.SetPack(icon,pack);
                        icon.Measure(new Size(24,24));
                        icon.Arrange(new Rect(0,0,24,24));
                        var image = new RenderTargetBitmap(48,48,192,192,PixelFormats.Pbgra32);
                        image.Render(icon);
                        byte[] pixels = new byte[48*48*4];
                        image.CopyPixels(pixels,192,0);
                        if (!pixels.Any(v=>v>0)) throw new Exception($"Missing {pack} {kinds[i].Label}");
                        dc.DrawImage(image,new Rect(176+i*71,y+14,24,24));
                    }
                }
            }
            var result = new RenderTargetBitmap(1312,492,192,192,PixelFormats.Pbgra32);
            result.Render(sheet);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(result));
            using var file = File.Create("out/smart-icons.png");
            encoder.Save(file);
        }
        void Shot(string name)
        {
            if (!Environment.GetCommandLineArgs().Contains("--smart-shots")) return;
            var pill = window.Pill;
            Rect box = pill.Clip.Bounds;
            var brush = new VisualBrush((Visual)VisualTreeHelper.GetParent(pill)) { ViewboxUnits=BrushMappingMode.Absolute, Viewbox=box, Stretch=Stretch.Fill };
            var visual = new DrawingVisual();
            using (var ctx = visual.RenderOpen()) ctx.DrawRectangle(brush,null,new Rect(box.Size));
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(box.Width*2),(int)Math.Ceiling(box.Height*2),192,192,PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory("out");
            using var file = File.Create($"out/smart-{name}.png");
            encoder.Save(file);
        }
        if (!AppProfile.Comparison) throw new Exception("Test profile required");
        string dir = Directory.CreateTempSubdirectory("IslandSmart-").FullName;
        string path = Path.Combine(dir,"Презентация проекта.pdf");
        var shelf=(Shelf)Field("_shelf").GetValue(window)!;
        bool oldShelf = Settings.ShelfEnabled, oldPrivacy = Settings.Privacy, oldReady = Settings.ReadyShelf, oldAlerts = Settings.Alerts;
        var mode = Settings.Mode;
        try
        {
            Settings.Mode=IslandMode.Normal;
            Settings.Privacy=false;
            Settings.ShelfEnabled=Settings.ReadyShelf=Settings.Alerts=true;
            if (Environment.GetCommandLineArgs().Contains("--silent-session")) SilentSessionProbe();
            Method("StartSmartFeatures").Invoke(window,null);
            Go("Actions");
            Shot("actions");
            Icons();
            var list=(RowList)window.ActionsView.Children[0];
            list.Children.OfType<Button>().Single(b=>b.Tag as string=="Smart").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RenderFor(700);
            Need(Field("_view").GetValue(window)?.ToString()=="Smart","Smart settings open");
            Shot("settings");
            report("Smart");
            Go("RecordSet");
            Shot("obs");
            Go("RecordBig");
            Shot("active");
            Go("Idle");
            Method("SelectPanel").Invoke(window,[Enum.Parse(Field("_panel").FieldType,"None")]);
            using var service = new ActivityService();
            int completed = 0;
            service.Completed += p => {
                Interlocked.Increment(ref completed);
                window.Dispatcher.InvokeAsync(()=>Method("DownloadReady").Invoke(window,[p]));
            };
            typeof(ActivityService).GetMethod("Watch",Flags)!.Invoke(service,[dir]);
            File.WriteAllText(path+".crdownload","sample");
            File.Move(path+".crdownload",path);
            RenderFor(900);
            Need(completed==1 && window.DownloadActions.IsVisible && window.NoticeText.Text==Path.GetFileName(path),"Rename shows two actions");
            Shot("download");
            Method("DownloadReady").Invoke(window,[path]);
            var obs=(ObsService)Field("_obs").GetValue(window)!;
            Settings.Privacy=true;
            void Record(string state) => typeof(ObsService).GetMethod("OnRecordState",Flags)!.Invoke(obs,[state,null]);
            Record("OBS_WEBSOCKET_OUTPUT_STARTING");
            Need(window.NoticeText.Text=="Имя файла скрыто" && window.PrivateCaption.Visibility==Visibility.Visible,"OBS protects current notice and music");
            Need((bool)Method("PausedNotice").Invoke(window,["Messages"])!,"Private messages suppressed");
            window.DownloadActions.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RenderFor(800);
            Need(shelf.Items.Count(i=>i.Path==path)==1 && window.ShelfTiles.Visibility==Visibility.Hidden,"Shelf receives exactly one private file");
            Record("OBS_WEBSOCKET_OUTPUT_STOPPED");
            Need(window.ShelfTiles.Visibility==Visibility.Visible && window.PrivateCaption.Visibility!=Visibility.Visible,"OBS restores shelf and music");
            Need(window.ShelfMove.X < 0 || shelf.Items.Count < 6, "Shelf scrolls to the new file");
            var streamEvent = typeof(ObsService).GetMethod("OnEvent",Flags)!;
            void Stream(string state)
            {
                var data = System.Text.Json.JsonSerializer.SerializeToElement(new { outputState = state });
                streamEvent.Invoke(obs,["StreamStateChanged",data]);
            }
            Stream("OBS_WEBSOCKET_OUTPUT_STARTED");
            Need(window.PrivateCaption.Visibility==Visibility.Visible, "Streaming activates privacy");
            Stream("OBS_WEBSOCKET_OUTPUT_STOPPED");
            Need(window.PrivateCaption.Visibility!=Visibility.Visible, "Stopping stream restores content");
            Go("Smart");
            Go("Actions");
        }
        finally
        {
            Settings.Privacy=oldPrivacy;
            Settings.ShelfEnabled=oldShelf;
            Settings.ReadyShelf=oldReady;
            Settings.Alerts=oldAlerts;
            Settings.Mode=mode;
            if (shelf.Items.FirstOrDefault(i=>i.Path==path) is { } item) shelf.Remove(item);
            File.Delete(path);
            File.Delete(path+".crdownload");
            Directory.Delete(dir);
        }
    }
}
