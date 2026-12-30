using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland;

sealed partial class WindowProbe
{
    // Navigate into the actual recording page, without launching or controlling OBS.
    int ObsRecordLayout()
    {
        Settings.Glass=false;
        surface=PlaylistSurface();
        surface.Title="DynamicIsland • isolated OBS layout";
        surface.Show();
        var obs=(ObsService)Field("_obs").GetValue(window)!;
        void Set(string name,object value)=>typeof(ObsService).GetProperty(name)!.SetValue(obs,value);
        void Check(bool condition,string label)
        {
            if(!condition) throw new InvalidOperationException(label);
            Console.WriteLine("OK "+label);
        }
        try
        {
            Set("State",ObsService.Link.Ready);
            Set("Recording",true);
            Set("Scene","01 · Экран и остров");
            Field("_hovered").SetValue(window,true);
            var open=Method("ShowPanel");
            open.Invoke(window,[Enum.Parse(open.GetParameters()[0].ParameterType,"Menu")]);
            RenderFor(500);
            var menu=PackDescendants<Button>(window.MenuView).Single(b=>PackDescendants<TextBlock>(b).Any(t=>t.Text=="Запись OBS"));
            menu.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,menu));
            Method("SyncRecord").Invoke(window,null);
            RenderFor(530);
            var page=window.RecordBigView;
            Rect Bounds(FrameworkElement el)=>el.TransformToAncestor(page).TransformBounds(new Rect(el.RenderSize));
            Check(page.IsVisible && page.ActualHeight>=126,"menu opens the expanded OBS recording page");
            double shell=((Spring)Field("_height").GetValue(window)!).Target;
            Check(Math.Abs(page.ActualHeight-shell)<1,"expanded view and pill use the same height");
            var scene=window.RecordInfo;
            Check(scene.Text=="«01 · Экран и остров»","the scene from the reported case is shown");
            var label=Bounds(window.RecordBigLabel);
            var clock=Bounds(window.RecordBigTime);
            var caption=Bounds(scene);
            Check(caption.Bottom<=page.ActualHeight-8 && caption.Right<=page.ActualWidth-24 &&
                label.Top>=42 && clock.Left>130,"label, digits and scene fit inside the shell and clear the controls");
            scene.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            Check(scene.DesiredSize.Width<=caption.Width+0.5,"the reported scene name fits without ellipsis");
            page.InvalidateMeasure();
            surface.UpdateLayout();
            CaptureIconPage("obs-record-scene");
            Set("Paused",true);
            Set("Bytes",4L<<30);
            Set("Scene",new string('Ш',140));
            typeof(ObsService).GetField("_statusDuration",Flags)!.SetValue(obs,TimeSpan.FromHours(11)+TimeSpan.FromMinutes(22)+TimeSpan.FromSeconds(33));
            Method("SyncRecord").Invoke(window,null);
            RenderFor(530);
            caption=Bounds(scene);
            clock=Bounds(window.RecordBigTime);
            Check(window.RecordBigLabel.Text=="OBS · Пауза" && window.RecordBigTime.Text=="11:22:33",
                "paused state and multi-hour timer render");
            Check(caption.Left>=144 && caption.Right<=page.ActualWidth-25 &&
                caption.Bottom<=page.ActualHeight-8 && clock.Left>=130,
                "long scene is bounded and does not overlap the controls");
            Check(Equals(scene.ToolTip,scene.Text),"full long scene remains available on hover");
            CaptureIconPage("obs-record-paused");
            return 0;
        }
        finally { surface.Close(); }
    }
}