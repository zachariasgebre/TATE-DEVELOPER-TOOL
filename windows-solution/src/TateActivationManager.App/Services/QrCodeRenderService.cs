using System.IO;
using System.Windows.Media.Imaging;
using QRCoder;

namespace TateActivationManager.App.Services;

public static class QrCodeRenderService
{
    public static byte[] GenerateQrPngBytes(string content, int pixelsPerModule = 10)
    {
        using var generator = new QRCodeGenerator();
        using var qrData = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        var pngQr = new PngByteQRCode(qrData);
        return pngQr.GetGraphic(pixelsPerModule);
    }

    public static BitmapImage GenerateQrBitmapImage(string content, int pixelsPerModule = 10)
    {
        var pngBytes = GenerateQrPngBytes(content, pixelsPerModule);
        using var ms = new MemoryStream(pngBytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = ms;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
