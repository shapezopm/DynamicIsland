using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DynamicIsland;

internal static class WelcomeLanguages
{
    internal record Entry(string Tag,string Name,bool Rtl,string Script,string Search,Dictionary<string,string> Strings);
    static Entry[] Load()
    {
        using var stream=typeof(WelcomeLanguages).Assembly.GetManifestResourceStream("WelcomeLanguages.json")!;
        return JsonSerializer.Deserialize<Entry[]>(stream)!;
    }
    internal static readonly Entry[] All=Load();
    internal static readonly Dictionary<string,Entry> Map=All.ToDictionary(e=>e.Tag,StringComparer.OrdinalIgnoreCase);
    internal static string Labels=>string.Join('|',All.Select(e=>e.Name));
    internal static int Index(string tag)=>Math.Max(0,Array.FindIndex(All,e=>e.Tag==tag));
    internal static string Resolve(IEnumerable<string> priorities,out bool fallback,string[]? available=null)
    {
        fallback=false;
        foreach(var value in priorities)
        {
            if(string.IsNullOrWhiteSpace(value))continue;
            string input=value.Trim().Replace('_','-').ToLowerInvariant();
            if(input is "en-xa" or "ar-xb" || input.StartsWith("qps-"))continue;
            if(input=="zh-chs")input="zh-hans";
            if(input=="zh-cht")input="zh-hant";
            var parts=input.Split('-');
            if(parts.Any(p=>p.Length is 0 or >8 || !p.All(char.IsAsciiLetterOrDigit)))continue;
            string lang=parts[0] switch {"iw"=>"he","in"=>"id","tl"=>"fil",_=>parts[0]};
            var suffix=parts.Skip(1).TakeWhile(s=>s.Length>1).ToArray();
            var script=suffix.FirstOrDefault(x=>x.Length==4&&x.All(char.IsAsciiLetter));
            var region=suffix.FirstOrDefault(x=>x.Length==2||x.Length==3&&x.All(char.IsAsciiDigit));
            if(script!=null&&!All.Any(e=>e.Tag.Split('-')[0]==lang&&e.Script.Equals(script,StringComparison.OrdinalIgnoreCase)))continue;
            var tag=lang switch {
                "zh"=>script=="hant" || script==null&&region is ("tw" or "hk" or "mo")?"zh-Hant":"zh-Hans",
                "pa"=>script=="arab" || script==null&&region=="pk"?"pa-Arab":"pa-Guru",
                "es"=>region is "419" or "ar" or "bo" or "br" or "bz" or "cl" or "co" or "cr" or "cu" or "do" or "ec" or "gt" or "hn" or "mx" or "ni" or "pa" or "pe" or "pr" or "py" or "sv" or "us" or "uy" or "ve"?"es-419":"es-ES",
                "pt"=>region is "pt" or "ao" or "mz" or "cv" or "gw" or "st" or "tl" or "mo" or "gq"?"pt-PT":"pt-BR",
                "uz"=>"uz-Latn",_=>lang};
            if(available!=null && !available.Contains(tag)){
                if(lang is not ("es" or "pt"))continue;
                tag=available.FirstOrDefault(t=>t.StartsWith(lang+"-"))??"";
            }
            if(Map.TryGetValue(tag,out var entry))return entry.Tag;
        }
        fallback=true;return "en";
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool GetUserPreferredUILanguages(uint flags,out uint count,[Out] char[]? buffer,ref uint length);
    static (string Tag,bool Fallback) Detect()
    {
        List<string> preferred=[];
        uint length=0;
        if(GetUserPreferredUILanguages(8,out _,null,ref length)&&length is >0 and <65536)
        {
            char[] buffer=new char[length];
            if(GetUserPreferredUILanguages(8,out _,buffer,ref length))preferred.AddRange(new string(buffer).Split('\0'));
        }
        try {preferred.AddRange(Windows.System.UserProfile.GlobalizationPreferences.Languages);}catch(Exception ex){App.Log(ex);}
        preferred.Add(CultureInfo.CurrentUICulture.Name);
        var tag=Resolve(preferred,out bool missing);
        return (tag,missing);
    }
    internal static readonly (string Tag,bool Fallback) SystemChoice=Detect();
}
