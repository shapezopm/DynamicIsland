using DynamicIsland;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;

internal static class MediaLocaleProbe
{
    internal static int Run()
    {
        int count=0;void Check(bool x, string what){ if(!x)throw new Exception(what); count++; }
        // HolidayProbe wraps this invocation in a fresh process-private registry hive and an explicit-shutdown Application.
        var fixture=new MainWindow { IsolatedVisualProbe=true, ShowActivated=false, Topmost=false };
        var karaoke=new KaraokeView();
        var shell=new Border {Width=380,Height=294,Background=Brushes.Black,CornerRadius=new CornerRadius(26),Child=karaoke,
            Resources=fixture.Resources,};
        var track=new TrackSnapshot("QA Title","QA Artist","","qa.mock",1,1,default,PositionQuality.MediaSession);
        string outDir=Path.Combine(Environment.CurrentDirectory,"out","MediaLocale");Directory.CreateDirectory(outDir);
        const string content="User-supplied sample 123"; 
        var candidate=new LyricsCandidate("QA Provider",1,"QA Title","QA Artist","",180,0,[],content,false);
        _ = fixture.IntegrationsView;
        _ = fixture.BrowserMusicView;
        var browserRow=fixture.IntegrationSetupRows.Children.OfType<Button>().Single();
        var rows=typeof(MainWindow).GetField("_views",BindingFlags.NonPublic|BindingFlags.Instance)!;
        int pageCount=((System.Collections.IDictionary)rows.GetValue(fixture)!).Count;
        var refresh=typeof(MainWindow).GetMethod("RefreshMediaLocale",BindingFlags.NonPublic|BindingFlags.Instance)!;
        var state=typeof(MainWindow).GetMethod("SetIntegrationStatus",BindingFlags.NonPublic|BindingFlags.Instance)!;
        var appRow=fixture.IntegrationRows.Children.OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="ARSound");
        state.Invoke(fixture,new object[]{"ARSound","Играет в приложении",Brushes.White});
        var realKeys=IslandLocale.ResourceKeys.Where(k=>k.StartsWith("media.",StringComparison.Ordinal)).ToArray();
        foreach(var lang in WelcomeLanguages.All) {
            Settings.UiLanguage=lang.Tag;
            foreach(string k in realKeys){var v=IslandLocale.T(k,"MISSING"); Check(v!="MISSING" && v.Length>0,lang.Tag+"/"+k);}
            refresh.Invoke(fixture,null);
            Check(((System.Collections.IDictionary)rows.GetValue(fixture)!).Count==pageCount,"no lazy page creation "+lang.Tag);
            Check(AutomationProperties.GetName(browserRow)==IslandLocale.T("media.browser","?"),"cached browser row "+lang.Tag);
            Check(AutomationProperties.GetItemStatus(appRow)==IslandLocale.T("media.playingApp","?"),"live app status "+lang.Tag);
            Check(fixture.BrowserMusicStatus.Text==IslandLocale.T("media.unavailable","?"),"offline bridge "+lang.Tag);
            karaoke.RefreshLocale();
            karaoke.Update("QA Artist — QA Title",false,false,TimeSpan.Zero,TimeSpan.Zero,-1,[]);
            Check(karaoke.Empty.Text==IslandLocale.T("media.noSync","?"),"karaoke empty "+lang.Tag);
            Check(AutomationProperties.GetName(karaoke.Later)==IslandLocale.T("media.later","?"),"accessible action "+lang.Tag);
            Check(((string)karaoke.Later.ToolTip).Contains("Shift"),"coarse offset shortcut");
            Check(karaoke.Track.Text=="QA Artist — QA Title","original metadata");
            karaoke.Update("QA Artist — QA Title",false,true,TimeSpan.Zero,TimeSpan.Zero,-1,[]);
            Check(karaoke.Empty.Text==IslandLocale.T("media.search","?"),"karaoke pending "+lang.Tag);
            var p=LyricsPresentation.FromResult(new(track,LyricsStatus.Plain,[],candidate),DateTimeOffset.Now);
            Check(p.FullText==content && p.Attribution.Contains("QA Provider"),"preserve media payloads "+lang.Tag);
            Check(p.StatusText==IslandLocale.T("media.unsynced","?"),"unsynced status "+lang.Tag);
            foreach(var pair in new[]{(LyricsStatus.NotFound,"notFound"),(LyricsStatus.Ambiguous,"multiple"),(LyricsStatus.Instrumental,"instrumental"),(LyricsStatus.ProviderError,"loadFailed")}){
                var r=LyricsPresentation.FromResult(new(track,pair.Item1,[]),DateTimeOffset.Now);
                Check(r.StatusText==IslandLocale.T("media."+pair.Item2,"?"),"player "+lang.Tag+"/"+pair.Item1);}
            var unconfirmed=new TrackLikeFeedback();unconfirmed.Reset(track);Check(unconfirmed.Complete(track,true,null)==TrackLikeCompletion.Unconfirmed&&unconfirmed.Confirmed==null,"no fabricated likes");
            Check(unconfirmed.Failure==IslandLocale.T("media.likeUnconfirmed","?"),"translated failed acknowledgement");
            var unavailable=LyricsPresentation.FromResult(new(track,LyricsStatus.ProviderError,[]){ErrorCode="NetEaseTimeout"},DateTimeOffset.Now);
            Check(unavailable.Message.Contains("NetEase") && unavailable.Message.Contains(IslandLocale.T("media.timeout","?")),"provider error and ID "+lang.Tag);
            var limited=LyricsPresentation.FromResult(new(track,LyricsStatus.RateLimited,[]){RetryAt=DateTimeOffset.Now.AddMinutes(2)},DateTimeOffset.Now);
            Check(!limited.RetryEnabled && limited.RetryTooltip.Length>4 && !limited.RetryTooltip.Contains("{0}"),"retry deadline "+lang.Tag);
            if(lang.Tag is "ar" or "ja" or "de" or "ru"){
                var opt=lang.Tag=="de"?1.3:1.0;int dpi=(int)Math.Round(96*opt); 
                shell.Measure(new Size(380,294));shell.Arrange(new Rect(0,0,380,294));shell.UpdateLayout();
                var bmp=new RenderTargetBitmap((int)Math.Ceiling(380*dpi/96d),(int)Math.Ceiling(294*dpi/96d),dpi,dpi,PixelFormats.Pbgra32);
                bmp.Render(shell);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                using var f=File.Create(Path.Combine(outDir,"karaoke-"+lang.Tag+".png"));png.Save(f);
            }
        }
        Check(TrackLikeFeedbackProbe.Run()==0,"like feedback and Rustify pure regression");
        Check(IslandLocale.MissingKeys.Count==0,"missing keys: "+string.Join(",",IslandLocale.MissingKeys));
        Console.WriteLine($"PASS {count} assertions; {WelcomeLanguages.All.Length} locales × {realKeys.Length} media keys; live Karaoke + lyric presentation; 4 fixture images (no desktop/media service).");
        return 0;
    }
}
