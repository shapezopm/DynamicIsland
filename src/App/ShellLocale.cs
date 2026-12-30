using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Markup;

namespace DynamicIsland;

// Opt in at each UI-owned display property. Never translate editable TextBox.Text, binding paths,
// user metadata, routes, selection indices, Tag, icons or the geometric direction of a container.
public static class ShellLocale
{
    static DependencyProperty KeyDp(string name) => DependencyProperty.RegisterAttached(name,typeof(string),typeof(ShellLocale),new PropertyMetadata(null,Changed));
    public static readonly DependencyProperty KeyProperty=KeyDp("Key"), ToolTipKeyProperty=KeyDp("ToolTipKey"),
        AutomationKeyProperty=KeyDp("AutomationKey"), HelpKeyProperty=KeyDp("HelpKey"), CaptionKeyProperty=KeyDp("CaptionKey");
    public static readonly DependencyProperty UpperProperty=DependencyProperty.RegisterAttached("Upper",typeof(bool),typeof(ShellLocale),new PropertyMetadata(false,Changed));
    static readonly DependencyPropertyKey CaptionKey=DependencyProperty.RegisterAttachedReadOnly("Caption",typeof(string),typeof(ShellLocale),new PropertyMetadata(null));
    public static readonly DependencyProperty CaptionProperty=CaptionKey.DependencyProperty;
    public static string? GetCaption(DependencyObject d)=>(string?)d.GetValue(CaptionProperty);
    public static void SetKey(DependencyObject d,string? v)=>d.SetValue(KeyProperty,v);
    public static string? GetKey(DependencyObject d)=>(string?)d.GetValue(KeyProperty);
    public static void SetToolTipKey(DependencyObject d,string? v)=>d.SetValue(ToolTipKeyProperty,v);
    public static string? GetToolTipKey(DependencyObject d)=>(string?)d.GetValue(ToolTipKeyProperty);
    public static void SetAutomationKey(DependencyObject d,string? v)=>d.SetValue(AutomationKeyProperty,v);
    public static string? GetAutomationKey(DependencyObject d)=>(string?)d.GetValue(AutomationKeyProperty);
    public static void SetHelpKey(DependencyObject d,string? v)=>d.SetValue(HelpKeyProperty,v);
    public static string? GetHelpKey(DependencyObject d)=>(string?)d.GetValue(HelpKeyProperty);
    public static void SetCaptionKey(DependencyObject d,string? v)=>d.SetValue(CaptionKeyProperty,v);
    public static string? GetCaptionKey(DependencyObject d)=>(string?)d.GetValue(CaptionKeyProperty);
    public static void SetUpper(DependencyObject d,bool v)=>d.SetValue(UpperProperty,v);
    public static bool GetUpper(DependencyObject d)=>(bool)d.GetValue(UpperProperty);
    sealed class State
    {
        internal readonly Dictionary<DependencyProperty,string> Original=[];
        internal string? Tag;
    }
    static readonly ConditionalWeakTable<FrameworkElement,State> Registered=new();
    static void Changed(DependencyObject d,DependencyPropertyChangedEventArgs e)
    {
        if(d is Run run){
            if(!InlineState.TryGetValue(run,out var s)){s=new State();InlineState.Add(run,s);run.Loaded+=OnRunLoaded;}
            s.Tag=null;
            if(run.IsLoaded)ApplyRun(run,Active);
            return;
        }
        if(d is not FrameworkElement el)return;
        if(!Registered.TryGetValue(el,out var state))
        {
            state=new State(); Registered.Add(el,state);
            el.Loaded+=OnLoaded;
        }
        state.Tag=null;
        if(el.IsLoaded)Apply(el,null,Active);
    }
    static WelcomeLanguages.Entry Active=> WelcomeLanguages.Map.TryGetValue(Settings.UiLanguage,out var lang)?lang:WelcomeLanguages.Map["en"];
    static readonly ConditionalWeakTable<Run,State> InlineState=new();
    static void OnRunLoaded(object sender,RoutedEventArgs args){
        if(sender is Run run)ApplyRun(run,Active);
    }
    static void ApplyRun(Run run,WelcomeLanguages.Entry lang){
        if(!InlineState.TryGetValue(run,out var state)||state.Tag==lang.Tag || GetKey(run) is not {} key ||
           BindingOperations.IsDataBound(run,Run.TextProperty))return;
        state.Tag=lang.Tag;
        var text=Lookup(state,KeyProperty,key,run.Text,lang);
        run.Language=XmlLanguage.GetLanguage(lang.Tag);
        run.FlowDirection=lang.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        run.SetCurrentValue(Run.TextProperty,GetUpper(run)?text.ToUpper(IslandLocale.Culture(lang.Tag)):text);
    }
    internal static void ApplyInlines(InlineCollection children,WelcomeLanguages.Entry lang){
        foreach(var inline in children.Cast<Inline>().ToArray()){
            if(inline is Run run)ApplyRun(run,lang);
            else if(inline is Span span)ApplyInlines(span.Inlines,lang);
        }
    }
    static void OnLoaded(object sender,RoutedEventArgs e)
    {
        if(sender is FrameworkElement el)Apply(el,null,Active);
    }
    internal static void RefreshRegistered(WelcomeLanguages.Entry lang)
    {
        foreach(var p in InlineState)if(p.Key.Dispatcher.CheckAccess() && p.Key.IsLoaded)ApplyRun(p.Key,lang);
        foreach(var pair in Registered)
            if(pair.Key.Dispatcher.CheckAccess() && pair.Key.IsLoaded)Apply(pair.Key,null,lang);
    }
    static string Lookup(State state,DependencyProperty property,string key,string original,WelcomeLanguages.Entry lang)
    {
        if(!state.Original.TryGetValue(property,out var fallback))state.Original[property]=fallback=original;
        return IslandLocale.Text(key,fallback,lang.Tag);
    }
    internal static void Apply(FrameworkElement el,Button? row,WelcomeLanguages.Entry lang)
    {
        if(!Registered.TryGetValue(el,out var state)||state.Tag==lang.Tag)return;
        state.Tag=lang.Tag;
        if(GetKey(el) is {} key)
        {
            var original=el switch{
                TextBlock t=>t.Text,
                ContentControl { Content:string s }=>s,
                Segments s=>s.Labels,
                _=>null};
            if(original!=null)
            {
                var value=Lookup(state,KeyProperty,key,original,lang);
                var accessibleValue=value;
                if(GetUpper(el) || (key=="menu.settings" && el is Button && state.Original[KeyProperty]=="НАСТРОЙКИ"))
                    value=value.ToUpper(IslandLocale.Culture(lang.Tag));
                if(el is TextBlock label && !BindingOperations.IsDataBound(label,TextBlock.TextProperty)){
                    label.SetCurrentValue(FrameworkElement.LanguageProperty,XmlLanguage.GetLanguage(lang.Tag));
                    label.SetCurrentValue(FrameworkElement.FlowDirectionProperty,lang.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight);
                    if(label.Text!=value)label.SetCurrentValue(TextBlock.TextProperty,value);
                    bool rowLabel=label.Style!=null && ReferenceEquals(label.Style,label.TryFindResource("RowLabel"));
                    if(rowLabel){
                        label.TextTrimming=TextTrimming.CharacterEllipsis;
                        label.HorizontalAlignment=HorizontalAlignment.Left;
                    }
                    if(row==null)
                        for(var ancestor=label.Parent as FrameworkElement;ancestor!=null;ancestor=ancestor.Parent as FrameworkElement)
                            if(ancestor is Button parent){row=parent;break;}
                    if(row!=null && GetAutomationKey(row)==null && GetKey(row)==null && (row.Content==label || rowLabel))AutomationProperties.SetName(row,accessibleValue);
                } else if(el is ContentControl header && header.Content is string && !BindingOperations.IsDataBound(header,ContentControl.ContentProperty)){
                    header.SetCurrentValue(FrameworkElement.LanguageProperty,XmlLanguage.GetLanguage(lang.Tag));
                    if(!Equals(header.Content,value))header.SetCurrentValue(ContentControl.ContentProperty,value);
                    if(GetAutomationKey(header)==null)AutomationProperties.SetName(header,accessibleValue);
                } else if(el is Segments segments && segments.Labels.Count(c=>c=='|')==value.Count(c=>c=='|')){
                    segments.Language=XmlLanguage.GetLanguage(lang.Tag);
                    segments.SetLabelCulture(lang);
                    if(segments.Labels!=value)segments.Labels=value;
                }
            }
        }
        if(GetToolTipKey(el) is {} tip && el.ToolTip is null or string)
            el.SetCurrentValue(FrameworkElement.ToolTipProperty,Lookup(state,ToolTipKeyProperty,tip,el.ToolTip as string??"",lang));
        if(GetAutomationKey(el) is {} name)
            AutomationProperties.SetName(el,Lookup(state,AutomationKeyProperty,name,AutomationProperties.GetName(el),lang));
        if(GetHelpKey(el) is {} help)
            AutomationProperties.SetHelpText(el,Lookup(state,HelpKeyProperty,help,AutomationProperties.GetHelpText(el),lang));
        if(GetCaptionKey(el) is {} caption)el.SetValue(CaptionKey,Lookup(state,CaptionKeyProperty,caption,el.Tag as string??"",lang));
    }
}
