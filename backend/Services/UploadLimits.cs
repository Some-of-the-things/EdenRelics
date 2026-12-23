namespace Eden_Relics_BE.Services;

public static class UploadLimits
{
    /// <summary>Largest request accepted unless a route raises it with [RequestSizeLimit].</summary>
    public const long DefaultRequestBytes = 2L * 1024 * 1024;

    /// <summary>The care photo tool sends its picture as text: 8M characters plus the rest.</summary>
    public const long CarePhotoRequestBytes = 9L * 1024 * 1024;

    /// <summary>A 10 MB receipt plus its form wrapping.</summary>
    public const long ReceiptRequestBytes = 11L * 1024 * 1024;

    public const long MaxUploadBytes = 4L * 1024 * 1024 * 1024;

    public const string MaxUploadDisplay = "4 GB";

    public const long ImageResizeWarnBytes = 10L * 1024 * 1024;

    public const long LogoResizeWarnBytes = 5L * 1024 * 1024;
}
