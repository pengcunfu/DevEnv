using DevEnv.Core.Clipboard.Services;

namespace DevEnv.Tests;

public sealed class ImageMetadataTests
{
    private static byte[] PngHeader(int width, int height)
    {
        var header = new byte[24];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(header, 0);
        // 长度字段（4 字节）占 8..12，随后是 IHDR 标识
        header[12] = (byte)'I';
        header[13] = (byte)'H';
        header[14] = (byte)'D';
        header[15] = (byte)'R';
        header[16] = (byte)(width >> 24);
        header[17] = (byte)(width >> 16);
        header[18] = (byte)(width >> 8);
        header[19] = (byte)width;
        header[20] = (byte)(height >> 24);
        header[21] = (byte)(height >> 16);
        header[22] = (byte)(height >> 8);
        header[23] = (byte)height;
        return header;
    }

    [Fact]
    public void TryReadPngSize_reads_ihdr_width_and_height()
    {
        var header = PngHeader(1920, 1080);

        Assert.True(ImageMetadata.TryReadPngSize(header, out int width, out int height));
        Assert.Equal(1920, width);
        Assert.Equal(1080, height);
    }

    [Fact]
    public void TryReadPngSize_rejects_short_or_non_png_header()
    {
        Assert.False(ImageMetadata.TryReadPngSize(new byte[16], out _, out _));

        var notPng = PngHeader(10, 10);
        notPng[0] = 0xFF;
        Assert.False(ImageMetadata.TryReadPngSize(notPng, out _, out _));

        var zeroSize = PngHeader(0, 10);
        Assert.False(ImageMetadata.TryReadPngSize(zeroSize, out _, out _));
    }

    [Fact]
    public void TryReadPngSize_rejects_invalid_ihdr_chunk()
    {
        var header = PngHeader(10, 10);
        header[14] = (byte)'X';

        Assert.False(ImageMetadata.TryReadPngSize(header, out _, out _));
    }
}
