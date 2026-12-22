namespace BracketCad.Core.Validation;

/// <summary>
/// Structured description of a single deterministic DFM or geometric constraint violation.
/// </summary>
public sealed record DesignViolation(
    string RuleId,
    string Parameter,
    string Message,
    string ActualValue,
    string ExpectedCondition,
    string Guidance);

/// <summary>
/// Custom exception thrown when one or more DFM rules fail.
/// Collects all violations in a single validation pass instead of stopping on the first failure.
/// </summary>
public sealed class DesignRuleException : Exception
{
    public IReadOnlyList<DesignViolation> Violations { get; }

    public DesignRuleException(IReadOnlyList<DesignViolation> violations)
        : base(BuildMessage(violations))
    {
        Violations = violations;
    }

    public DesignRuleException(DesignViolation violation)
        : this([violation])
    {
    }

    private static string BuildMessage(IReadOnlyList<DesignViolation> violations)
    {
        if (violations.Count == 0)
        {
            return "Design rule validation failed.";
        }

        var lines = violations.Select(v => $"[{v.RuleId}] {v.Message} (actual: {v.ActualValue}; expected: {v.ExpectedCondition})");
        return $"DFM validation failed with {violations.Count} violation(s): {string.Join(" | ", lines)}";
    }
}
