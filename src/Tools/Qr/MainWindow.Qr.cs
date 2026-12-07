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
            ShowQrInputError("Сократите текст, чтобы он поместился в QR-код");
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
        bool looked = false;
        try
        {
            await Task.Delay(MenuHideTime);
            Int32Rect? area = pickArea ? await PickAreaAsync() : QrReader.Desktop;
            if (area is { } chosen)
            {
                found = await Task.Run(() => QrReader.Read(chosen));
                looked = true;
            }
        }
        catch (Exception ex)
        {
            App.Log(ex);
        }
        finally
        {
            _readingQr = false;
        }
        if (looked) ShowQr(found, pickArea);
    }

    async Task<Int32Rect?> PickAreaAsync()
    {
        var picker = new AreaPicker(QrReader.Desktop);
        _pickingArea = true;
        Notify(Glyph.Qr, Brushes.White, "РћР±РІРµРґРёС‚Рµ QR-РєРѕРґ", "Esc РёР»Рё РїСЂР°РІР°СЏ РєРЅРѕРїРєР° вЂ” РѕС‚РјРµРЅР°", PickerHintSeconds, true);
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
            Notify(Glyph.Qr, _dim, "QR-РєРѕРґ РЅРµ РЅР°Р№РґРµРЅ", inArea ? "Р’ РІС‹Р±СЂР°РЅРЅРѕР№ РѕР±Р»Р°СЃС‚Рё РµРіРѕ РЅРµ РІРёРґРЅРѕ" : "РќР° СЌРєСЂР°РЅРµ РµРіРѕ РЅРµ РІРёРґРЅРѕ", force: true);
            return;
        }

        string text = found.Trim();
        bool link = Uri.TryCreate(text, UriKind.Absolute, out Uri? address)
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);
        bool copied = Copy(text);
        string title = link ? copied ? "РЎРєРѕРїРёСЂРѕРІР°РЅРѕ В· РєР»РёРє РѕС‚РєСЂРѕРµС‚" : "РЎСЃС‹Р»РєР° В· РєР»РёРє РѕС‚РєСЂРѕРµС‚" : copied ? "РўРµРєСЃС‚ СЃРєРѕРїРёСЂРѕРІР°РЅ" : "QR-РєРѕРґ";
        Notify(Glyph.Qr, Brushes.White, title, text.ReplaceLineEndings(" "), QrNoticeSeconds, true, open: link ? () => OpenLink(address!) : null);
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
