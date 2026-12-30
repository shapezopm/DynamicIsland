using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using DynamicIsland;
internal static partial class HolidayProbe {
    static int CheckTimeWeatherLocale(MainWindow w,Action<string> panel,Func<string,FrameworkElement> page,Action<string> shot) {
        const BindingFlags S=BindingFlags.NonPublic|BindingFlags.Static;
        const BindingFlags I=BindingFlags.NonPublic|BindingFlags.Instance;
        object? Stat(string n,params object?[] a)=>typeof(MainWindow).GetMethod(n,S)!.Invoke(null,a);
        void Change(string tag) { Settings.SetLanguage(tag,false);typeof(MainWindow).GetMethod("ApplyShellLanguage",I,null,Type.EmptyTypes,null)!.Invoke(w,null); }
        var date=new DateTime(2026,12,30,17,45,21);
        var refDate=DateOnly.FromDateTime(date);
        Settings.Weather=false;
        var loaded=(System.Collections.IDictionary)typeof(MainWindow).GetField("_views",I)!.GetValue(w)!;int initial=loaded.Count;
        var all=WelcomeLanguages.All;var keys=IslandLocale.ResourceKeys.Where(k=>k.StartsWith("time.")||k.StartsWith("qr.")||k.StartsWith("tool.")||k.StartsWith("weather.")).ToArray();
        foreach(var l in all) {
            Change(l.Tag);
            Check(loaded.Count==initial,"no page created "+l.Tag);
            Check(keys.All(k=>!string.IsNullOrWhiteSpace(IslandLocale.Text(k,"",l.Tag))) && keys.Length>=110, "complete time/weather/QR catalog "+l.Tag);
            Check(WeatherWebData.Condition(Sky.Snow)==IslandLocale.T("weather.snow","")&&MainWindow.WeatherDayLabel(refDate,refDate)==IslandLocale.T("weather.today","")&&MainWindow.WeatherDayLabel(refDate.AddDays(1),refDate)==IslandLocale.T("weather.tomorrow",""),"conditions and relative days "+l.Tag);
            Check(MainWindow.WeatherAirQuality(22).Label==IslandLocale.T("weather.fair",""),"AQI band "+l.Tag);
            Check(!((string)Stat("LocaleWeekDate",date)!).Contains("cccc") && !string.IsNullOrEmpty((string)Stat("LocaleShortDate",date)!),"culture date layout "+l.Tag);
            foreach(var twelve in new[]{true,false}){Settings.Clock24Hour=!twelve;foreach(var seconds in new[]{true,false}){var t=(string)Stat("ClockTimeText",TimeOnly.FromDateTime(date),seconds)!;Check(!string.IsNullOrWhiteSpace(t)&&t.Contains("45")&&(!seconds||t.Contains("21")),"clock "+(twelve?12:24)+"h "+seconds+" "+l.Tag);}}
            Check(((string)Stat("DescribeDuration",TimeSpan.FromSeconds(125))!).Contains("2"),"duration template "+l.Tag);
            Check(WeatherLocation.Read("{\"Name\":\"My personal city\",\"Latitude\":20,\"Longitude\":10}")?.DisplayName=="My personal city","user place unchanged "+l.Tag);
        }
        foreach(var t in new[]{"en","ja","ar","ru"}) {
            Change(t);panel("ClockSettings");Pump(800);w.UpdateLayout();
            Check(w.NextAlarmSummary.Text==IslandLocale.T("time.noAlarms",""),"real clock settings "+t+" ("+w.NextAlarmSummary.Text+")");shot("time-weather-clock-"+t);
            panel("Weather");Pump(800);w.UpdateLayout();
            Check(w.WeatherNoticeText.Text==IslandLocale.T("weather.disabled","") && w.WeatherNoticeActionText.Text==IslandLocale.T("weather.enable",""),"real offline weather UI "+t+" ("+w.WeatherNoticeText.Text+")");
            var view=page("Weather");shot("time-weather-off-"+t);
            var at=DateTime.UtcNow.Date.AddHours(12);
            var today=DateOnly.FromDateTime(at);
            Sky[] skies=[Sky.Snow,Sky.Cloudy,Sky.Clear,Sky.Overcast,Sky.Snow];
            var hours=Enumerable.Range(1,24).Select(i=>new WeatherService.Hour((12+i)%24,3+(int)(3*Math.Sin(i/3d)),skies[(i/4)%5],(12+i)%24 is <7 or >19)
                {Time=at.AddHours(i),Wind=1.5+(i%5),Direction=i*15}).ToArray();
            var days=Enumerable.Range(0,5).Select(i=>new WeatherService.Day(today.AddDays(i),new[]{-4,-3,1,-1,-5}[i],new[]{4,5,7,3,2}[i],skies[i],i)
                {Sunrise=at.Date.AddDays(i).AddHours(7),Sunset=at.Date.AddDays(i).AddHours(17)}).ToArray();
            var r=new WeatherService.Report(3,1,1,Sky.Snow,false,hours) {At=at,Days=days,AirQuality=38,TimeZoneId="UTC"};
            typeof(MainWindow).GetMethod("ShowPreviewState",I)!.Invoke(w,[new WeatherPlace(IslandLocale.T("weather.city.0","Москва"),55.75,37.62),r]);w.UpdateLayout();
            Check(w.WeatherSky.Text==IslandLocale.T("weather.snow","")&&w.WeatherAir.Text.Contains(IslandLocale.T("weather.fair","")),"synthetic weather preview "+t);
            Check(w.WeatherDays.Children.Count==5 && w.WeatherAirBadge.ToolTip?.ToString()?.Contains(IslandLocale.T("weather.index",""))==true,"forecast rows and accessible index "+t);
            shot("time-weather-preview-"+t);
        }
        return 0;
    }
}