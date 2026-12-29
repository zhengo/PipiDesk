using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace DotDesk
{
    // ICO entries are PNGs generated from the very same drawing as the live window.
    internal static class IconTool
    {
        [STAThread]
        static void Main(string[] args)
        {
            var sizes = new[] {16, 20, 24, 32, 40, 48, 64, 128, 256};
            using (var file = new BinaryWriter(File.Create(args[0])))
            {
                file.Write((short)0);
                file.Write((short)1);
                file.Write((short)sizes.Length);
                int cursor = 6 + 16 * sizes.Length;
                foreach (int size in sizes)
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(Character.Render(size)));
                    using (var data = new MemoryStream())
                    {
                        png.Save(data);
                        file.Write((byte)size);
                        file.Write((byte)size);
                        file.Write((short)0);
                        file.Write((short)1);
                        file.Write((short)32);
                        file.Write((int)data.Length);
                        file.Write(cursor);
                        long table = file.BaseStream.Position;
                        file.BaseStream.Position = cursor;
                        file.Write(data.ToArray());
                        cursor += (int)data.Length;
                        file.BaseStream.Position = table;
                    }
                }
            }
        }
    }
}
