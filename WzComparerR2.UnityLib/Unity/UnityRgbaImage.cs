using System;
using WzComparerR2.UnityLib.Unity;

namespace WzComparerR2.UnityLib.Unity
{
    /// <summary>RGBA8 影像（top-down 或 bottom-up 由呼叫端約定）。</summary>
    public sealed class UnityRgbaImage
    {
        public UnityRgbaImage(int width, int height, byte[] rgba)
        {
            if (rgba == null)
            {
                throw new ArgumentNullException(nameof(rgba));
            }
            if (width <= 0 || height <= 0 || rgba.Length != width * height * 4)
            {
                throw new UnityException(string.Format(
                    "RGBA 画像の長さが一致しません: {0}x{1} には {2} bytes が必要ですが、実際は {3} です",
                    width, height, (long)width * height * 4, rgba.Length));
            }
            this.Width = width;
            this.Height = height;
            this.Rgba = rgba;
        }

        public int Width { get; private set; }
        public int Height { get; private set; }
        public byte[] Rgba { get; private set; }

        public byte[] ToPng()
        {
            return UnityTexture.ToPng(this.Width, this.Height, this.Rgba);
        }
    }
}
