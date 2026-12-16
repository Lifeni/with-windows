using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WithWindows.Core.Chat;

namespace WithWindows.Core.Tests;

public class ChatImageProcessorTests
{
    [Fact]
    public async Task PrepareAsync_超过1MiB_自动压缩到限制内()
    {
        byte[] source = await CreateNoisePngAsync(1024, 1024);
        Assert.True(source.Length > ChatAttachmentStore.MaxBytes);

        ProcessedChatImage result = await ChatImageProcessor.PrepareAsync(
            source,
            "image/png",
            CancellationToken.None);

        Assert.InRange(result.Bytes.Length, 1, ChatAttachmentStore.MaxBytes);
        Assert.True(ChatAttachmentStore.IsSupportedMimeType(result.MimeType));
        Assert.True(result.Width > 0);
        Assert.True(result.Height > 0);
    }

    [Fact]
    public async Task PrepareAsync_小体积超大尺寸_仍缩到像素上限内()
    {
        byte[] source = await CreateSolidPngAsync(
            ChatImageProcessor.MaxDimension + 808,
            16);
        Assert.True(source.Length < ChatAttachmentStore.MaxBytes);

        ProcessedChatImage result = await ChatImageProcessor.PrepareAsync(
            source,
            "image/png",
            CancellationToken.None);

        Assert.True(result.Width <= ChatImageProcessor.MaxDimension);
        Assert.True(result.Height <= ChatImageProcessor.MaxDimension);
        Assert.True((long)result.Width * result.Height <= ChatImageProcessor.MaxPixels);
    }

    [Fact]
    public void FitDimensions_双约束同时生效_只按最严格约束缩放一次()
    {
        (uint width, uint height) = ChatImageProcessor.FitDimensions(
            12_000,
            12_000,
            percent: 100);

        Assert.True(width <= ChatImageProcessor.MaxDimension);
        Assert.True(height <= ChatImageProcessor.MaxDimension);
        Assert.InRange(
            (long)width * height,
            31_900_000,
            ChatImageProcessor.MaxPixels);
    }

    [Fact]
    public void FitDimensions_极限正方形取整后仍不超过像素上限()
    {
        (uint width, uint height) = ChatImageProcessor.FitDimensions(
            ChatImageProcessor.MaxDimension,
            ChatImageProcessor.MaxDimension,
            percent: 100);

        Assert.True((long)width * height <= ChatImageProcessor.MaxPixels);
        Assert.True((long)width * height > 31_900_000);
    }

    [Fact]
    public void FitDimensions_未超限时缩小百分比作用在原始尺寸上()
    {
        Assert.Equal(
            (800u, 800u),
            ChatImageProcessor.FitDimensions(4000, 4000, percent: 20));
    }

    [Fact]
    public void FitDimensions_超限时先适配上限再应用百分比()
    {
        Assert.Equal(
            (1131u, 1131u),
            ChatImageProcessor.FitDimensions(6000, 6000, percent: 20));
    }

    [Fact]
    public void FitDimensions_相邻缩放档位严格递减并受像素上限约束()
    {
        int[] percents = [100, 90, 80, 70, 60, 50, 40, 30, 25, 20];
        (uint Width, uint Height) previous = ChatImageProcessor.FitDimensions(
            8000,
            6000,
            percents[0]);

        foreach (int percent in percents.Skip(1))
        {
            (uint width, uint height) = ChatImageProcessor.FitDimensions(
                8000,
                6000,
                percent);

            Assert.True(width < previous.Width);
            Assert.True(height < previous.Height);
            Assert.True(width <= ChatImageProcessor.MaxDimension);
            Assert.True(height <= ChatImageProcessor.MaxDimension);
            Assert.True((long)width * height <= ChatImageProcessor.MaxPixels);
            previous = (width, height);
        }
    }

    [Fact]
    public void FitDimensions_超大宽度计算不溢出()
    {
        (uint width, uint height) = ChatImageProcessor.FitDimensions(
            25_000_000,
            100,
            percent: 100);

        Assert.InRange(width, 1u, (uint)ChatImageProcessor.MaxDimension);
        Assert.InRange(height, 1u, (uint)ChatImageProcessor.MaxDimension);
        Assert.True((long)width * height <= ChatImageProcessor.MaxPixels);
    }

    private static async Task<byte[]> CreateNoisePngAsync(int width, int height)
    {
        var stream = new InMemoryRandomAccessStream();
        BitmapEncoder encoder =
            await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        byte[] pixels = new byte[width * height * 4];
        new Random(42).NextBytes(pixels);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Ignore,
            (uint)width,
            (uint)height,
            96,
            96,
            pixels);
        await encoder.FlushAsync();

        stream.Seek(0);
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)stream.Size);
        byte[] result = new byte[stream.Size];
        reader.ReadBytes(result);
        return result;
    }

    private static async Task<byte[]> CreateSolidPngAsync(int width, int height)
    {
        var stream = new InMemoryRandomAccessStream();
        BitmapEncoder encoder =
            await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        byte[] pixels = new byte[width * height * 4];
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Ignore,
            (uint)width,
            (uint)height,
            96,
            96,
            pixels);
        await encoder.FlushAsync();

        stream.Seek(0);
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)stream.Size);
        byte[] result = new byte[stream.Size];
        reader.ReadBytes(result);
        return result;
    }
}
