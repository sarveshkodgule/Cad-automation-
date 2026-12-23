using System.Text;
using BracketCad.Core.Drawing;
using BracketCad.Core.Geometry;
using BracketCad.Core.Intent;
using BracketCad.Core.Models;
using BracketCad.Core.Validation;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            status = "error",
            errors = new[] { "Unexpected server error while processing CAD request." }
        });
    });
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
    }
});

app.MapPost("/api/generate", async (GenerateRequest request, CancellationToken ct) =>
{
    var material = request.Material is null ? Material.MildSteel : Material.Find(request.Material);
    if (material is null)
    {
        return Results.BadRequest(new { status = "input_error", errors = new[] { $"Unknown material '{request.Material}'." } });
    }

    var rules = request.Rules ?? material.Rules;
    if (rules.FindErrors() is { Count: > 0 } ruleErrors)
    {
        return Results.BadRequest(new { status = "input_error", errors = ruleErrors });
    }

    var options = new BracketPolicyOptions
    {
        DefaultWidthMm = request.DefaultWidthMm ?? BracketPolicyOptions.AssignmentDefaultWidthMm,
        AllowDefaultBendRadiusToThickness = request.AllowDefaultBendRadiusToThickness,
        MaterialDensityGPerCm3 = material.DensityGPerCm3,
        Rules = rules
    };

    BracketParameters parameters;
    IReadOnlyList<string> assumptions = [];
    IReadOnlyList<string> warnings = [];
    string sourceMode;

    if (!string.IsNullOrWhiteSpace(request.Text))
    {
        sourceMode = request.CurrentParameters is not null ? "natural_language_update" : "natural_language";
        var repoRoot = FindRepositoryRoot();
        var parser = PythonIntentParserClient.CreateDefault(repoRoot);
        var parsed = await parser.ParseAsync(request.Text, options, ct, request.CurrentParameters);
        warnings = parsed.Warnings;
        assumptions = parsed.Assumptions;

        if (!parsed.IsSuccess || parsed.Parameters is null)
        {
            return Results.BadRequest(new
            {
                status = "parse_error",
                sourceMode,
                assumptions,
                warnings,
                errors = parsed.Errors
            });
        }

        parameters = parsed.Parameters;
    }
    else if (request.Parameters is not null)
    {
        sourceMode = "structured_json";
        parameters = request.Parameters;
    }
    else
    {
        return Results.BadRequest(new
        {
            status = "input_error",
            errors = new[] { "Provide either 'text' (plain English) or 'parameters' (numeric values)." }
        });
    }

    var validation = DesignValidator.Validate(parameters, rules);
    if (!validation.IsValid || validation.HoleLayout is null)
    {
        return Results.UnprocessableEntity(new
        {
            status = "invalid",
            sourceMode,
            message = "DFM validation failed — no CAD files were generated.",
            parameters,
            assumptions,
            warnings,
            rules,
            violationCount = validation.Violations.Count,
            violations = validation.Violations
        });
    }

    var tempDir = Path.Combine(Path.GetTempPath(), $"bracketcad-web-{Guid.NewGuid():N}");
    try
    {
        var model = new LBracketMeshGenerator().Generate(parameters, validation.HoleLayout, tempDir, options);
        var drawing = new DrawingGenerator().Generate(parameters, validation.HoleLayout, model.Mass, tempDir);

        var stlText = await File.ReadAllTextAsync(model.StlPath, Encoding.UTF8, ct);
        var objText = await File.ReadAllTextAsync(model.ObjPath, Encoding.UTF8, ct);
        var dxfText = await File.ReadAllTextAsync(drawing.DxfPath, Encoding.UTF8, ct);

        return Results.Ok(new
        {
            status = "generated",
            sourceMode,
            parameters,
            assumptions,
            warnings,
            rules,
            holeLayout = validation.HoleLayout,
            mass = model.Mass,
            manifold = model.Manifold,
            boundingBox = model.BoundingBox,
            layers = drawing.Layers,
            stlText,
            objText,
            dxfText
        });
    }
    finally
    {
        if (Directory.Exists(tempDir))
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
});

app.MapGet("/api/materials", () => Results.Ok(Material.All));

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", service = "BracketCad.Web" }));

app.Run();

static string FindRepositoryRoot()
{
    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir is not null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "BracketCad.sln")))
        {
            return dir.FullName;
        }
        dir = dir.Parent;
    }

    return Directory.GetCurrentDirectory();
}

internal sealed record GenerateRequest(
    string? Text,
    BracketParameters? Parameters,
    BracketParameters? CurrentParameters = null,
    double? DefaultWidthMm = null,
    bool AllowDefaultBendRadiusToThickness = true,
    string? Material = null,
    DfmRules? Rules = null);
