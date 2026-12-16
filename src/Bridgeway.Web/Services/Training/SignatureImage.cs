using System.Buffers.Binary;

namespace Bridgeway.Web.Services.Training;

/// <summary>
/// A signature drawn or typed in the browser, sent as a PNG data URL. Only its pixels are kept: the printed name and
/// title always come from the signer's own account on the server, never from the request.
/// </summary>
public static class SignatureImage
{
    public const int MaxBytes = 100 * 1024;
    private const string Prefix = "data:image/png;base64,";
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public const string Missing = "Add your signature: draw it in the box or type your name.";

    /// <summary>Returns the PNG bytes, or an error a person can act on.</summary>
    public static (byte[]? Png, string? Error) Parse(string? dataUrl)
    {
        if (string.IsNullOrWhiteSpace(dataUrl)) return (null, Missing);
        if (!dataUrl.StartsWith(Prefix, StringComparison.Ordinal)) return (null, "The signature must be a PNG image.");
        if (dataUrl.Length - Prefix.Length > (MaxBytes + 2) / 3 * 4) return (null, "The signature image is too large. Clear it and sign again.");
        byte[] png;
        try { png = Convert.FromBase64String(dataUrl[Prefix.Length..]); }
        catch (FormatException) { return (null, "The signature image could not be read. Clear it and sign again."); }
        // PNG signature, then the IHDR chunk: width and height are big-endian at bytes 16 and 20.
        if (png.Length is < 33 or > MaxBytes || !png.AsSpan(0, 8).SequenceEqual(PngMagic) || !png.AsSpan(12, 4).SequenceEqual("IHDR"u8))
            return (null, "The signature image could not be read. Clear it and sign again.");
        var width = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4));
        if (width is < 100 or > 2400 || height is < 40 or > 1000) return (null, "The signature image has an unexpected size. Clear it and sign again.");
        return (png, null);
    }

    public static string DataUrl(byte[] png) => Prefix + Convert.ToBase64String(png);
}
