using System.Text.Json.Serialization;

namespace BracketCad.Core.Models;

/// <summary>
/// Strictly typed input parameters for a parametric L-bracket.
/// All linear dimensions are in millimetres.
/// </summary>
public sealed record BracketParameters
{
    [JsonPropertyName("leg1LengthMm")]
    public double Leg1LengthMm { get; init; }

    [JsonPropertyName("leg2LengthMm")]
    public double Leg2LengthMm { get; init; }

    [JsonPropertyName("widthMm")]
    public double WidthMm { get; init; }

    [JsonPropertyName("thicknessMm")]
    public double ThicknessMm { get; init; }

    /// <summary>
    /// Inner bend radius in millimetres.
    /// May only be omitted when <see cref="BracketPolicyOptions.AllowDefaultBendRadiusToThickness"/> is explicitly enabled.
    /// </summary>
    [JsonPropertyName("bendRadiusMm")]
    public double BendRadiusMm { get; init; }

    [JsonPropertyName("holeDiameterMm")]
    public double HoleDiameterMm { get; init; }

    [JsonPropertyName("holesPerLeg")]
    public int HolesPerLeg { get; init; }
}
