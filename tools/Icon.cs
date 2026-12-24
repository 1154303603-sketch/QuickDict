using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class IconBuilder {
    static void Main() {
        int[] sizes = {16,20,24,32,40,48,64,128,256};
        using (var writer = new BinaryWriter(File.Create("assets/QuickDict.ico"))) {
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
            int pos = 6 + sizes.Length * 16;
            foreach (int size in sizes) {
                using (var bmp = new Bitmap(size, size))
                using (var g = Graphics.FromImage(bmp))
                using (var buffer = new MemoryStream())
                using (var pen = new Pen(Color.White, 6.4f)) {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.ScaleTransform(size / 100f, size / 100f);
                    g.FillEllipse(new SolidBrush(Color.FromArgb(27,27,29)), 0,0,100,100);
                    // Scale only the lens around the badge center.
                    g.TranslateTransform(10f, 10f);
                    g.ScaleTransform(0.8f, 0.8f);
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    g.DrawEllipse(pen, 23,22,46,46);
                    g.DrawLine(pen,62,62,77,77);
                    bmp.Save(buffer,ImageFormat.Png);
                    writer.Write((byte)size); writer.Write((byte)size);
                    writer.Write((short)0); writer.Write((short)1); writer.Write((short)32);
                    writer.Write((int)buffer.Length); writer.Write(pos);
                    long header = writer.BaseStream.Position;
                    writer.BaseStream.Position = pos;
                    writer.Write(buffer.ToArray());
                    pos += (int)buffer.Length;
                    writer.BaseStream.Position = header;
                }
            }
        }
    }
}
