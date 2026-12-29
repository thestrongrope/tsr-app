using System.Buffers.Binary;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// What a quiz banner may be: a PNG or JPEG told by its content, at most 2 MB and 4000 pixels on each side. Only the header is read, which holds the size, so
/// a small file that would open as a huge picture is refused without decoding it. A file with a good header and a broken rest passes: the app then shows the title alone. Pure.
/// </summary>
internal static class BannerImage
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxSide = 4000;
    public const string TooLarge = "The banner must be 2 MB or smaller.";
    private const string NoPicture = "The banner must be a JPG or PNG picture.";

    public static Result<string> ContentType(ReadOnlySpan<byte> bytes)
    {
        var (type, size) = bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])
            ? ("image/png", PngSize(bytes))
            : ("image/jpeg", JpegSize(bytes));
        if (size is not var (width, height) || width == 0 || height == 0)
        {
            return Result.Fail<string>(NoPicture);
        }

        return width > MaxSide || height > MaxSide
            ? Result.Fail<string>($"The banner must be at most {MaxSide} pixels wide and {MaxSide} pixels high.")
            : Result.Ok(type);
    }

    // The signature, then the header chunk: its length, "IHDR", the width and the height.
    private static (uint Width, uint Height)? PngSize(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 33 && bytes[12..16].SequenceEqual("IHDR"u8)
            ? (BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]), BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]))
            : null;

    // After the start marker come segments (0xFF, a marker, the length, the data) until the frame header, which holds the size.
    private static (uint Width, uint Height)? JpegSize(ReadOnlySpan<byte> bytes)
    {
        if (bytes is not [0xFF, 0xD8, ..])
        {
            return null;
        }

        var at = 2;
        while (at + 4 <= bytes.Length && bytes[at] == 0xFF)
        {
            var marker = bytes[at + 1];
            if (marker == 0xFF)
            {
                at++;
                continue;
            }

            // C0 to CF start a frame, except the three that hold tables.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return at + 9 <= bytes.Length
                    ? (BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 5)..]))
                    : null;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 2)..]);
            if (length < 2)
            {
                return null;
            }

            at += 2 + length;
        }

        return null;
    }
}
