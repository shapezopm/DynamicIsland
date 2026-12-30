using DynamicIsland;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

internal static partial class HolidayProbe
{
    static int CheckStaticLocale(MainWindow w,Action<string> panel,Func<string,FrameworkElement> page,Action<string> shot)
    {
        var refresh=typeof(MainWindow).GetMethod("ApplyShellLanguage",Private,null,Type.EmptyTypes,null)!;
        var currentView=typeof(MainWindow).GetField("_view",Private)!;
        void Settle(){Pump(625);w.UpdateLayout();}
        void Open(string route){panel(route);Settle();Check(currentView.GetValue(w)?.ToString()==route,"route "+route);}
        IEnumerable<DependencyObject> Logical(DependencyObject el) {
            yield return el;
            foreach(var next in LogicalTreeHelper.GetChildren(el)) if(next is DependencyObject d) foreach(var n in Logical(d))yield return n;
        }
        var keys=IslandLocale.ResourceKeys.Where(k=>k.StartsWith("xaml.")).ToArray();
        Check(keys.Length>=300 && WelcomeLanguages.All.Length==44,"static resource coverage");
        foreach(var l in WelcomeLanguages.All){
            Check(keys.All(k=>IslandLocale.Text(k,"__MISSING__",l.Tag) is {Length:>0} v && v!="__MISSING__" && !v.Contains("???") && !v.StartsWith("~|")),"complete static resource table "+l.Tag);
        }
        foreach(var (tag,scale,side) in new[]{("ja",85,0),("ar",130,1),("de",130,0),("en",100,0)}){
            Settings.SetLanguage(tag,false);Settings.Scale=scale;
            var userScale=(Spring)typeof(MainWindow).GetField("_userScale",Private)!.GetValue(w)!;userScale.Snap(scale/100.0);
            typeof(MainWindow).GetField("_dockSide",Private)!.SetValue(w,side);
            refresh.Invoke(w,null);
            Open("Menu");Open("ClockSettings");
            var clock=page("ClockSettings");
            var btn=(Button)clock.FindName("ClockSettingsBack");
            Check(Equals(btn.Content,IslandLocale.T("xaml.clockSettings","").ToUpper(IslandLocale.Culture())),tag+" clock heading");
            var seg=(Segments)clock.FindName("ClockActivityDisplaySegments");
            Check(seg.Labels==IslandLocale.T("xaml.clockActivityPlacement","")&&seg.Labels.Count(c=>c=='|')==1,tag+" segmented clock choices");
            var grid=(Grid)seg.Parent;var title=grid.Children.OfType<TextBlock>().Single();
            var tb=title.TransformToAncestor(clock).TransformBounds(new Rect(title.RenderSize)); var sb=seg.TransformToAncestor(clock).TransformBounds(new Rect(seg.RenderSize));
            Check(tb.Right<=sb.Left+1 && tb.Height>0 && sb.Width>130,tag+" label and segment layout do not overlap");
            if(tag!="en")shot("locale-static-clock-"+tag);
            Open("Menu");Open("Look");
            var look=page("Look");
            var eq=Logical(look).OfType<TextBlock>().First(x=>ShellLocale.GetKey(x)=="xaml.equalizer");
            Check(eq.Text==IslandLocale.T("xaml.equalizer","") && eq.FlowDirection==(tag=="ar"?FlowDirection.RightToLeft:FlowDirection.LeftToRight),tag+" appearance row and script direction");
            var tile=Logical(look).OfType<RadioButton>().First(x=>Equals(x.Tag,"Полоски"));
            var swatch=Logical(look).OfType<RadioButton>().First(x=>Equals(x.Tag,"Красный"));
            Check(ShellLocale.GetCaption(tile)==IslandLocale.T("xaml.bars","") && (string)tile.Tag=="Полоски",tag+" tile caption without changing selection id");
            Check(Equals(swatch.ToolTip,IslandLocale.T("xaml.red","")) && AutomationProperties.GetName(swatch)==IslandLocale.T("xaml.red",""),tag+" swatch tip and accessibility");
            if(tag=="ja"||tag=="ar")shot("locale-static-look-"+tag);
            Open("ClockAlarm");
            var al=page("ClockAlarm");
            var opt=Logical(al).OfType<Button>().First(b=>ShellLocale.GetKey(b)=="xaml.once");
            opt.ApplyTemplate();
            var mark=(FrameworkElement)opt.Template.FindName("SelectedMark",opt);
            AutomationProperties.SetItemStatus(opt,"");Check(mark.Visibility==Visibility.Collapsed,tag+" unselected choice hides mark");
            AutomationProperties.SetItemStatus(opt,tag=="ar"?"محدد":tag=="ja"?"選択済み":tag=="de"?"Ausgewählt":"Selected");
            Check(mark.Visibility==Visibility.Visible,tag+" checkmark independent of localized UIA status");
            var weekdays=Logical(al).OfType<Button>().Where(b=>new[]{"xaml.mon","xaml.tue","xaml.wed","xaml.thu","xaml.fri","xaml.sat","xaml.sun"}.Contains(ShellLocale.GetKey(b))).ToArray();
            Check(weekdays.Length==7 && weekdays.All(b=>AutomationProperties.GetName(b)==IslandLocale.T(ShellLocale.GetAutomationKey(b)!,"")),tag+" abbreviated weekdays retain full screen reader names");
            Open("Update");
            var texts=Logical(page("Update")).OfType<Run>().ToArray();
            Check(texts.Any(x=>ShellLocale.GetKey(x)=="xaml.download"&&x.Text==IslandLocale.T("xaml.download","")),tag+" localizes inline download link");
            // A reversal must not replace the previously constructed page or lose the current locale.
            panel("Look");Pump(30);panel("Menu");Pump(30);panel("ClockSettings");Settle();
            Check(ReferenceEquals(clock,page("ClockSettings")) && seg.Labels==IslandLocale.T("xaml.clockActivityPlacement",""),tag+" reversed transition, cached page");
        }
        return 0;
    }
}
