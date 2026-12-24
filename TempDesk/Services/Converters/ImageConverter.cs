using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TempDesk.Services.Converters;

public static class ImageConverter
{
    public static void Write(Stream destination, BitmapSource source, bool jpeg)
    {
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder { QualityLevel = 92 } : new PngBitmapEncoder();
        if (jpeg)
            source = Flatten(source);
        encoder.Frames.Add(BitmapFrame.Create(source));
        encoder.Save(destination);
    }

    private static BitmapSource Flatten(BitmapSource image)
    {
        int width = image.PixelWidth, height = image.PixelHeight;
        int stride = checked(width * 4);
        var source = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var pixels = new byte[checked(stride * height)];
        source.CopyPixels(pixels, stride, 0);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int white = 255 - pixels[i + 3];
            for (int c = 0; c < 3; c++)
                pixels[i + c] = (byte)Math.Min(255, pixels[i + c] + white);
            pixels[i + 3] = 255;
        }
        var result = BitmapSource.Create(width, height, image.DpiX, image.DpiY, PixelFormats.Bgr32, null, pixels, stride);
        result.Freeze();
        return result;
    }
}
