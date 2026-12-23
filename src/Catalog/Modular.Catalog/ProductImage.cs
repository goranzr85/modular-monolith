using System.Security.Cryptography;
using ErrorOr;
using Modular.Catalog.Errors;

namespace Modular.Catalog;

public sealed class ProductImage
{
    internal const int MaxBytes = 1024 * 1024;

    public string Sku { get; private set; }
    public string ContentType { get; private set; }
    public byte[] Content { get; private set; }
    public string Hash { get; private set; }

    private ProductImage(string sku, string contentType, byte[] content, string hash)
    {
        Sku = sku;
        ContentType = contentType;
        Content = content;
        Hash = hash;
    }

    internal static ErrorOr<ProductImage> Create(string sku, byte[] content)
    {
        if (content.Length > MaxBytes)
        {
            return ProductErrors.ImageTooLarge();
        }

        string? contentType = ContentTypeOf(content);

        if (contentType is null)
        {
            return ProductErrors.NotAnImage();
        }

        return new ProductImage(sku, contentType, content, HashOf(content));
    }

    internal void ReplaceWith(ProductImage image)
    {
        ContentType = image.ContentType;
        Content = image.Content;
        Hash = image.Hash;
    }

    internal static string Url(string sku, string hash) => $"/api/products/{sku}/image?v={hash}";

    private static string HashOf(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content))[..16];

    private static string? ContentTypeOf(ReadOnlySpan<byte> content)
    {
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        ReadOnlySpan<byte> jpeg = [0xFF, 0xD8, 0xFF];

        if (content.StartsWith(png))
        {
            return "image/png";
        }

        if (content.StartsWith(jpeg))
        {
            return "image/jpeg";
        }

        if (content.Length >= 12 && content.StartsWith("RIFF"u8) && content[8..].StartsWith("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }
}
