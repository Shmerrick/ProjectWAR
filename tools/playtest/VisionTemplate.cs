using System;
using System.Drawing;
using System.Drawing.Imaging;

public static class VisionTemplate
{
    static Rectangle Bounds(Bitmap image, double[] region)
    {
        if (region == null || region.Length != 4 || !(region[0] >= 0 && region[1] >= 0 &&
            region[2] <= 1 && region[3] <= 1 && region[0] < region[2] && region[1] < region[3]))
            throw new ArgumentException("Invalid normalized template rectangle.");
        return Rectangle.FromLTRB((int)(image.Width * region[0]), (int)(image.Height * region[1]),
            (int)Math.Ceiling(image.Width * region[2]), (int)Math.Ceiling(image.Height * region[3]));
    }

    public static void Crop(string frame, double[] region, string destination)
    {
        using (var image = new Bitmap(frame))
        using (var tile = image.Clone(Bounds(image, region), PixelFormat.Format24bppRgb))
        using (var file = System.IO.File.Open(destination, System.IO.FileMode.CreateNew))
            tile.Save(file, ImageFormat.Png);
    }

    public static double Difference(string frame, double[] region, string reference)
    {
        using (var image = new Bitmap(frame))
            return Difference(image, region, reference);
    }

    public static double Difference(Bitmap image, double[] region, string reference)
    {
        using (var tile = image.Clone(Bounds(image, region), PixelFormat.Format24bppRgb))
        using (var expected = new Bitmap(reference))
        using (var a = new Bitmap(tile, 32, 32))
        using (var b = new Bitmap(expected, 32, 32)) {
            double sum = 0;
            int low = 255, high = 0;
            for (int y = 0; y < 32; y++) {
                for (int x = 0; x < 32; x++) {
                    Color observed = a.GetPixel(x, y), target = b.GetPixel(x, y);
                    int red = observed.R - target.R, green = observed.G - target.G, blue = observed.B - target.B;
                    sum += red * red + green * green + blue * blue;
                    int brightness = (target.R + target.G + target.B) / 3;
                    low = Math.Min(low, brightness);
                    high = Math.Max(high, brightness);
                }
            }
            if (high - low < 12) throw new ArgumentException("Choose a template with a distinctive visible feature.");
            return Math.Sqrt(sum / (32 * 32 * 3)) / 255.0;
        }
    }
}
