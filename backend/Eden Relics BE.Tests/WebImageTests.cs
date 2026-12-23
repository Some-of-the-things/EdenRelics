using System.Net;
using System.Net.Http.Headers;
using Eden_Relics_BE.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Tiff;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using static Eden_Relics_BE.Tests.Helpers;

namespace Eden_Relics_BE.Tests;

public class WebImageTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Dictionary<string, IImageEncoder> Encoders = new()
    {
        ["jpeg"] = new JpegEncoder(),
        ["png"] = new PngEncoder(),
        ["webp"] = new WebpEncoder(),
        ["gif"] = new GifEncoder(),
        ["tiff"] = new TiffEncoder(),
        ["bmp"] = new BmpEncoder(),
    };

    private static MemoryStream Encoded(string format)
    {
        using Image<Rgba32> image = new(60, 40);
        MemoryStream stream = new();
        image.Save(stream, Encoders[format]);
        stream.Position = 0;
        return stream;
    }

    [Theory]
    [InlineData("jpeg")]
    [InlineData("png")]
    [InlineData("webp")]
    [InlineData("gif")]
    public async Task ReadsThePhotoFormatsWeAccept(string format)
    {
        using MemoryStream stream = Encoded(format);
        using Image image = await WebImage.LoadAsync(stream);
        Assert.Equal((60, 40), (image.Width, image.Height));
    }

    [Theory]
    [InlineData("tiff")]
    [InlineData("bmp")]
    public async Task RefusesEverythingElse(string format)
    {
        using MemoryStream stream = Encoded(format);
        await Assert.ThrowsAsync<UnknownImageFormatException>(() => WebImage.LoadAsync(stream));
    }

    [Fact]
    public async Task ProductUpload_RefusesATiffNamedJpg()
    {
        HttpClient admin = factory.CreateClient();
        await RegisterAdmin(admin, factory, "webimage-admin@test.com");
        using MemoryStream tiff = Encoded("tiff");
        using MultipartFormDataContent form = new();
        ByteArrayContent file = new(tiff.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", "photo.jpg");

        HttpResponseMessage response = await admin.PostAsync("/api/products/upload-image", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
