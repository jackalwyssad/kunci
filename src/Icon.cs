using System;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class IconBuilder
{
    [STAThread]
    static void Main()
    {
        byte[][] images = new byte[6][];
        int[] sizes = {16,24,32,48,64,256};
        for (int i=0; i<sizes.Length; i++)
        {
            int s = sizes[i];
            FrameworkElement artwork;
            using (var stream = File.OpenRead(@"src\Folder.xaml"))
                artwork = (FrameworkElement)XamlReader.Load(stream);
            artwork.Measure(new Size(s,s));
            artwork.Arrange(new Rect(0,0,s,s));
            artwork.UpdateLayout();
            var bmp = new RenderTargetBitmap(s,s,96,96,PixelFormats.Pbgra32);
            bmp.Render(artwork);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var mem = new MemoryStream()) { encoder.Save(mem); images[i] = mem.ToArray(); }
        }
        using (var writer = new BinaryWriter(File.Create(@".build\Kunci.ico")))
        {
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
            int offset = 6 + 16*sizes.Length;
            for (int i=0; i<sizes.Length; i++)
            {
                writer.Write((byte)sizes[i]); writer.Write((byte)sizes[i]); writer.Write((short)0);
                writer.Write((short)1); writer.Write((short)32);
                writer.Write(images[i].Length); writer.Write(offset); offset += images[i].Length;
            }
            foreach (var buffer in images) writer.Write(buffer);
        }
    }
}
