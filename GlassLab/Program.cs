using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.IO;
using System.Text.Json;
using System.Diagnostics;
using System.Windows.Threading;

class Lab : Window
{
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DynamicIsland","GlassLab");
    readonly StackPanel rows = new();
    readonly ComboBox modes = new() { Height=32, FontSize=14, Padding=new Thickness(9,4,0,0),
        ItemsSource=new[]{"React  /  Standard","React  /  Polar","React  /  Prominent","React  /  Shader","WPF  /  Радиальная линза","Flow  /  Краевое преломление","Flow  /  Системное стекло","WindowsLiquidGlass  /  Объём","Гибрид  /  Windows + тонировка","GPU экрана  /  Direct3D 11"} };
    readonly List<UIElement> gpuHidden = new();
    readonly TextBlock info=new(){Text="Системное размытие · яркость, цвет и блик поверх фона",Foreground=Brushes.LightSteelBlue,Margin=new Thickness(0,8,0,0)};
    readonly List<Slider> sliders = new();
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(35)};
    bool loading;
    static readonly (string title,double max,double start)[] controls = [
        ("Преломление",200,60),("Обратное преломление",200,0),("Ширина края, %",100,32),
        ("Размытие",30,4),("Аберрация",20,2),("Насыщенность, %",300,140),
        ("Яркость, %",200,88),("Тонировка, %",100,32),("Красный",255,12),("Зелёный",255,19),("Синий",255,40),
        ("Блик, %",200,80),("Направление, °",360,118),("Упругость, %",100,15),
        ("Радиус линзы",150,90),("Смещение линзы",160,60),("Глубина, %",200,40),
        ("Свет от курсора, %",100,18),("Радиус света",400,80),("Затемнение края, %",100,0),
        ("Интервал, мс · 0 = авто",500,66),("Светлый фон, %",100,0),("Отступ линзы",32,0),
        ("Тень X",30,0),("Тень Y",30,4),("Тень, %",100,0)];
    static Process parent;
    [STAThread] static void Main(string[] args)
    {
        Directory.CreateDirectory(Folder);
        var lab=new Lab();
        if(args.Length>0){
            parent=Process.GetProcessById(int.Parse(args[0]));
            _=Task.Run(async ()=>{
                while(await Console.In.ReadLineAsync() is string line)
                    if(line=="fallback")await lab.Dispatcher.InvokeAsync(()=>{
                        if(lab.modes.SelectedIndex==9){
                            lab.modes.SelectedIndex=8;
                            lab.info.Text="Direct3D недоступен · включено стекло Windows";
                        }
                    });
            });
            parent.EnableRaisingEvents=true;
            parent.Exited+=(_,_)=>lab.Dispatcher.BeginInvoke(lab.Close);
        }
        new Application().Run(lab);
    }
    Lab()
    {
        Title="Glass Lab  ·  Dynamic Island"; Width=416; Height=Math.Min(800,SystemParameters.WorkArea.Height-30);
        MinWidth=365; MinHeight=400; Left=SystemParameters.WorkArea.Right-Width-32; Top=SystemParameters.WorkArea.Top+16;
        Background=new SolidColorBrush(Color.FromRgb(25,26,31)); Foreground=Brushes.White;
        FontFamily=new FontFamily("Segoe UI"); FontSize=13;
        var root=new DockPanel{Margin=new Thickness(20,16,20,16)}; Content=root;
        var head=new StackPanel(); DockPanel.SetDock(head,Dock.Top); root.Children.Add(head);
        head.Children.Add(new TextBlock{Text="Glass Lab",FontSize=26,FontWeight=FontWeights.SemiBold});
        head.Children.Add(new TextBlock{Text="Изменения видны на острове до закрытия окна",Foreground=Brushes.Silver,Margin=new Thickness(0,3,0,14)});
        head.Children.Add(modes);
        head.Children.Add(info);
        var buttons=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(0,10,0,12)};
        head.Children.Add(buttons);
        void ActionButton(string name,Action action){
            var b=new Button{Content=name,Margin=new Thickness(2),Height=30,Background=new SolidColorBrush(Color.FromRgb(220,225,240)),BorderThickness=new Thickness(0)};
            b.Click+=(_,_)=>action(); buttons.Children.Add(b);
        }
        string Slot()=>Path.Combine(Folder,modes.SelectedIndex+".json");
        ActionButton("Сохранить",()=>File.WriteAllText(Slot(),JsonSerializer.Serialize(Values())));
        ActionButton("Вернуть",()=>LoadMode(true));
        ActionButton("Сбросить",()=>LoadMode(false));
        root.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        foreach(var (title,max,start) in controls){
            var i=sliders.Count;
            int from=rows.Children.Count;
            if(i is 0 or 5 or 11 or 19 or 20 or 23)
                rows.Children.Add(new TextBlock{Text=i switch{0=>"Оптика",5=>"Цвет",11=>"Свет и форма",19=>"Край",20=>"Фон",_=>"Тень"},FontSize=16,Foreground=Brushes.Orange,Margin=new Thickness(0,10,0,6)});
            var line=new DockPanel{Margin=new Thickness(0,2,14,0)};
            var label=new TextBlock{Foreground=Brushes.LightSteelBlue};
            DockPanel.SetDock(label,Dock.Right); line.Children.Add(label); line.Children.Add(new TextBlock{Text=title}); rows.Children.Add(line);
            var slider=new Slider{Maximum=max,Minimum=i is 23 or 24?-30:0,TickFrequency=i is 3 or 4 ? .1 : 1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Margin=new Thickness(0,3,12,5)};
            slider.ValueChanged+=(_,_)=>{label.Text=slider.Value.ToString("0.#"); if(!loading)timer.Start();};
            label.Text="0"; sliders.Add(slider); rows.Children.Add(slider);
            bool obsolete=i is 13 or 17 or 18;
            for(int j=from;j<rows.Children.Count;j++){
                if(obsolete)rows.Children[j].Visibility=Visibility.Collapsed;
                else if(i is not (6 or 7 or 8 or 9 or 10 or 11 or 12 or 21) && !(i==5 && j==from))gpuHidden.Add(rows.Children[j]);
            }
        }
        timer.Tick+=(_,_)=>{timer.Stop(); Console.WriteLine(JsonSerializer.Serialize(Values()));Console.Out.Flush();};
        modes.SelectionChanged+=(_,_)=>LoadMode(true);
        modes.SelectedIndex=8;
    }
    double[] Values()=>[(double)modes.SelectedIndex,..sliders.Select(s=>s.Value)];
    void LoadMode(bool saved){
        loading=true;
        var mode=modes.SelectedIndex;
        info.Text=mode==9?"Размытие Direct3D · без линзы и реакции на курсор":"Системное размытие · яркость, цвет и блик поверх фона";
        info.Visibility=mode>=8?Visibility.Visible:Visibility.Collapsed;
        foreach(var element in gpuHidden)element.Visibility=mode>=8?Visibility.Collapsed:Visibility.Visible;
        if(mode==9){
            sliders[3].Visibility=Visibility.Visible;
            rows.Children[rows.Children.IndexOf(sliders[3])-1].Visibility=Visibility.Visible;
        }
        if(rows.Parent is ScrollViewer scroll)scroll.ScrollToTop();
        sliders[6].Maximum=mode>=8?100:200;
        var v=controls.Select(c=>c.start).ToArray();

        if(mode==4){v[0]=100;v[3]=1;v[4]=1;v[5]=100;v[7]=12;}
        if(mode==5){v[0]=28;v[3]=6;v[7]=22;v[11]=100;}
        if(mode==7){v[0]=15;v[2]=20;v[3]=12;v[5]=150;v[6]=92;}
        var file=Path.Combine(Folder,mode+".json");
        if(mode==8 && saved && !File.Exists(file))file=Path.Combine(Folder,"9.json");
        if(mode>=8 && saved && !File.Exists(file))file=Path.Combine(Folder,"0.json");
        if(saved && File.Exists(file))try{var a=JsonSerializer.Deserialize<double[]>(File.ReadAllText(file));if(a?.Length==v.Length+1)v=a[1..];}catch(JsonException){}
        if(mode>=8 && (!saved || !File.Exists(file)))v[11]=0;
        if(mode>=8)foreach(int i in new[]{0,1,2,4,13,14,15,16,17,18,19,20,22,23,24,25})v[i]=0;
        for(int i=0;i<v.Length;i++){
            sliders[i].Value=v[i];
            sliders[i].IsEnabled=mode==6?i is 7 or 8 or 9 or 10 or 11 or 12 or 21 or 23 or 24 or 25:
                i switch {15=>mode==4,16=>mode==7,_=>true};
        }
        loading=false; timer.Start();
    }
}
