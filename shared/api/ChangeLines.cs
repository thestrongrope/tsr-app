using System.Text.Json.Serialization;

namespace Tsr.Shared.Api;

/// <summary>
/// One thing that a change asked for through an AI app does, in words, with the old and new values and the members it names.
/// <paramref name="Confirm"/> is the same in short, which the app sends back to make it; only a change that sends messages has one, and it is not stored.
/// </summary>
public sealed record ChangeLine(string Text, string? Old, string? New, IReadOnlyList<int> Members, [property: JsonIgnore] string? Confirm = null);

/// <summary>What came of the changes, or why one was refused: <paramref name="Failed"/> is its number, from 1, and 0 when none in particular. <paramref name="Messages"/> is how many members are sent a message.</summary>
public sealed record ChangeResult(IReadOnlyList<ChangeLine> Lines, string? Refusal, int Failed, int Messages = 0);
