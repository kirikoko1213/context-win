using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ContextWin.Services;

/// <summary>
/// Produces the frosted-glass backdrop for the switcher panel: captures the screen area
/// behind the panel while the panel is still invisible, downsamples it and applies a
/// three-pass box blur (a good Gaussian approximation). The blurred image is tiny
/// (~300 px wide) and gets stretched over the panel behind a translucent dark tint.
/// Any failure simply returns null, in which case the panel falls back to its solid dark
/// background.
/// </summary>
public static class ScreenBackdrop
{
    private const int DefaultRadius = 12;

    public static BitmapSource? CaptureBlurred(int x, int y, int width, int height)
    {
        if (width < 8 || height < 8) return null;

        try
        {
            using var source = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(source))
            {
                try
                {
                    graphics.CopyFromScreen(x, y, 0, 0, new Size(width, height),
                        CopyPixelOperation.SourceCopy | CopyPixelOperation.CaptureBlt);
                }
                catch
                {
                    // Some environments reject CAPTUREBLT; a plain copy is enough here
                    // because the overlay itself is fully transparent at this moment.
                    graphics.CopyFromScreen(x, y, 0, 0, new Size(width, height), CopyPixelOperation.SourceCopy);
                }
            }

            return Blur(source, DefaultRadius);
        }
        catch
        {
            return null;
        }
    }

    internal static BitmapSource? Blur(Bitmap source, int radius)
    {
        // Downsample to roughly 300 px wide regardless of DPI: the result is blurred
        // anyway, and this keeps capture/blur well under a frame while producing a soft,
        // large-radius frost when stretched back over the panel.
        int factor = Math.Max(1, (int)Math.Round(source.Width / 300.0));
        int sw = source.Width / factor;
        int sh = source.Height / factor;
        if (sw < 4 || sh < 4) return null;

        int count = sw * sh;
        var r = new float[count];
        var g = new float[count];
        var b = new float[count];

        // Downsample by sampling the centre of each block straight from the locked bitmap.
        // The following blur removes any aliasing, so this is far cheaper than averaging
        // every source pixel and keeps the whole capture+blur step within a few milliseconds.
        var rect = new System.Drawing.Rectangle(0, 0, source.Width, source.Height);
        BitmapData data = source.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            unsafe
            {
                byte* basePtr = (byte*)data.Scan0;
                int half = factor / 2;
                for (int by = 0; by < sh; by++)
                {
                    int sy = Math.Min(by * factor + half, source.Height - 1);
                    byte* row = basePtr + (long)sy * data.Stride;
                    for (int bx = 0; bx < sw; bx++)
                    {
                        int sx = Math.Min(bx * factor + half, source.Width - 1);
                        byte* pixel = row + sx * 4;
                        int index = by * sw + bx;
                        b[index] = pixel[0];
                        g[index] = pixel[1];
                        r[index] = pixel[2];
                    }
                }
            }
        }
        finally
        {
            source.UnlockBits(data);
        }

        int blurRadius = Math.Max(1, radius);
        for (int pass = 0; pass < 3; pass++)
        {
            BoxBlur(r, sw, sh, blurRadius);
            BoxBlur(g, sw, sh, blurRadius);
            BoxBlur(b, sw, sh, blurRadius);
        }

        var output = new byte[count * 4];
        for (int i = 0; i < count; i++)
        {
            output[i * 4] = ToByte(b[i]);
            output[i * 4 + 1] = ToByte(g[i]);
            output[i * 4 + 2] = ToByte(r[i]);
            output[i * 4 + 3] = 255;
        }

        BitmapSource bitmap = BitmapSource.Create(
            sw, sh, 96, 96, PixelFormats.Bgra32, null, output, sw * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static byte ToByte(float value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);

    private static void BoxBlur(float[] channel, int width, int height, int radius)
    {
        var temp = new float[channel.Length];
        int window = radius * 2 + 1;

        // Horizontal pass.
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            float sum = 0f;
            for (int k = -radius; k <= radius; k++)
            {
                sum += channel[row + Math.Clamp(k, 0, width - 1)];
            }

            for (int x = 0; x < width; x++)
            {
                temp[row + x] = sum / window;
                int addIndex = row + Math.Min(x + radius + 1, width - 1);
                int removeIndex = row + Math.Max(x - radius, 0);
                sum += channel[addIndex] - channel[removeIndex];
            }
        }

        // Vertical pass (reads temp, writes back into channel).
        for (int x = 0; x < width; x++)
        {
            float sum = 0f;
            for (int k = -radius; k <= radius; k++)
            {
                sum += temp[Math.Clamp(k, 0, height - 1) * width + x];
            }

            for (int y = 0; y < height; y++)
            {
                channel[y * width + x] = sum / window;
                int addIndex = Math.Min(y + radius + 1, height - 1) * width + x;
                int removeIndex = Math.Max(y - radius, 0) * width + x;
                sum += temp[addIndex] - temp[removeIndex];
            }
        }
    }
}
