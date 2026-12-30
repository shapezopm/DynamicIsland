using DynamicIsland;
using Microsoft.Win32;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class HolidayProbe
{
    static int CheckSeasonEdit(string[] args)
    {
        bool fresh=args.Contains("--fresh"), skip=args.Contains("--skip"), preview=args.Contains("--preview"), hidden=args.Contains("--hidden");
        if(!fresh)
        {
            using var seed=Registry.CurrentUser.CreateSubKey(AppProfile.SettingsKey);
            seed.SetValue("UiLanguage","ru");
            seed.SetValue("Welcome2026Setup",WelcomePolicy.Complete);
            if(preview)seed.SetValue("GuideDraft1","existing draft that a rehearsal must not overwrite");
        }
        Settings.InitializeWelcome();
        Settings.Weather=true;
        var window=new MainWindow { IsolatedVisualProbe=true, SeasonAudioEnabled=false,
            ShowActivated=false, Topmost=false, WindowStartupLocation=WindowStartupLocation.Manual,
            Left=SystemParameters.VirtualScreenLeft-4096, Top=SystemParameters.VirtualScreenTop-4096 };
        var type=typeof(MainWindow);
        MethodInfo M(string name)=>type.GetMethod(name,Private)!;
        FieldInfo F(string name)=>type.GetField(name,Private)!;
        object? Call(string name,params object?[] values)=>M(name).Invoke(window,values);
        void Set(string name,object value)=>F(name).SetValue(window,value);
        object? Get(string name)=>F(name).GetValue(window);
        void Panel(string name)=>Call("ShowPanel",Enum.Parse(F("_panel").FieldType,name));
        string View()=>Get("_view")!.ToString()!;
        FrameworkElement Page(string name)=>(FrameworkElement)((IDictionary)Get("_views")!)[Enum.Parse(F("_view").FieldType,name)]!;
        T Part<T>(string page,string part) where T:FrameworkElement=>(T)Page(page).FindName(part);
        void Settle(int ms=700){ Pump(ms);window.UpdateLayout(); }
        void Wait(Func<bool> done,int timeout,string what)
        {
            var timer=Stopwatch.StartNew();
            while(!done()&&timer.ElapsedMilliseconds<timeout)Pump(35);
            Check(done(),what);
        }
        string outDir=Path.Combine(Environment.CurrentDirectory,"out","SeasonEdit",
            hidden?"public":preview?"preview":fresh?(skip?"fresh-skip":"fresh"):(skip?"legacy-skip":"legacy"));
        void Shot(string name)
        {
            Directory.CreateDirectory(outDir);
            var root=(FrameworkElement)window.Content;
            Rect clip=window.Pill.TransformToAncestor(root).TransformBounds(window.Pill.Clip.Bounds);
            clip.Inflate(12,10);
            int w=(int)Math.Ceiling(clip.Width),h=(int)Math.Ceiling(clip.Height);
            var brush=new VisualBrush(root){ ViewboxUnits=BrushMappingMode.Absolute,Viewbox=clip,
                ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,w,h),Stretch=Stretch.Fill,
                TileMode=TileMode.None,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top };
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())dc.DrawRectangle(brush,null,new Rect(0,0,w,h));
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            bmp.Render(visual);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var stream=File.Create(Path.Combine(outDir,name+".png"));encoder.Save(stream);
        }
        object? RegistryValue(string name)
        {
            using var profile=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey);
            return profile?.GetValue(name);
        }
        bool TempMovieExists()=>Directory.EnumerateFiles(Path.GetTempPath(),$"DynamicIsland.Season2027.{Environment.ProcessId}.*.mp4").Any();
        void Clean()=>Check(!TempMovieExists()&&Get("_nativeSeason")==null&&Get("_seasonCleanup")==null,
            "decoder, pending render and temp MP4 released");
        window.Loaded-=M("OnLoaded").CreateDelegate<RoutedEventHandler>(window);
        window.Root.Opacity=1;
        try
        {
            window.Show();Call("UpdateTargets");Call("StartShapeLoop");
            Settle();
            Check(!TempMovieExists()&&Get("_nativeSeason")==null,"ordinary start does not materialize or decode the movie");
            if(fresh)
            {
                Check(Settings.SeasonAuto&&Settings.NeedsWelcome&&Settings.UiLanguage=="en","fresh profile pending before the seasonal visit");
                Set("_guidePending",Settings.NeedsWelcome);Set("_seasonAutoPending",Settings.SeasonAuto);
                Call("PollSeasonQueue");
                Check(View()=="Season","fresh autostart opens the envelope, not the decoder");
            }
            else
            {
                Panel("Settings");Settle();
                var test=Part<Button>("Settings","SeasonPreviewRow");
                var gift=Part<Button>("Settings","SeasonGiftRow");
                Check(gift.IsVisible,"normal gift available without seeing any video");
                if(hidden)
                {
                    Check(!MainWindow.ShowSeasonPreviewButton&&test.Visibility==Visibility.Collapsed&&!test.IsEnabled,"test action disabled in ordinary release");
                    Click(test);
                    Check(View()=="Settings"&&!TempMovieExists(),"hidden action cannot open playback");
                    return 0;
                }
                if(MainWindow.ShowSeasonPreviewButton)
                    Check(test.IsVisible&&test.IsEnabled,"test row shown next to the normal gift in opted-in build");
                else
                    Check(!preview&&!test.IsVisible&&!test.IsEnabled,"test row disabled in public release, ordinary gift remains usable");
                if(preview)
                {
                    Shot("01-settings");
                    Click(test);
                    var ticket=Get("_seasonVisit");
                    Click(test);
                    Check(View()=="Season"&&Equals(ticket,Get("_seasonVisit"))&&Get("_nativeSeason")!=null &&
                        Part<SeasonEnvelope>("Season","Envelope").Visibility==Visibility.Collapsed,"rapid test button click starts one decoder directly");
                    Check(RegistryValue(SeasonPolicy.Key)==null&&Settings.SeasonNoticeAvailable,"preview start never marks the normal greeting offered");
                }
                else Click(gift);
            }
            Settle(400);
            if(!preview)
            {
                Check(View()=="Season"&&!TempMovieExists()&&Part<SeasonEnvelope>("Season","Envelope").IsVisible,"normal opening retains envelope and lazy decoding");
                Shot("01-envelope");
                for(int i=0;i<5;i++){Call("TapEnvelope",Part<SeasonEnvelope>("Season","Envelope"));Pump(450);}
            }
            double Pos()=>window.SeasonVideoPosition.TotalSeconds;
            Wait(()=>Pos()>.5,7000,"real Media Foundation video plays at original speed");
            if(!skip)
            {
                Shot("02-opening");
                Wait(()=>Pos()>11,15000,"edited source montage displayed");
                Shot("03-edit");
                Wait(()=>Pos()>18.9,10000,"centered fill gradually reduces before first stroke");
                var fit=(ScaleTransform)Part<Image>("Season","SeasonVideoFrame").RenderTransform;
                double tFit=Math.Clamp((Pos()-18.8)/.4,0,1); double expectedFit=1+(250d/720/(346d/1280)-1)*(1-tFit*tFit*(3-2*tFit)); Check(Math.Abs(fit.ScaleX-expectedFit)<.00001,"native fit matches continuous curve at presented frame");Shot("03b-smooth-fit");
                Wait(()=>Pos()>19.9,3000,"snow and thread overlap on one frame");
                Check(Math.Abs(fit.ScaleX-1)<.00001,"fit settled before handwriting");Shot("03c-crossfade");
                Wait(()=>Pos()>21.0,3000,"darkening snow and lettering");Shot("03d-crossfade");
                Wait(()=>Pos()>24.5,16000,"replacement handwriting shown on title stage");
                Check(Part<Image>("Season","SeasonVideoFrame").Stretch==Stretch.Uniform,"title is letterboxed without cropping the handwritten text");
                Shot("04-title");
                if(preview||fresh)
                {
                    Wait(()=>Pos()>28.85,6500,"full thread-to-Hello occurs before natural EOS");
                    Shot("05-video-hello");
                }
            }
            else Click(Part<Button>("Season","SeasonSkip"));
            if(fresh||preview)
            {
                Wait(()=>View()=="Welcome",6500,"ends in native Hello/guide");
                Check(window.SeasonVideoStatus=="Ended","season exit completed");
                Clean();
                Settle(550);
                Shot("06-native-hello");
                if(preview)
                {
                    Check((bool)Get("_rehearsal")!&&!Settings.NeedsWelcome,"native guide is a rehearsal, not a fresh setup");
                    Check(RegistryValue(SeasonPolicy.Key)==null&&Settings.SeasonNoticeAvailable,"natural EOS never consumes the normal offer");
                    if(window.CurrentStage==0){Click(Part<Button>("Welcome","WelcomeNext"));Settle();}
                    Check(window.CurrentStage==1,"native language stage is usable");
                    Part<ClockWheel>("Welcome","LanguageWheel").Value=WelcomeLanguages.Index("ja");
                    Settle();
                    Click(Part<Button>("Welcome","WelcomeNext"));Settle();
                    Check(window.CurrentStage==2&&Settings.UiLanguage=="ru","confirming a rehearsal stage does not change saved language");
                    Click(Part<Button>("Welcome","SetupLater"));Settle();
                    Check(View()!="Welcome"&& !(bool)Get("_rehearsal")!,"guide finishes and rehearsal mode is cleared");
                    Check(RegistryValue("UiLanguage") as string=="ru"&& 
                        RegistryValue("GuideDraft1") as string=="existing draft that a rehearsal must not overwrite"&&
                        RegistryValue("WelcomeResult1")==null&&(int?)RegistryValue("Welcome2026Setup")==WelcomePolicy.Complete,
                        "guide saved values and draft remain intact");
                    Panel("Settings");Settle();
                    Click(Part<Button>("Settings","SeasonPreviewRow"));
                    Wait(()=>Pos()>.3,6500,"replay starts a new native decoder");
                    Click(Part<Button>("Season","SeasonSkip"));
                    Wait(()=>View()=="Welcome",5500,"replay skip returns through the same safe native guide");
                    Clean();
                    Settle();
                    Click(Part<Button>("Welcome","SetupLater"));Settle();
                    Check(RegistryValue(SeasonPolicy.Key)==null&&Settings.SeasonNoticeAvailable&&
                        !(bool)Get("_cardOffered")!,"skip and repeated previews leave actual one-time offer unconsumed");
                }
                else Check((int?)RegistryValue(SeasonPolicy.Key)==(int)SeasonState.Seen && !Settings.SeasonAuto && !Settings.SeasonNoticeAvailable,"fresh season persists once across launches");
            }
            else
            {
                Wait(()=>View()!="Season",6500,"legacy ends at ordinary island");
                Check(View()!="Welcome"&&!Settings.NeedsWelcome&&window.SeasonVideoStatus=="Ended","legacy never restarts onboarding");
                Check(skip||Pos()>25.9&&Pos()<26.14,"legacy ends before the Hello stroke");
                Clean();
                Check((int?)RegistryValue(SeasonPolicy.Key)==(int)SeasonState.Seen&&!Settings.SeasonAuto&&!Settings.SeasonNoticeAvailable,
                    "legacy gift persists viewed state");
                Settle();
                Shot("05-ordinary");
            }
            return 0;
        }
        finally {window.Close();}
    }
}
