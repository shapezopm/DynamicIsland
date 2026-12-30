using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace DynamicIsland;

// Embedded catalogs only. No network, runtime translation, user data or profile writes.
internal static class IslandLocale
{
    const string Prefix = "IslandLocales/";
    static readonly Lazy<Dictionary<string,string[]>> Tables = new(Load);
    static readonly Dictionary<string,int> Slots = WelcomeLanguages.All.Select((e,i)=>(e.Tag,i))
        .ToDictionary(x=>x.Tag,x=>x.i,StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string,byte> Missing = new(StringComparer.Ordinal);
    internal static IReadOnlyCollection<string> MissingKeys => Missing.Keys.ToArray();
    internal static IReadOnlyCollection<string> ResourceKeys => Tables.Value.Keys;
    internal static string T(string key, string russianFallback) => Text(key,russianFallback);
    internal static CultureInfo Culture(string? tag=null)
    {
        if(!WelcomeLanguages.Map.TryGetValue(tag??Settings.UiLanguage,out var entry)) entry=WelcomeLanguages.Map["en"];
        try { return CultureInfo.GetCultureInfo(entry.Tag); } catch(CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }
    internal static string Text(string key,string fallback,string? localeTag=null)
    {
        if(!Slots.TryGetValue(localeTag??Settings.UiLanguage,out var slot)) slot=Slots["en"];
        if(WelcomeLanguages.All[slot].Strings.TryGetValue(key,out var existing) && !string.IsNullOrWhiteSpace(existing)) return existing;
        if(Tables.Value.TryGetValue(key,out var row)) return row[slot];
        Missing.TryAdd(key,0);
        return fallback;
    }
    internal static string F(string key,string russianFallback,params object?[] args) =>
        string.Format(Culture(),T(key,russianFallback),args);

    // Check rows eagerly on the first extended-catalog lookup; data stays shared across windows.
    // Malformed app-owned resources must fail QA, not silently convert dozens of UI languages into English.
    static Dictionary<string,string[]> Load()
    {
        var result=new Dictionary<string,string[]>(StringComparer.Ordinal);
        var assembly=typeof(IslandLocale).Assembly;
        foreach(var name in assembly.GetManifestResourceNames().Where(n=>n.StartsWith(Prefix,StringComparison.Ordinal)).OrderBy(n=>n,StringComparer.Ordinal))
        {
            using var stream=assembly.GetManifestResourceStream(name)!;
            ReadTable(stream,name,result);
        }
        return result;
    }
    internal static void ReadTable(Stream stream,string source,Dictionary<string,string[]> output)
    {
        using var doc=JsonDocument.Parse(stream);
        var root=doc.RootElement;
        var locales=root.GetProperty("locales").EnumerateArray().Select(e=>e.GetString()).ToArray();
        if(!locales.SequenceEqual(WelcomeLanguages.All.Select(e=>e.Tag),StringComparer.Ordinal))
            throw new InvalidDataException($"{source}: locale order does not match the Island language picker");
        foreach(var pair in root.GetProperty("strings").EnumerateObject())
        {
            if(string.IsNullOrWhiteSpace(pair.Name)||WelcomeLanguages.All.Any(e=>e.Strings.ContainsKey(pair.Name)) || output.ContainsKey(pair.Name))
                throw new InvalidDataException($"{source}: duplicate or empty key: {pair.Name}");
            var row=pair.Value.EnumerateArray().Select(e=>e.GetString()??"").ToArray();
            if(row.Length!=locales.Length || row.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException($"{source}: incomplete translations for {pair.Name}");
            var signature=SlotsOf(row[Slots["ru"]]);
            int separators=row[Slots["ru"]].Count(c=>c=='|');
            for(int i=0;i<row.Length;i++)
                if(row[i].Count(c=>c=='|')!=separators || !signature.SetEquals(SlotsOf(row[i])))
                    throw new InvalidDataException($"{source}: format placeholders or segment count differ for {pair.Name} / {locales[i]}");
            output.Add(pair.Name,row);
        }
    }
    // Parse with the same grammar as string.Format. Escaped braces aren't substitutions.
    internal static HashSet<int> SlotsOf(string text)
    {
        _=CompositeFormat.Parse(text);
        HashSet<int> slots=[];
        for(int i=0;i+1<text.Length;i++)
        {
            if(text[i]!='{')continue;
            if(text[i+1]=='{'){i++;continue;}
            int start=++i;
            while(i<text.Length && char.IsAsciiDigit(text[i]))i++;
            slots.Add(int.Parse(text.AsSpan(start,i-start),CultureInfo.InvariantCulture));
            while(i<text.Length && text[i]!='}')i++;
        }
        return slots;
    }
}
