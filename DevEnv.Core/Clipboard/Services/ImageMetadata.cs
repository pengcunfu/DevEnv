using System.Buffers.Binary;
using System.Drawing;
using System.IO;

namespace DevEnv.Core.Clipboard.Services;

/// <summary>读取剪贴板图片文件的像素尺寸，PNG 直接解析 IHDR，其它格式回退到 System.Drawing。</summary>
public static class ImageMetadata
{
    private const int PngHeaderLength = 24;

    /// <summary>从 PNG 文件头（签名 + IHDR 前 16 字节）解析宽高，非 PNG 或长度不足返回 false。</summary>
    public static bool TryReadPngSize(ReadOnlySpan<byte> header, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (header.Length < PngHeaderLength)
            return false;

        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (!header[..8].SequenceEqual(signature))
            return false;
        if (header[12] != (byte)'I' || header[13] != (byte)'H' || header[14] != (byte)'D' || header[15] != (byte)'R')
            return false;

        int w = BinaryPrimitives.ReadInt32BigEndian(header[16..20]);
        int h = BinaryPrimitives.ReadInt32BigEndian(header[20..24]);
        if (w <= 0 || h <= 0)
            return false;

        width = w;
        height = h;
        return true;
    }

    /// <summary>读取图片像素尺寸；文件缺失或格式无法识别时返回 (null, null)。</summary>
    public static (int? Width, int? Height) ReadSize(string path)
    {
        try
        {
            Span<byte> header = stackalloc byte[PngHeaderLength];
            using var stream = File.OpenRead(path);
            int read = 0;
            while (read < header.Length)
            {
                int n = stream.Read(header[read..]);
                if (n == 0)
                    break;
                read += n;
            }

            if (read == header.Length && TryReadPngSize(header, out int width, out int height))
                return (width, height);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"读取 PNG 头失败: {ex.Message}");
        }

        try
        {
            using var image = Image.FromFile(path);
            return (image.Width, image.Height);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"读取图片尺寸失败: {ex.Message}");
            return (null, null);
        }
    }
}
