using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using ZXing;
using ZXing.QrCode;

namespace DynamicIsland;

public partial class MainWindow
{
    const double QrNoticeSeconds = 7, PickerHintSeconds = 600;
    static readonly TimeSpan MenuHideTime = TimeSpan.FromMilliseconds(600);
    static readonly TimeSpan PickerHideTime = TimeSpan.FromMilliseconds(150);
    static readonly TimeSpan FocusSettleTime = TimeSpan.FromSeconds(3);

    bool _readingQr, _pickingArea;
    bool _qrCanGenerate;
    DateTime _focusSettlesAt;

    bool IsFocusUnsettled => _pickingArea || DateTime.UtcNow < _focusSettlesAt;

    void QrRow_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Qr);

    void QrScreen_Click(object sender, RoutedEventArgs e) => ReadQr(false);

    async void QrClipboard_Click(object sender, RoutedEventArgs e)
    {
        if (_readingQr) return;
        _readingQr = true;
        try
        {
            if (Clipboard.GetImage() is not { } image)
            {
                Notify(Glyph.Qr, _dim, IslandLocale.T("qr.noImage", "В буфере нет картинки"), IslandLocale.T("qr.copyImage", "Скопируйте изображение с QR-кодом"), force: true);
                return;
            }
            int width = image.PixelWidth, height = image.PixelHeight;
            var pixels = new byte[QrReader.BufferSize(width,height)];
            new FormatConvertedBitmap(image,PixelFormats.Bgr32,null,0).CopyPixels(pixels,width*4,0);
            string? found = await Task.Run(() => QrReader.DecodePixels(pixels,width,height));
            if (string.IsNullOrWhiteSpace(found))
                Notify(Glyph.Qr, _dim, IslandLocale.T("qr.notFound", "QR-код не найден"), IslandLocale.T("qr.select", "Попробуйте выделить код на экране"), force: true);
            else ShowQr(found, false);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notify(Glyph.Qr, _dim, IslandLocale.T("qr.imageError", "Не удалось прочитать картинку"), IslandLocale.T("qr.crop", "Попробуйте меньший фрагмент"), force: true);
        }
        finally { _readingQr = false; }
    }

    void QrArea_Click(object sender, RoutedEventArgs e) => ReadQr(true);

    void QrInput_Click(object sender, MouseButtonEventArgs e)
    {
        if (_textEntryOpen) return;
        e.Handled = true;
        SetTextEntry(true, QrInput);
    }

    void QrInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !e.IsRepeat) GenerateQr();
        else if (e.Key == Key.Escape) SetTextEntry(false);
        else return;
        e.Handled = true;
    }

    void QrGenerate_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        GenerateQr();
    }

    void QrInput_TextChanged(object sender, RoutedEventArgs e)
    {
        if (QrInputError is null || QrGeneratedImage is null) return;
        bool canGenerate = !string.IsNullOrWhiteSpace(QrInput.Text);
        if (_qrCanGenerate != canGenerate)
        {
            _qrCanGenerate = canGenerate;
            QrGenerateButton.BeginAnimation(OpacityProperty, new DoubleAnimation
            {
                From = QrGenerateButton.Opacity,
                To = canGenerate ? 1 : 0.72,
                Duration = TimeSpan.FromMilliseconds(240),
            });
        }
        QrInputError.Visibility = Visibility.Collapsed;
        if (!_qrResultOpen) return;
        SetQrResult(false);
    }

    void GenerateQr()
    {
        string text = QrInput.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            QrInputError.Visibility = Visibility.Collapsed;
            SetTextEntry(true, QrInput);
            return;
        }

        try
        {
            const int size = 256;
            var writer = new BarcodeWriterPixelData
            {
                Format = BarcodeFormat.QR_CODE,
                Options = new QrCodeEncodingOptions { Width = size, Height = size, Margin = 4, CharacterSet = "UTF-8" },
            };
            var pixels = writer.Write(text);
            QrGeneratedImage.Source = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96,
                PixelFormats.Bgra32, null, pixels.Pixels, pixels.Width * 4);
            QrInputError.Visibility = Visibility.Collapsed;
            SetTextEntry(false);
            SetQrResult(true);
        }
        catch (Exception ex) when (ex is WriterException or ArgumentException)
        {
            ShowQrInputError(IslandLocale.T("qr.shorter", "Сократите текст, чтобы он поместился в QR-код"));
        }
    }

    bool _qrResultOpen;

    void SetQrResult(bool open)
    {
        if (_qrResultOpen == open) return;
        _qrResultOpen = open;
        if (open)
        {
            QrView.Height = QrTargetHeight;
            QrResult.Visibility = Visibility.Visible;
        }
        if (_view != View.Qr) return;

        if (SystemParameters.ClientAreaAnimation) _height.Tune(125, 23);
        else _height.Snap(QrTargetHeight);
        UpdateQrReveal(_height.Value);
        UpdateTargets();
    }

    double QrTargetHeight => PillShapes[View.Qr].Height + (_qrResultOpen ? QrResult.Height : 0);

    void UpdateQrReveal(double height)
    {
        if (QrResult.Visibility != Visibility.Visible) return;
        double reveal = Math.Clamp((height - PillShapes[View.Qr].Height) / QrResult.Height, 0, 1);
        QrResult.Opacity = Smooth(Math.Clamp((reveal - 0.12) / 0.7, 0, 1));
        if (!_qrResultOpen && reveal == 0)
        {
            QrResult.Visibility = Visibility.Collapsed;
            QrView.Height = QrTargetHeight;
        }
    }

    void ShowQrInputError(string text)
    {
        QrInputError.Text = text;
        QrInputError.Visibility = Visibility.Visible;
    }

    async void ReadQr(bool pickArea)
    {
        if (_readingQr) return;

        _readingQr = true;
        ShowPanel(Panel.None);
        string? found = null;
        bool looked = false, cancelled = false;
        try
        {
            await Task.Delay(MenuHideTime);
            Int32Rect? area = pickArea ? await PickAreaAsync() : QrReader.Desktop;
            if (!pickArea && _displays.Length > 0)
            {
                Rect r = Home.Bounds;
                area = new Int32Rect((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
            }
            cancelled = area is null;
            if (area is { } chosen)
            {
                var hits=await Task.Run(()=>QrReader.Scan(chosen));
                if(hits.Length>1)
                {
                    found=ChooseCode(chosen,hits);
                    if(found==null)return;
                }
                else found=hits.FirstOrDefault()?.Text;
                looked = true;
            }
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notify(Glyph.Qr, _dim, IslandLocale.T("qr.screenError", "Не удалось считать экран"), IslandLocale.T("qr.select", "Попробуйте выделить область"), force: true);
        }
        finally
        {
            _readingQr = false;
        }
        if (looked) ShowQr(found, pickArea);
        else if (cancelled && _panel == Panel.None) { ShowPanel(Panel.Qr); ResyncPointer(LongCollapseDelay); }
    }

    async Task<Int32Rect?> PickAreaAsync()
    {
        var picker = new AreaPicker(QrReader.Desktop);
        _pickingArea = true;
        Notify(Glyph.Qr, Brushes.White, IslandLocale.T("qr.select", "Обведите QR-код"), IslandLocale.T("qr.cancelGesture", "Esc или правая кнопка — отмена"), PickerHintSeconds, true);
        try
        {
            picker.ShowDialog();
        }
        finally
        {
            _pickingArea = false;
            _focusSettlesAt = DateTime.UtcNow + FocusSettleTime;
            EndTransient();
        }
        if (picker.Picked != null) await Task.Delay(PickerHideTime);
        return picker.Picked;
    }

    void ShowQr(string? found, bool inArea)
    {
        if (string.IsNullOrWhiteSpace(found))
        {
            Notify(Glyph.Qr, _dim, IslandLocale.T("qr.notFound", "QR-код не найден"), inArea ? IslandLocale.T("qr.inArea", "В выбранной области его не видно") : IslandLocale.T("qr.onScreen", "На экране его не видно"), force: true);
            return;
        }

        string text = found.Trim();
        bool link = Uri.TryCreate(text, UriKind.Absolute, out Uri? address)
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);
        bool copied = Copy(text);
        string title = copied ? IslandLocale.T("tool.copied", "Текст скопирован") : IslandLocale.T("xaml.qrCode", "QR-код");
        if (link) title = (copied ? IslandLocale.T("tool.copied", "Скопировано") : IslandLocale.T("tool.open", "Открыть")) + " · " + address!.IdnHost;
        Notify(Glyph.Qr, Brushes.White, title, text.ReplaceLineEndings(" "), QrNoticeSeconds, true, open: link ? () => OpenLink(address!) : null);
    }

    string? ChooseCode(Int32Rect area, ZXing.Result[] results)
    {
        var canvas=new System.Windows.Controls.Canvas { Background=new SolidColorBrush(Color.FromArgb(95,0,0,0)) };
        var overlay=new Window {Owner=this,WindowStyle=WindowStyle.None,AllowsTransparency=true,ShowInTaskbar=false,
            ResizeMode=ResizeMode.NoResize,Topmost=true,Background=Brushes.Transparent,Content=canvas};
        string? selected=null;
        overlay.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)overlay.Close();};
        overlay.MouseRightButtonUp+=(_,_)=>overlay.Close();
        overlay.SourceInitialized+=(_,_)=>{
            Native.MoveAndSize(new System.Windows.Interop.WindowInteropHelper(overlay).Handle,area.X,area.Y,area.Width,area.Height);
            double dpi=VisualTreeHelper.GetDpi(overlay).DpiScaleX;
            for(int j=0;j<results.Length;j++)
            {
                var hit=results[j];
                var pts=hit.ResultPoints;
                if(pts==null || pts.Length==0)continue;
                double x=pts.Min(p=>p.X),y=pts.Min(p=>p.Y);
                var b=new System.Windows.Controls.Button {Content=$"QR {j+1}",FontSize=14,Foreground=Brushes.White,
                    Background=new SolidColorBrush(Color.FromArgb(88,0,0,0)), BorderBrush=Brushes.LightGreen,BorderThickness=new(3),
                    Width=Math.Max(48,(pts.Max(p=>p.X)-x+24)/dpi),Height=Math.Max(40,(pts.Max(p=>p.Y)-y+24)/dpi)};
                System.Windows.Controls.Canvas.SetLeft(b,(x-12)/dpi);
                System.Windows.Controls.Canvas.SetTop(b,(y-12)/dpi);
                b.Click+=(_,_)=>{selected=hit.Text;overlay.Close();};
                canvas.Children.Add(b);
            }
        };
        overlay.ShowDialog();
        return selected;
    }

    static bool Copy(string text)
    {
        try
        {
            Clipboard.SetDataObject(text, true);
            return true;
        }
        catch (Exception ex)
        {
            App.Log(ex);
            return false;
        }
    }

    static void OpenLink(Uri address)
    {
        try { Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { App.Log(ex); }
    }
}
