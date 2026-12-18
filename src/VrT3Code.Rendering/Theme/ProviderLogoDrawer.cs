using SkiaSharp;
using VrT3Code.Domain.Models;

namespace VrT3Code.Rendering.Theme;

/// <summary>
/// Renders authentic T3 Code provider marks: Antigravity rainbow arch, Claude orange starburst, and Codex hex.
/// </summary>
public static class ProviderLogoDrawer
{
    public static void Draw(SKCanvas canvas, ProviderKind kind, float cx, float cy, float size)
    {
        switch (kind)
        {
            case ProviderKind.Antigravity:
                DrawAntigravityArch(canvas, cx, cy, size);
                break;
            case ProviderKind.ClaudeAgent:
                DrawClaudeStarburst(canvas, cx, cy, size);
                break;
            case ProviderKind.Codex:
                DrawCodexHex(canvas, cx, cy, size);
                break;
            default:
                DrawFallbackDot(canvas, cx, cy, size);
                break;
        }
    }

    public static SKColor UsageFillColor(ProviderKind kind) => kind switch
    {
        ProviderKind.Antigravity => T3Palette.UsageFillAntigravity,
        ProviderKind.ClaudeAgent => T3Palette.UsageFillClaude,
        ProviderKind.Codex => T3Palette.UsageFillCodex,
        _ => T3Palette.UsageFillAntigravity,
    };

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

    private static void DrawClaudeStarburst(SKCanvas canvas, float cx, float cy, float size)
    {
        float outer = size * 0.48f;
        float inner = size * 0.14f;
        using var paint = new SKPaint
        {
            Color = SKColor.Parse("#e8845c"),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(2.4f, size * 0.11f),
            StrokeCap = SKStrokeCap.Round,
        };

        const int rays = 8;
        for (int i = 0; i < rays; i++)
        {
            float rad = i * MathF.PI * 2f / rays;
            float dx = MathF.Cos(rad);
            float dy = MathF.Sin(rad);
            canvas.DrawLine(cx + (dx * inner), cy + (dy * inner), cx + (dx * outer), cy + (dy * outer), paint);
        }
    }

    private static void DrawCodexHex(SKCanvas canvas, float cx, float cy, float size)
    {
        float r = size * 0.44f;
        using var path = new SKPath();
        for (int i = 0; i < 6; i++)
        {
            float rad = (i * 60f - 30f) * MathF.PI / 180f;
            float px = cx + (MathF.Cos(rad) * r);
            float py = cy + (MathF.Sin(rad) * r);
            if (i == 0)
            {
                path.MoveTo(px, py);
            }
            else
            {
                path.LineTo(px, py);
            }
        }

        path.Close();

        using var stroke = new SKPaint
        {
            Color = T3Palette.TextPrimary,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(2.4f, size * 0.11f),
            StrokeJoin = SKStrokeJoin.Round,
        };
        canvas.DrawPath(path, stroke);

        using var center = new SKPaint
        {
            Color = T3Palette.TextPrimary,
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawCircle(cx, cy, r * 0.28f, center);
    }

    private static void DrawFallbackDot(SKCanvas canvas, float cx, float cy, float size)
    {
        using var paint = new SKPaint
        {
            Color = T3Palette.TextSecondary,
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawCircle(cx, cy, size * 0.25f, paint);
    }
}
