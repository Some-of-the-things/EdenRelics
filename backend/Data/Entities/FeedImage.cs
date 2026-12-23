namespace Eden_Relics_BE.Data.Entities;

/// <summary>
/// A JPEG copy of one of our WebP product images, for shopping feeds. Pinterest's ad specs accept
/// only JPEG and PNG, and every product image is stored as WebP. Rebuilt as needed, so
/// hard-deleted.
/// </summary>
public class FeedImage : BaseEntity, IHardDeletable
{
    /// <summary>The WebP image the copy was made from.</summary>
    public required string SourceUrl { get; set; }

    /// <summary>Where the JPEG copy is served.</summary>
    public required string JpegUrl { get; set; }
}
