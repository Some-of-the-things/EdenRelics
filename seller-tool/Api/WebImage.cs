using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;

namespace EdenRelics.SellerTool.Api;

/// <summary>
/// The only way images from outside should be decoded. ImageSharp picks its decoder from a file's
/// contents, not its name, so a TIFF called photo.jpg reaches the TIFF decoder, which has known
/// memory-safety flaws in 3.1.12 (fixed in 3.2.0, which needs a licence key to build). Here only
/// the formats we accept have a decoder; anything else throws UnknownImageFormatException.
/// </summary>
public static class WebImage
{
    private static readonly DecoderOptions Options = new()
    {
        Configuration = new Configuration(
            new JpegConfigurationModule(),
            new PngConfigurationModule(),
            new WebpConfigurationModule(),
            new GifConfigurationModule()),
    };

    public static Task<Image> LoadAsync(Stream stream, CancellationToken ct = default) =>
        Image.LoadAsync(Options, stream, ct);
}
