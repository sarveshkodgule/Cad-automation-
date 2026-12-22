using BracketCad.Core.Models;

namespace BracketCad.Core.Intent;

/// <summary>
/// Result returned by an <see cref="IIntentParser"/> implementation.
/// Extracted parameters are always re-validated by <see cref="Serialization.BracketParameterJsonLoader"/>.
/// </summary>
public sealed record IntentParseResult(
    bool IsSuccess,
    BracketParameters? Parameters,
    IReadOnlyList<string> Assumptions,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors);

/// <summary>
/// Provider-agnostic boundary for converting plain-English engineering requests
/// into strongly typed <see cref="BracketParameters"/>.
/// </summary>
public interface IIntentParser
{
    Task<IntentParseResult> ParseAsync(
        string requestText,
        BracketPolicyOptions? options = null,
        CancellationToken cancellationToken = default,
        BracketParameters? currentParameters = null);
}
