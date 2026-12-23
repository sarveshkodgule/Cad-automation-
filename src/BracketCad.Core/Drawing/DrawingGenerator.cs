using System.Globalization;
using BracketCad.Core.Geometry;
using BracketCad.Core.Models;
using IxMilia.Dxf;
using IxMilia.Dxf.Entities;

namespace BracketCad.Core.Drawing;

/// <summary>
/// Result metadata produced by <see cref="DrawingGenerator"/>.
/// </summary>
public sealed record DrawingGenerationResult(
    string DxfPath,
    IReadOnlyList<string> Layers,
    double SheetWidthMm,
    double SheetHeightMm,
    double CalculatedMassGrams,
    double AnnotationOffsetMm);

/// <summary>
/// Generates a layered 2D orthographic manufacturing drawing in DXF format (millimetres)
/// using <see cref="IxMilia.Dxf"/>.
///
/// Exact four required layers:
///   - VISIBLE_EDGES: L-profile outlines, bend arcs, tangent transition, top-view outline, hole circles.
///   - CENTERLINES: hole center marks, leg symmetry axis, and bend center mark.
///   - DIMENSIONS: extension lines, dimension lines, arrows, and labels (L1, L2, T, R, W, D, spacing).
///   - TITLE_BLOCK: drawing border and bottom-right metadata block with parameters and steel mass.
/// </summary>
public sealed class DrawingGenerator
{
    public const string LayerVisibleEdges = "VISIBLE_EDGES";
    public const string LayerCenterlines = "CENTERLINES";
    public const string LayerDimensions = "DIMENSIONS";
    public const string LayerTitleBlock = "TITLE_BLOCK";

    public static readonly IReadOnlyList<string> RequiredLayers =
    [
        LayerVisibleEdges,
        LayerCenterlines,
        LayerDimensions,
        LayerTitleBlock
    ];

    public DrawingGenerationResult Generate(
        BracketParameters parameters,
        HoleLayout holeLayout,
        MassReport massReport,
        string outputDirectory,
        string fileName = "bracket.dxf")
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(holeLayout);
        ArgumentNullException.ThrowIfNull(massReport);

        Directory.CreateDirectory(outputDirectory);
        var dxfPath = Path.Combine(outputDirectory, fileName);

        var dxf = new DxfFile();
        dxf.Header.Version = DxfAcadVersion.R2000;
        dxf.Header.DefaultDrawingUnits = DxfUnits.Millimeters;

        EnsureLayer(dxf, LayerVisibleEdges, DxfColor.FromIndex(7), "CONTINUOUS");
        EnsureLayer(dxf, LayerCenterlines, DxfColor.FromIndex(1), "CENTER");
        EnsureLayer(dxf, LayerDimensions, DxfColor.FromIndex(4), "CONTINUOUS");
        EnsureLayer(dxf, LayerTitleBlock, DxfColor.FromIndex(3), "CONTINUOUS");

        var l1 = parameters.Leg1LengthMm;
        var l2 = parameters.Leg2LengthMm;
        var w = parameters.WidthMm;
        var t = parameters.ThicknessMm;
        var r = parameters.BendRadiusMm;
        var outerR = r + t;
        var d = parameters.HoleDiameterMm;

        // Dynamic annotation sizing scaled proportionally to bracket dimensions (clean across 100-400 mm).
        var refSize = Math.Max(l1, Math.Max(l2, w));
        var textH = Math.Clamp(refSize * 0.032, 3.0, 14.0);
        var dimOffset = textH * 2.8;
        var arrowSize = textH * 0.7;
        var viewGap = Math.Max(textH * 10.0, refSize * 0.28);
        var margin = Math.Max(textH * 6.5, dimOffset * 2.2);

        // Title block dimensions (bottom-right corner of sheet).
        var titleBlockW = Math.Max(textH * 34.0, l2 * 1.15);
        var titleBlockH = textH * 11.5;

        // View origins (Front left, Side middle showing Leg1 holes, Top right showing Leg2 holes)
        var frontX = margin;
        var frontY = margin + titleBlockH + (textH * 3.0);

        var sideX = frontX + l2 + viewGap;
        var sideY = frontY;

        var topX = sideX + w + viewGap;
        var topY = frontY + Math.Max(0.0, (l1 - w) / 2.0);

        // Compute sheet bounds cleanly enclosing all three orthographic views, dimensions, and title block.
        var contentRight = Math.Max(topX + l2 + dimOffset + (textH * 6.0), frontX + titleBlockW + margin);
        var sheetWidth = contentRight + margin;
        var sheetHeight = Math.Max(frontY + l1, topY + w) + dimOffset + margin + (textH * 2.0);

        // 1. FRONT VIEW (L-profile showing L1, L2, T, R)
        DrawFrontView(dxf, frontX, frontY, l1, l2, t, r, outerR, textH, dimOffset, arrowSize);

        // 2. SIDE VIEW (Vertical leg Leg1: Width W, N hole circles, centerlines, spacing)
        DrawSideView(dxf, sideX, sideY, w, l1, outerR, d, holeLayout, textH, dimOffset, arrowSize);

        // 3. TOP VIEW (Horizontal leg Leg2: Width W, N hole circles, centerlines, D and spacing)
        DrawTopView(dxf, topX, topY, l2, w, outerR, d, holeLayout, textH, dimOffset, arrowSize);

        // 3. BORDER & TITLE BLOCK
        DrawTitleBlock(dxf, sheetWidth, sheetHeight, titleBlockW, titleBlockH, textH, parameters, massReport);

        dxf.Save(dxfPath);

        return new DrawingGenerationResult(
            DxfPath: dxfPath,
            Layers: RequiredLayers,
            SheetWidthMm: sheetWidth,
            SheetHeightMm: sheetHeight,
            CalculatedMassGrams: massReport.MassGrams,
            AnnotationOffsetMm: dimOffset);
    }

    private static void DrawFrontView(
        DxfFile dxf,
        double ox,
        double oy,
        double l1,
        double l2,
        double t,
        double r,
        double outerR,
        double textH,
        double dimOffset,
        double arrowSize)
    {
        var cx = ox + outerR;
        var cy = oy + outerR;

        // Outer profile lines
        AddLine(dxf, LayerVisibleEdges, ox, oy + outerR, ox, oy + l1); // vertical outer left
        AddLine(dxf, LayerVisibleEdges, ox, oy + l1, ox + t, oy + l1); // vertical top cap
        AddLine(dxf, LayerVisibleEdges, ox + t, oy + l1, ox + t, oy + outerR); // vertical inner
        AddLine(dxf, LayerVisibleEdges, ox + outerR, oy, ox + l2, oy); // horizontal outer bottom
        AddLine(dxf, LayerVisibleEdges, ox + l2, oy, ox + l2, oy + t); // horizontal right cap
        AddLine(dxf, LayerVisibleEdges, ox + l2, oy + t, ox + outerR, oy + t); // horizontal inner

        // Curved bend arcs (180 deg to 270 deg in X-Y drawing plane)
        dxf.Entities.Add(new DxfArc(new DxfPoint(cx, cy, 0), outerR, 180.0, 270.0) { Layer = LayerVisibleEdges });
        dxf.Entities.Add(new DxfArc(new DxfPoint(cx, cy, 0), r, 180.0, 270.0) { Layer = LayerVisibleEdges });

        // Bend center crosshair on CENTERLINES
        var mark = Math.Max(textH * 0.9, r * 0.5);
        AddLine(dxf, LayerCenterlines, cx - mark, cy, cx + mark, cy);
        AddLine(dxf, LayerCenterlines, cx, cy - mark, cx, cy + mark);

        // View label
        AddText(dxf, LayerDimensions, ox, oy - dimOffset - (textH * 2.4), textH * 1.15, "FRONT VIEW (L-PROFILE)");

        // Dimension L1 (vertical, left of profile)
        DrawVerticalDimension(dxf, ox - dimOffset, oy, oy + l1, ox, textH, arrowSize, $"L1 = {l1:0.##} mm");

        // Dimension L2 (horizontal, below profile)
        DrawHorizontalDimension(dxf, ox, ox + l2, oy - dimOffset, oy, textH, arrowSize, $"L2 = {l2:0.##} mm");

        // Dimension T (top edge thickness callout)
        AddLine(dxf, LayerDimensions, ox + t, oy + l1, ox + t + (dimOffset * 0.6), oy + l1 + (dimOffset * 0.35));
        AddText(dxf, LayerDimensions, ox + t + (dimOffset * 0.65), oy + l1 + (dimOffset * 0.25), textH, $"T = {t:0.##} mm");

        // Dimension R (inner bend radius leader)
        var radAngle = 225.0 * Math.PI / 180.0;
        var arcPtX = cx + (r * Math.Cos(radAngle));
        var arcPtY = cy + (r * Math.Sin(radAngle));
        var leaderX = cx + (textH * 2.6);
        var leaderY = cy + (textH * 2.2);
        AddLine(dxf, LayerDimensions, arcPtX, arcPtY, leaderX, leaderY);
        AddText(dxf, LayerDimensions, leaderX + (textH * 0.3), leaderY, textH, $"R = {r:0.##} mm");
    }

    private static void DrawSideView(
        DxfFile dxf,
        double ox,
        double oy,
        double w,
        double l1,
        double outerR,
        double d,
        HoleLayout holeLayout,
        double textH,
        double dimOffset,
        double arrowSize)
    {
        // Outer rectangle (W x L1)
        AddLine(dxf, LayerVisibleEdges, ox, oy, ox + w, oy);
        AddLine(dxf, LayerVisibleEdges, ox + w, oy, ox + w, oy + l1);
        AddLine(dxf, LayerVisibleEdges, ox + w, oy + l1, ox, oy + l1);
        AddLine(dxf, LayerVisibleEdges, ox, oy + l1, ox, oy);

        // Bend tangent transition line at z = R + T
        AddLine(dxf, LayerVisibleEdges, ox, oy + outerR, ox + w, oy + outerR);

        // Vertical symmetry centerline along Leg1 width center (W / 2)
        var midX = ox + (w / 2.0);
        var ext = textH * 1.2;
        AddLine(dxf, LayerCenterlines, midX, oy - ext, midX, oy + l1 + ext);

        // Leg1 mounting hole circles + center marks
        var holeRadius = d / 2.0;
        var mark = holeRadius + (textH * 0.55);
        foreach (var hole in holeLayout.Leg1Holes)
        {
            var hy = oy + hole.DistanceFromOuterCornerMm;
            dxf.Entities.Add(new DxfCircle(new DxfPoint(midX, hy, 0), holeRadius) { Layer = LayerVisibleEdges });
            AddLine(dxf, LayerCenterlines, midX - mark, hy, midX + mark, hy);
            AddLine(dxf, LayerCenterlines, midX, hy - mark, midX, hy + mark);
        }

        // View label
        AddText(dxf, LayerDimensions, ox, oy - dimOffset - (textH * 2.4), textH * 1.15, "SIDE VIEW (LEG 1)");

        // Width W below side view
        DrawHorizontalDimension(dxf, ox, ox + w, oy - dimOffset, oy, textH, arrowSize, $"W = {w:0.##} mm");

        // First hole position C1 from the outer bend corner, on its own row so it never collides with P1
        var firstHoleY = oy + holeLayout.Leg1Holes[0].DistanceFromOuterCornerMm;
        DrawVerticalDimension(dxf, ox + w + (2.0 * dimOffset), oy, firstHoleY, ox + w, textH, arrowSize, $"C1 = {holeLayout.Leg1Holes[0].DistanceFromOuterCornerMm:0.##} mm");

        // Vertical hole spacing P1 (when N >= 2)
        if (holeLayout.Leg1Holes.Count >= 2 && holeLayout.Leg1SpacingMm is double spacing)
        {
            var h0y = oy + holeLayout.Leg1Holes[0].DistanceFromOuterCornerMm;
            var h1y = oy + holeLayout.Leg1Holes[1].DistanceFromOuterCornerMm;
            DrawVerticalDimension(dxf, ox + w + dimOffset, h0y, h1y, ox + w, textH, arrowSize, $"P1 = {spacing:0.##} mm");
        }
    }

    private static void DrawTopView(
        DxfFile dxf,
        double ox,
        double oy,
        double l2,
        double w,
        double outerR,
        double d,
        HoleLayout holeLayout,
        double textH,
        double dimOffset,
        double arrowSize)
    {
        // Outer rectangle (L2 x W)
        AddLine(dxf, LayerVisibleEdges, ox, oy, ox + l2, oy);
        AddLine(dxf, LayerVisibleEdges, ox + l2, oy, ox + l2, oy + w);
        AddLine(dxf, LayerVisibleEdges, ox + l2, oy + w, ox, oy + w);
        AddLine(dxf, LayerVisibleEdges, ox, oy + w, ox, oy);

        // Bend tangent transition line on VISIBLE_EDGES
        AddLine(dxf, LayerVisibleEdges, ox + outerR, oy, ox + outerR, oy + w);

        // Leg symmetry centerline across width W/2
        var midY = oy + (w / 2.0);
        var ext = textH * 1.2;
        AddLine(dxf, LayerCenterlines, ox - ext, midY, ox + l2 + ext, midY);

        // Mounting holes on Leg2 (visible circles + center marks)
        var holeRadius = d / 2.0;
        var mark = holeRadius + (textH * 0.55);
        foreach (var hole in holeLayout.Leg2Holes)
        {
            var hx = ox + hole.DistanceFromOuterCornerMm;
            dxf.Entities.Add(new DxfCircle(new DxfPoint(hx, midY, 0), holeRadius) { Layer = LayerVisibleEdges });
            AddLine(dxf, LayerCenterlines, hx - mark, midY, hx + mark, midY);
            AddLine(dxf, LayerCenterlines, hx, midY - mark, hx, midY + mark);
        }

        // View label
        AddText(dxf, LayerDimensions, ox, oy - (2.0 * dimOffset) - (textH * 2.4), textH * 1.15, "TOP VIEW (WIDTH & HOLES)");

        // Dimension W (vertical, right of top view)
        DrawVerticalDimension(dxf, ox + l2 + dimOffset, oy, oy + w, ox + l2, textH, arrowSize, $"W = {w:0.##} mm");

        // Hole diameter callout D (first hole)
        var firstHole = holeLayout.Leg2Holes[0];
        var fhx = ox + firstHole.DistanceFromOuterCornerMm;
        AddLine(dxf, LayerDimensions, fhx, midY + holeRadius, fhx + (textH * 1.4), oy + w + (dimOffset * 0.55));
        AddText(
            dxf,
            LayerDimensions,
            fhx + (textH * 1.6),
            oy + w + (dimOffset * 0.45),
            textH,
            $"{holeLayout.Leg2Holes.Count}x D = {d:0.##} mm");

        // First hole position C from the outer bend corner, on its own row below the spacing dimension
        DrawHorizontalDimension(dxf, ox, fhx, oy - (2.0 * dimOffset), oy, textH, arrowSize, $"C = {firstHole.DistanceFromOuterCornerMm:0.##} mm");

        // Hole spacing dimension below top view (when N >= 2)
        if (holeLayout.Leg2Holes.Count >= 2 && holeLayout.Leg2SpacingMm is double spacing)
        {
            var h0x = ox + holeLayout.Leg2Holes[0].DistanceFromOuterCornerMm;
            var h1x = ox + holeLayout.Leg2Holes[1].DistanceFromOuterCornerMm;
            DrawHorizontalDimension(dxf, h0x, h1x, oy - dimOffset, oy, textH, arrowSize, $"P = {spacing:0.##} mm");
        }
    }

    private static void DrawTitleBlock(
        DxfFile dxf,
        double sheetWidth,
        double sheetHeight,
        double blockWidth,
        double blockHeight,
        double textH,
        BracketParameters parameters,
        MassReport massReport)
    {
        var pad = textH * 0.8;

        // Outer drawing border
        AddLine(dxf, LayerTitleBlock, 0, 0, sheetWidth, 0);
        AddLine(dxf, LayerTitleBlock, sheetWidth, 0, sheetWidth, sheetHeight);
        AddLine(dxf, LayerTitleBlock, sheetWidth, sheetHeight, 0, sheetHeight);
        AddLine(dxf, LayerTitleBlock, 0, sheetHeight, 0, 0);

        // Bottom-right title block box
        var bx0 = sheetWidth - blockWidth;
        var by0 = 0.0;
        var bx1 = sheetWidth;
        var by1 = blockHeight;

        AddLine(dxf, LayerTitleBlock, bx0, by0, bx1, by0);
        AddLine(dxf, LayerTitleBlock, bx1, by0, bx1, by1);
        AddLine(dxf, LayerTitleBlock, bx1, by1, bx0, by1);
        AddLine(dxf, LayerTitleBlock, bx0, by1, bx0, by0);

        // Internal horizontal dividers
        var rowH = blockHeight / 4.0;
        for (var i = 1; i <= 3; i++)
        {
            AddLine(dxf, LayerTitleBlock, bx0, by0 + (rowH * i), bx1, by0 + (rowH * i));
        }

        var inv = CultureInfo.InvariantCulture;
        AddText(dxf, LayerTitleBlock, bx0 + pad, by0 + (rowH * 3) + (pad * 0.7), textH * 1.1, "PARAMETRIC L-BRACKET (UNITS: mm)");
        AddText(
            dxf,
            LayerTitleBlock,
            bx0 + pad,
            by0 + (rowH * 2) + (pad * 0.7),
            textH * 0.9,
            string.Format(inv, "L1={0:0.##}  L2={1:0.##}  W={2:0.##}  T={3:0.##}  R={4:0.##}", parameters.Leg1LengthMm, parameters.Leg2LengthMm, parameters.WidthMm, parameters.ThicknessMm, parameters.BendRadiusMm));
        AddText(
            dxf,
            LayerTitleBlock,
            bx0 + pad,
            by0 + rowH + (pad * 0.7),
            textH * 0.9,
            string.Format(inv, "HOLES: {0}/LEG ({1} TOTAL)  D={2:0.##} mm", parameters.HolesPerLeg, parameters.HolesPerLeg * 2, parameters.HoleDiameterMm));
        AddText(
            dxf,
            LayerTitleBlock,
            bx0 + pad,
            by0 + (pad * 0.7),
            textH * 0.9,
            string.Format(inv, "{0} ({1:0.##} g/cm3) | MASS: {2:0.##} g ({3:0.###} kg)", massReport.MaterialName, massReport.DensityGPerCm3, massReport.MassGrams, massReport.MassKilograms));
    }

    private static void DrawHorizontalDimension(
        DxfFile dxf,
        double x0,
        double x1,
        double dimY,
        double refY,
        double textH,
        double arrowSize,
        string label)
    {
        // Extension lines
        AddLine(dxf, LayerDimensions, x0, refY, x0, dimY - (textH * 0.4));
        AddLine(dxf, LayerDimensions, x1, refY, x1, dimY - (textH * 0.4));
        // Dimension line
        AddLine(dxf, LayerDimensions, x0, dimY, x1, dimY);
        // Arrow ticks
        AddLine(dxf, LayerDimensions, x0, dimY, x0 + arrowSize, dimY + (arrowSize * 0.35));
        AddLine(dxf, LayerDimensions, x0, dimY, x0 + arrowSize, dimY - (arrowSize * 0.35));
        AddLine(dxf, LayerDimensions, x1, dimY, x1 - arrowSize, dimY + (arrowSize * 0.35));
        AddLine(dxf, LayerDimensions, x1, dimY, x1 - arrowSize, dimY - (arrowSize * 0.35));
        // Label centered above the line, or just past its end when the span is too short for the text
        var fits = LabelFits(label, x1 - x0, textH);
        var labelX = fits ? ((x0 + x1) / 2.0) - (label.Length * textH * 0.25) : x1 + (textH * 0.6);
        AddText(dxf, LayerDimensions, labelX, fits ? dimY + (textH * 0.45) : dimY - (textH * 0.4), textH, label);
    }

    private static void DrawVerticalDimension(
        DxfFile dxf,
        double dimX,
        double y0,
        double y1,
        double refX,
        double textH,
        double arrowSize,
        string label)
    {
        // Extension lines
        var extensionEnd = dimX + (Math.Sign(dimX - refX) * textH * 0.4);
        AddLine(dxf, LayerDimensions, refX, y0, extensionEnd, y0);
        AddLine(dxf, LayerDimensions, refX, y1, extensionEnd, y1);
        // Dimension line
        AddLine(dxf, LayerDimensions, dimX, y0, dimX, y1);
        // Arrow ticks
        AddLine(dxf, LayerDimensions, dimX, y0, dimX + (arrowSize * 0.35), y0 + arrowSize);
        AddLine(dxf, LayerDimensions, dimX, y0, dimX - (arrowSize * 0.35), y0 + arrowSize);
        AddLine(dxf, LayerDimensions, dimX, y1, dimX + (arrowSize * 0.35), y1 - arrowSize);
        AddLine(dxf, LayerDimensions, dimX, y1, dimX - (arrowSize * 0.35), y1 - arrowSize);
        // Rotated text starts at its insertion point: center it, or start just past the end of a short span
        var fits = LabelFits(label, y1 - y0, textH);
        var labelY = fits ? ((y0 + y1) / 2.0) - (label.Length * textH * 0.25) : y1 + (textH * 0.6);
        AddText(dxf, LayerDimensions, fits ? dimX - (textH * 0.6) : dimX + (textH * 0.4), labelY, textH, label, rotationDeg: 90.0);
    }

    private static bool LabelFits(string label, double span, double textH) => label.Length * textH * 0.6 <= span;

    private static void EnsureLayer(DxfFile dxf, string name, DxfColor color, string lineTypeName)
    {
        if (dxf.Layers.Any(l => string.Equals(l.Name, name, StringComparison.Ordinal)))
        {
            return;
        }

        dxf.Layers.Add(new DxfLayer(name, color) { LineTypeName = lineTypeName });
    }

    private static void AddLine(DxfFile dxf, string layer, double x0, double y0, double x1, double y1)
    {
        dxf.Entities.Add(new DxfLine(new DxfPoint(x0, y0, 0), new DxfPoint(x1, y1, 0)) { Layer = layer });
    }

    private static void AddText(DxfFile dxf, string layer, double x, double y, double height, string value, double rotationDeg = 0.0)
    {
        dxf.Entities.Add(new DxfText(new DxfPoint(x, y, 0), height, value)
        {
            Layer = layer,
            Rotation = rotationDeg
        });
    }
}
