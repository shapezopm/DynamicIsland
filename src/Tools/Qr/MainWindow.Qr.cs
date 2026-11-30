using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

    void QrGenerate_Click(object sender, RoutedEventArgs e) => GenerateQr();

    void QrInput_TextChanged(object sender, RoutedEventArgs e)
    {
        if (QrInputError is null || QrGeneratedImage is null) return;
        QrInputError.Visibility = Visibility.Collapsed;
        if (QrGeneratedImage.Source is null) return;
        QrGeneratedImage.Source = null;
        QrGeneratedImage.Visibility = Visibility.Collapsed;
        QrView.Height = PillShapes[View.Qr].Height;
        UpdateTargets();
    }

    void GenerateQr()
    {
        string text = QrInput.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowQrInputError("Введите текст или ссылку");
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
            QrGeneratedImage.Visibility = Visibility.Visible;
            QrView.Height = 446;
            SetTextEntry(false);
            UpdateTargets();
        }
        catch (Exception ex) when (ex is WriterException or ArgumentException)
        {
            ShowQrInputError("Сократите текст, чтобы он поместился в QR-код");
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
        Notify(Glyph.Qr, Brushes.White, "Обведите QR-код", "Esc или правая кнопка — отмена", PickerHintSeconds, true);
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
            Notify(Glyph.Qr, _dim, "QR-код не найден", inArea ? "В выбранной области его не видно" : "На экране его не видно", force: true);
            return;
        }

        string text = found.Trim();
        bool link = Uri.TryCreate(text, UriKind.Absolute, out Uri? address)
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);
        bool copied = Copy(text);
        string title = link ? copied ? "Скопировано · клик откроет" : "Ссылка · клик откроет" : copied ? "Текст скопирован" : "QR-код";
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
