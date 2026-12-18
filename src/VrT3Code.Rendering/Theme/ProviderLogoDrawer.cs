using SkiaSharp;
using VrT3Code.Domain.Models;

namespace VrT3Code.Rendering.Theme;

/// <summary>
/// Renders every official T3 Code provider logo using exact SVG path data from ProviderSvgCatalog,
/// plus the Antigravity rainbow arch and a clean initials badge fallback for custom ACP agents.
/// </summary>
public static class ProviderLogoDrawer
{
    public static void Draw(
        SKCanvas canvas,
        ProviderKind kind,
        float cx,
        float cy,
        float size,
        string? customLabel = null,
        T3Fonts? fonts = null)
    {
        if (kind == ProviderKind.Antigravity)
        {
            DrawAntigravityArch(canvas, cx, cy, size);
            return;
        }

        if (ProviderSvgCatalog.TryGet(kind, out ProviderSvgSpec? spec) && spec is not null)
        {
            DrawSvgSpec(canvas, spec, cx, cy, size);
            return;
        }

        DrawCustomMonogram(canvas, cx, cy, size, customLabel, fonts);
    }

    public static SKColor UsageFillColor(ProviderKind kind) => kind switch
    {
        ProviderKind.Antigravity => T3Palette.UsageFillAntigravity,
        ProviderKind.ClaudeAgent or ProviderKind.Anthropic => T3Palette.UsageFillClaude,
        ProviderKind.Codex => T3Palette.UsageFillCodex,
        ProviderKind.Kiro => SKColor.Parse("#a875ff"),
        ProviderKind.Muse => SKColor.Parse("#38bdf8"),
        ProviderKind.Cursor or ProviderKind.Grok => SKColor.Parse("#cbd5e1"),
        ProviderKind.OpenCode => SKColor.Parse("#e2e8f0"),
        ProviderKind.Pi => SKColor.Parse("#94a3b8"),
        ProviderKind.Fx => SKColor.Parse("#f472b6"),
        ProviderKind.OpenRouter => SKColor.Parse("#818cf8"),
        ProviderKind.Ollama => SKColor.Parse("#a3e635"),
        _ => T3Palette.UsageFillAntigravity,
    };

    private static void DrawSvgSpec(SKCanvas canvas, ProviderSvgSpec spec, float cx, float cy, float size)
    {
        SKRect vb = spec.ViewBox;
        if (vb.Width <= 0f || vb.Height <= 0f)
        {
            return;
        }

        float scale = Math.Min(size / vb.Width, size / vb.Height);
        float drawW = vb.Width * scale;
        float drawH = vb.Height * scale;
        float offsetX = cx - (drawW * 0.5f);
        float offsetY = cy - (drawH * 0.5f);

        canvas.Save();
        canvas.Translate(offsetX, offsetY);
        canvas.Scale(scale, scale);
        canvas.Translate(-vb.Left, -vb.Top);

        foreach (SvgPathLayer layer in spec.Layers)
        {
            using var paint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
            };

            if (layer.GradientColors is { Length: > 1 })
            {
                using var shader = SKShader.CreateLinearGradient(
                    layer.GradientStart,
                    layer.GradientEnd,
                    layer.GradientColors,
                    layer.GradientStops,
                    SKShaderTileMode.Clamp);
                paint.Shader = shader;
                canvas.DrawPath(layer.Path, paint);
            }
            else
            {
                paint.Color = layer.SolidFill ?? spec.DefaultFill;
                canvas.DrawPath(layer.Path, paint);
            }
        }

        canvas.Restore();
    }

    private static void DrawAntigravityArch(SKCanvas canvas, float cx, float cy, float size)
    {
        float half = size * 0.5f;
        using var path = new SKPath();
        path.MoveTo(cx - (half * 0.82f), cy + (half * 0.72f));
        path.CubicTo(
            cx - (half * 0.22f), cy + (half * 0.15f),
            cx - (half * 0.24f), cy - (half * 0.78f),
            cx, cy - (half * 0.82f));
        path.CubicTo(
            cx + (half * 0.24f), cy - (half * 0.78f),
            cx + (half * 0.22f), cy + (half * 0.15f),
            cx + (half * 0.82f), cy + (half * 0.72f));

        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(cx - half, cy + half),
            new SKPoint(cx + half, cy - half),
            new[]
            {
                SKColor.Parse("#3b82f6"),
                SKColor.Parse("#22c55e"),
                SKColor.Parse("#eab308"),
                SKColor.Parse("#ef4444"),
            },
            new[] { 0f, 0.35f, 0.68f, 1f },
            SKShaderTileMode.Clamp);

        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(3.2f, size * 0.16f),
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            Shader = shader,
        };

        canvas.DrawPath(path, paint);
    }

    private static void DrawCustomMonogram(SKCanvas canvas, float cx, float cy, float size, string? label, T3Fonts? fonts)
    {
        float r = size * 0.48f;
        var rect = new SKRect(cx - r, cy - r, cx + r, cy + r);
        CanvasPrimitives.DrawRoundedSurface(canvas, rect, 6f, T3Palette.ElevatedSurface, T3Palette.BorderStrong, 1.2f);

        if (fonts is not null)
        {
            string initials = ExtractInitials(label);
            CanvasPrimitives.DrawCenteredText(canvas, initials, cx, cy, fonts.Badge, T3Palette.TextPrimary);
        }
    }

    private static string ExtractInitials(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return "AI";
        }

        string trimmed = label.Trim();
        return trimmed.Length >= 2
            ? trimmed[..2].ToUpperInvariant()
            : trimmed.ToUpperInvariant();
    }
}
