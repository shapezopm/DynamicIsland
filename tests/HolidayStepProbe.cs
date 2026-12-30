using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DynamicIsland;

internal static partial class HolidayProbe
{
    static void RunHolidayStep(MainWindow window)
    {
        var type=typeof(MainWindow);
        FieldInfo F(string key)=>type.GetField(key,Private)!;
        object? Call(string key,params object?[] values)=>type.GetMethod(key,Private)!.Invoke(window,values);
        FrameworkElement Page(string key)=>(FrameworkElement)((IDictionary)F("_views").GetValue(window)!)[Enum.Parse(F("_view").FieldType,key)]!;
        T Part<T>(string key) where T:FrameworkElement=>(T)Page("Holiday").FindName("Holiday"+key);
        void Panel(string key)=>Call("ShowPanel",Enum.Parse(F("_panel").FieldType,key));
        void Settle(int ms=500){Pump(ms);window.UpdateLayout();}
        var opt=Settings.Holiday;
        opt.Intensity=99;opt.Speed=52;opt.Weather=4;opt.Save();
        var saved=Settings.HolidayOptions.Load();
        Check(saved.Intensity==99 && saved.Speed==52,"old non-grid settings still load exactly");
        Panel("Menu");Settle();Click(Children<Button>(Page("Menu")).Single(b=>b.Tag as string=="Look"));Settle();
        var link=(Button)Page("Look").FindName("HolidayRow");RevealRow(window,Page("Look"),link,"ScrollLook");Click(link);Settle();
        var intensity=Part<Scrubber>("Intensity");var speed=Part<Scrubber>("Speed");
        Check(intensity.Step==5 && speed.Step==5 && intensity.Minimum==0 && speed.Minimum==0 && intensity.Maximum==100 && speed.Maximum==100,"native scrubbers now 0–100 step 5");
        var sync=type.GetMethod("SyncHoliday",Private,null,new[]{typeof(bool)},null)!;
        void Model(int expectedI,int expectedS,int weather=4){
            var disk=Settings.HolidayOptions.Load();
            if(intensity.Value!=expectedI || speed.Value!=expectedS || opt.Intensity!=expectedI || opt.Speed!=expectedS ||
                disk.Intensity!=expectedI || disk.Speed!=expectedS || opt.Weather!=weather || disk.Weather!=weather ||
                Part<Digits>("IntensityText").Text!=expectedI+"%" || Part<Digits>("SpeedText").Text!=expectedS+"%")
                throw new InvalidOperationException($"Model mismatch: expected {expectedI}/{expectedS} mode {weather}; live {opt.Intensity}/{opt.Speed} mode {opt.Weather}; disk {disk.Intensity}/{disk.Speed} mode {disk.Weather}; sliders {intensity.Value}/{speed.Value}");
        }
        void Reset(int i,int s,int weather=4){opt.Intensity=i;opt.Speed=s;opt.Weather=weather;opt.Save();sync.Invoke(window,new object[]{false});window.UpdateLayout();}
        void Wheel(string name,int delta){
            var slider=Part<Scrubber>(name);RevealRow(window,Page("Holiday"),slider,"ScrollHoliday");
            var e=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){RoutedEvent=Mouse.PreviewMouseWheelEvent};slider.RaiseEvent(e);
            Check(e.Handled,name+" handles local wheel "+delta);
        }
        void KeyPress(string name,Key key){
            var row=Part<Button>(name+"Row");RevealRow(window,Page("Holiday"),row,"ScrollHoliday");
            Check(row.Focusable,name+" row focusable for keyboard");
            var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(row),Environment.TickCount,key){RoutedEvent=Keyboard.PreviewKeyDownEvent};row.RaiseEvent(e);
            Check(e.Handled,name+" handles "+key);
        }
        Model(99,52);Check(true,"opening does not round or rewrite an existing profile");
        Wheel("Intensity",120);Model(100,52);Wheel("Intensity",-120);Model(95,52);
        Wheel("Speed",-120);Model(95,50);Wheel("Speed",120);Model(95,55);
        Reset(99,52);Wheel("Intensity",-120);Model(95,52);Reset(99,52);Wheel("Speed",120);Model(99,55);
        Check(true,"legacy values normalize in requested direction without changing the other control");
        foreach(string name in new[]{"Intensity","Speed"}){
            Reset(50,50);Wheel(name,240);Model(name=="Intensity"?60:50,name=="Speed"?60:50);
            Wheel(name,-240);Model(50,50);
            Wheel(name,12000);Model(name=="Intensity"?100:50,name=="Speed"?100:50);
            Wheel(name,120);Model(name=="Intensity"?100:50,name=="Speed"?100:50);
            Wheel(name,-12000);Model(name=="Intensity"?0:50,name=="Speed"?0:50);
            Wheel(name,-120);Model(name=="Intensity"?0:50,name=="Speed"?0:50);
            Reset(50,50);KeyPress(name,Key.Right);Model(name=="Intensity"?55:50,name=="Speed"?55:50);
            KeyPress(name,Key.Left);Model(50,50);KeyPress(name,Key.Up);Model(name=="Intensity"?55:50,name=="Speed"?55:50);
            KeyPress(name,Key.Down);Model(50,50);KeyPress(name,Key.Home);Model(name=="Intensity"?0:50,name=="Speed"?0:50);
            KeyPress(name,Key.End);Model(name=="Intensity"?100:50,name=="Speed"?100:50);
            Reset(50,50);
            var bar=Part<Scrubber>(name);var move=typeof(Scrubber).GetMethod("MoveTo",Private)!;
            // The native MoveTo path is shared by initial grab and captured drag.
            foreach(double share in Enumerable.Range(0,101).Select(i=>i*.01).Concat(Enumerable.Range(0,101).Reverse().Select(i=>i*.01))){
                move.Invoke(bar,new object[]{share});int expect=(int)Math.Round(share*100/5)*5;
                Model(name=="Intensity"?expect:50,name=="Speed"?expect:50);
            }
            Check(true,name+" native capture/drag math stays exactly on 5-point ticks across both directions");
        }
        Click(Part<Button>("Weather"));Settle();
        int[] expectedIntensity=[20,45,75,95], expectedSpeed=[22,40,62,88];
        for(int i=0;i<4;i++){
            var radio=Part<RadioButton>("Weather"+i);radio.IsChecked=true;radio.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,radio));Settle(80);
            Model(expectedIntensity[i],expectedSpeed[i],i);
            Check(radio.IsChecked==true,"preset values unchanged "+i);
        }
        Wheel("Speed",120);Model(95,90);Check(Part<RadioButton>("Weather3").IsChecked==false,"editing an individual preset switches only to custom");
        Panel("Look");Settle();RevealRow(window,Page("Look"),link,"ScrollLook");Click(link);Settle();Model(95,90);
        Check(true,"reentry maintains persisted stepped value and digits");
        Panel("None");Settle();
    }
}