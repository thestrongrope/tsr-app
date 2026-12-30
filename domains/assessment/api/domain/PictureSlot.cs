namespace Tsr.Assessment.Api.Domain;

/// <summary>The pictures a quiz and a theme have: the banner, and the frame the winners are revealed in.</summary>
internal static class PictureSlot
{
    public const string Banner = "banner";
    public const string Frame = "frame";

    public static readonly IReadOnlyList<string> All = [Banner, Frame];

    /// <summary>The slot's picture as a refusal names it, or null when there is no such slot.</summary>
    public static string? Name(string slot) => slot switch
    {
        Banner => "The banner",
        Frame => "The winners frame",
        _ => null,
    };
}
