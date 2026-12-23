namespace BracketCad.Core.Models;

/// <summary>
/// A sheet metal with its density and the DFM limits that apply to it.
/// Bend-radius limits are typical starting values; confirm them with the material supplier or bending shop.
/// </summary>
public sealed record Material(string Id, string Name, double DensityGPerCm3, DfmRules Rules)
{
    /// <summary>Mild steel uses exactly the assignment's rules.</summary>
    public static Material MildSteel { get; } = new("mild-steel", "Mild Steel", 7.85, DfmRules.Assignment);

    public static IReadOnlyList<Material> All { get; } =
    [
        MildSteel,
        new("stainless-304", "Stainless 304", 8.00, new DfmRules { MinBendRadiusFactor = 1.0 }),
        // 6061-T6 cracks when bent sharply. Published minimums range from 3T to 6T or more; this is the low end.
        new("aluminum-6061", "Aluminum 6061-T6", 2.70, new DfmRules { MinBendRadiusFactor = 3.0 })
    ];

    public static Material? Find(string? id) =>
        All.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));
}
