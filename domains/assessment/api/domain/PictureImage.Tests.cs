using NUnit.Framework;

namespace Tsr.Assessment.Api.Domain;

[TestFixture]
public sealed class PictureImageTests
{
    private const string NoPicture = "The banner must be a JPG or PNG picture.";
    private const string TooWide = "The banner must be at most 4000 pixels wide and 4000 pixels high.";

    private static byte[] Png(int width, int height) =>
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52,
        .. BigEndian(width), .. BigEndian(height), 8, 2, 0, 0, 0, 0, 0, 0, 0,
    ];

    private static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    // A JFIF segment first, as cameras and editors write, then the frame of the given kind (C0 baseline, C2 progressive).
    private static byte[] Jpeg(int width, int height, byte frame = 0xC0) =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0, 6, 1, 2, 3, 4,
        0xFF, frame, 0, 11, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 1, 0x11, 0,
        0xFF, 0xD9,
    ];

    [Test]
    public void A_png_and_a_jpeg_are_told_by_their_content()
    {
        Assert.That(PictureImage.ContentType(Png(1600, 400), "The banner").Value, Is.EqualTo("image/png"));
        Assert.That(PictureImage.ContentType(Jpeg(1600, 400), "The banner").Value, Is.EqualTo("image/jpeg"));
        Assert.That(PictureImage.ContentType(Jpeg(1600, 400, 0xC2), "The banner").Value, Is.EqualTo("image/jpeg"));
        Assert.That(PictureImage.ContentType(Png(4000, 4000), "The banner").Value, Is.EqualTo("image/png"));
    }

    [Test]
    public void A_refusal_names_the_picture_of_its_slot()
    {
        Assert.That(PictureImage.ContentType([], PictureSlot.Name("frame")!).Error, Is.EqualTo("The winners frame must be a JPG or PNG picture."));
        Assert.That(PictureImage.TooLarge(PictureSlot.Name("banner")!), Is.EqualTo("The banner must be 2 MB or smaller."));
        Assert.That(PictureSlot.Name("poster"), Is.Null);
    }

    [Test]
    public void Anything_else_is_no_picture()
    {
        byte[][] others =
        [
            [],
            "GIF89a, renamed to banner.png"u8.ToArray(),
            "<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray(),
            Png(1600, 400)[..20],
            Png(0, 400),
            [0xFF, 0xD8, 0xFF],
            [0xFF, 0xD8, 0xFF, 0xD9],
            [0xFF, 0xD8, 0xFF, 0xE0, 0xFF, 0xFF],
            Jpeg(1600, 400)[..15],
            Jpeg(1600, 0),
        ];

        foreach (var bytes in others)
        {
            Assert.That(PictureImage.ContentType(bytes, "The banner").Error, Is.EqualTo(NoPicture), Convert.ToHexString(bytes));
        }
    }

    [Test]
    public void A_picture_larger_than_the_limit_on_either_side_is_refused_however_small_its_file()
    {
        foreach (var bytes in new[] { Png(4001, 400), Png(400, 4001), Png(int.MaxValue, 400), Jpeg(4001, 400), Jpeg(400, 60000) })
        {
            Assert.That(PictureImage.ContentType(bytes, "The banner").Error, Is.EqualTo(TooWide), Convert.ToHexString(bytes));
        }
    }
}
