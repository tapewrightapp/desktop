using System.Text.Json.Serialization;

namespace Tapewright.Library;

/// <summary>How useful a source has been lately.</summary>
/// <param name="Source">The source.</param>
/// <param name="Asked">How often it was asked.</param>
/// <param name="Failed">How often it could not answer.</param>
/// <param name="TypicalMs">Half of its answers came sooner than this.</param>
/// <param name="SlowMs">Nineteen of twenty answers came sooner than this.</param>
/// <param name="Found">How many editions it named.</param>
/// <param name="OnlyHere">How many of them no other source knew.</param>
public sealed record SourceFacts(string Source, int Asked, int Failed, int TypicalMs, int SlowMs, int Found, int OnlyHere);

/// <summary>Keeps answers for later, and how useful each source was.</summary>
public interface IAnswerStore
{
    /// <summary>Returns an answer that is still fresh, or null.</summary>
    IReadOnlyList<Release>? Answer(string source, string question);

    void KeepAnswer(string source, string question, IReadOnlyList<Release> releases);

    void NoteUse(string source, int ms, int found, int onlyHere, bool failed);
}

[JsonSerializable(typeof(IReadOnlyList<Release>))]
internal sealed partial class ReleaseJson : JsonSerializerContext;
