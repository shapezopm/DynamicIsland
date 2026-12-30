using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using DynamicIsland;

internal static partial class HolidayProbe
{
    static int CheckLocaleRuntime(MainWindow window,Guid id,Action<string> panel,Func<string,FrameworkElement> page)
    {
        var locales=WelcomeLanguages.All;var tags=locales.Select(x=>x.Tag).ToArray();
        Check(locales.Length==44 && tags.Distinct().Count()==44,"same 44 unique languages as drum");
        var keys=locales[0].Strings.Keys.ToHashSet();
        Check(locales.All(x=>keys.SetEquals(x.Strings.Keys)&&x.Strings.Values.All(s=>!string.IsNullOrWhiteSpace(s))),"every original string present and nonblank for every language");
        var extra=IslandLocale.ResourceKeys.ToHashSet();
        Check(!extra.Overlaps(keys),"domain keys do not shadow base catalog");
        Console.WriteLine($"COVERAGE locales={tags.Length} base={keys.Count} extended={extra.Count} cells={(keys.Count+extra.Count)*tags.Length}");
        Check(WelcomeLanguages.Resolve(new[]{"ar-XB","zh-TW"},out bool fallback)=="zh-Hant"&&!fallback &&
              WelcomeLanguages.Resolve(new[]{"qps-ploc","xx-XX"},out fallback)=="en"&&fallback,"Windows priorities, script and unrecognized locale");
        Check(IslandLocale.Text("settings.language","!", "unknown-test")==WelcomeLanguages.Map["en"].Strings["settings.language"],"invalid explicit language resolves to English");
        foreach(var e in locales)
            Check(keys.Concat(extra).All(k=>!string.IsNullOrWhiteSpace(IslandLocale.Text(k,"",e.Tag))),"selected catalog lookup "+e.Tag);
        Check(IslandLocale.Text("qa.missing","Исходный","ja")=="Исходный" && IslandLocale.MissingKeys.Contains("qa.missing"),"real fallback plus missing-key record");
        var row=tags.Select(_=>"{{unit}} {0:N1} / {1}").ToArray();
        row[1]="{1} {{x}} {0:N1}";
        static void Parse(string[] ids,string[] row,Dictionary<string,string[]> table){
            using var stream=new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new{locales=ids,strings=new Dictionary<string,string[]>{{"qa.test",row}}}));
            IslandLocale.ReadTable(stream,"qa",table);
        }
        static bool Invalid(Action work){try{work();return false;}catch(Exception e)when(e is InvalidDataException or FormatException){return true;}}
        Dictionary<string,string[]> fixture=[];Parse(tags,row,fixture);
        Check(fixture.Count==1 && IslandLocale.SlotsOf(row[0]).SetEquals([0,1]),"reordered placeholders and escapes preserved");
        Check(Invalid(()=>Parse(tags,row,fixture))&&Invalid(()=>Parse(tags.Reverse().ToArray(),row,[]))&&Invalid(()=>Parse(tags,row[..^1],[])),"duplicate key, wrong language order and short matrix rejected");
        var malformed=(string[])row.Clone();malformed[8]=" ";Check(Invalid(()=>Parse(tags,malformed,[])),"blank entry rejected");
        malformed[8]="lost {1}";Check(Invalid(()=>Parse(tags,malformed,[])),"missing interpolation argument rejected");
        malformed[8]="lost {0";Check(Invalid(()=>Parse(tags,malformed,[])),"invalid format rejected");

        var refresh=typeof(MainWindow).GetMethod("ApplyShellLanguage",Private,null,Type.EmptyTypes,null)!;
        var pages=(IDictionary)typeof(MainWindow).GetField("_views",Private)!.GetValue(window)!;
        panel("Menu");Pump(520);
        var menu=page("Menu");panel("Settings");Pump(520);
        var settings=page("Settings");var count=pages.Count;
        var host=new StackPanel();
        var label=new TextBlock{Text="Часы"};
        var meta=new TextBox{Text="Плейлист الفنان 04",Tag="route.Test"};
        var button=new Button{Content="Настройки"};
        var late=new TextBlock();var inline=new Run("Погода");var link=new Hyperlink(inline);late.Inlines.Add(link);
        var routeButton=new Button{Tag="route-token",Content=new Grid()};
        ShellLocale.SetKey(label,"welcome.clock");
        ShellLocale.SetKey(button,"menu.settings");
        ShellLocale.SetToolTipKey(meta,"settings.language");
        ShellLocale.SetHelpKey(meta,"welcome.search");
        ShellLocale.SetKey(inline,"welcome.weather");
        ShellLocale.SetCaptionKey(routeButton,"welcome.clock");
        ShellLocale.SetAutomationKey(routeButton,"menu.settings");
        foreach(var el in new FrameworkElement[]{label,meta,button,late,routeButton})host.Children.Add(el);
        window.Root.Children.Add(host);
        try{
            foreach(var e in locales){
                Settings.SetLanguage(e.Tag,false);refresh.Invoke(window,null);Pump(8);
                Check(label.Text==e.Strings["welcome.clock"] && button.Content as string==e.Strings["menu.settings"] &&
                    inline.Text==e.Strings["welcome.weather"] && meta.ToolTip as string==e.Strings["settings.language"] &&
                    AutomationProperties.GetHelpText(meta)==e.Strings["welcome.search"] &&
                    ShellLocale.GetCaption(routeButton)==e.Strings["welcome.clock"] && AutomationProperties.GetName(routeButton)==e.Strings["menu.settings"] &&
                    meta.Text=="Плейлист الفنان 04" && meta.Tag as string=="route.Test" && routeButton.Tag as string=="route-token" &&
                    meta.FlowDirection==FlowDirection.LeftToRight && label.FlowDirection==(e.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight) &&
                    pages.Count==count && ReferenceEquals(menu,page("Menu")) && ReferenceEquals(settings,page("Settings")),
                    "dynamic/template opt-in; identity intact; no lazy realization "+e.Tag);
            }
            Settings.SetLanguage("de",false);
            Check(IslandLocale.F("qa.formatted","{0:N1}",1.5)==1.5.ToString("N1",IslandLocale.Culture("de")),"selected culture formats number, independent of Windows");
            bool Reload(string flag){
                var child=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
                foreach(var arg in new[]{"--holiday-check",flag,"--verify-holiday",id.ToString("N")})child.ArgumentList.Add(arg);
                using var p=Process.Start(child)!;
                return p.WaitForExit(20000)&&p.ExitCode==0;
            }
            Settings.SetLanguage(WelcomeLanguages.SystemChoice.Tag,true);
            Check(Settings.FollowWindows && Reload("--verify-system-locale"),"follow Windows language persists across process restart");
            Settings.SetLanguage("ja",false);
            Settings.UiLanguage="not-an-island-tag";
            Check(Settings.UiLanguage=="ja"&&!Settings.FollowWindows,"invalid requested locale cannot overwrite choice");
            Check(Reload("--verify-language"),"real isolated second process reloaded manual Japanese");
        }finally{window.Root.Children.Remove(host);}
        if(File.Exists("MainWindow.xaml")){
            var allkeys=keys.Union(extra).ToHashSet(StringComparer.Ordinal);
            var missing=new SortedSet<string>();var found=new HashSet<string>();
            foreach(var file in Directory.EnumerateFiles("src","*",SearchOption.AllDirectories).Where(f=>f.EndsWith(".cs")||f.EndsWith(".xaml")).Append("MainWindow.xaml")){
                var src=File.ReadAllText(file);
                foreach(var pattern in new[]{@"ShellLocale\.(?:Key|ToolTipKey|AutomationKey|CaptionKey|HelpKey)=""([^""{}]+)""",
                    """IslandLocale\.(?:T|F|Text)\(\s*"([^"]+)"\s*,"""}){
                    foreach(Match m in Regex.Matches(src,pattern)){
                        string k=m.Groups[1].Value;found.Add(k);if(!allkeys.Contains(k))missing.Add(k);
                    }
                }
            }
            Console.WriteLine($"SOURCE KEYS: {found.Count}; missing: {string.Join(", ",missing)}");
            Check(missing.Count==0,"all statically referenced explicit keys exist in packaged resources");
        }
        return 0;
    }
}
