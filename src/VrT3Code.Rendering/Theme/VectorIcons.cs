using SkiaSharp;

namespace VrT3Code.Rendering.Theme;

/// <summary>
/// Crisp vector icon primitives matching T3 Code's Lucide iconography (server rack, dashed spinner,
/// check circle, shield, stop circle, wrench, checklist, brain, microphone, chevron, close, plus).
/// </summary>
public static class VectorIcons
{
    public static void DrawPlus(SKCanvas canvas, float cx, float cy, float radius, SKColor color, float strokeWidth = 4f)
    {
        using var paint = CreateStroke(color, strokeWidth);
        canvas.DrawLine(cx - radius, cy, cx + radius, cy, paint);
        canvas.DrawLine(cx, cy - radius, cx, cy + radius, paint);
    }

    public static void DrawCloseX(SKCanvas canvas, float cx, float cy, float halfSize, SKColor color, float strokeWidth = 2.8f)
    {
        using var paint = CreateStroke(color, strokeWidth);
        canvas.DrawLine(cx - halfSize, cy - halfSize, cx + halfSize, cy + halfSize, paint);
        canvas.DrawLine(cx + halfSize, cy - halfSize, cx - halfSize, cy + halfSize, paint);
    }

    public static void DrawServerRack(SKCanvas canvas, float x, float y, float size, SKColor color)
    {
        using var stroke = CreateStroke(color, 2f);
        float boxH = size * 0.42f;
        var top = new SKRect(x, y, x + size, y + boxH);
        var bot = new SKRect(x, y + size - boxH, x + size, y + size);
        canvas.DrawRoundRect(top, 3f, 3f, stroke);
        canvas.DrawRoundRect(bot, 3f, 3f, stroke);

        using var dot = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };
        canvas.DrawCircle(x + 4.5f, top.MidY, 1.5f, dot);
        canvas.DrawCircle(x + 4.5f, bot.MidY, 1.5f, dot);
    }

    public static void DrawDashedSpinner(SKCanvas canvas, float cx, float cy, float radius, SKColor color, long nowMs)
    {
        using var paint = CreateStroke(color, 2.6f);
        const int segments = 8;
        float baseAngle = (nowMs % 1800L) / 1800f * 360f;
        var rect = new SKRect(cx - radius, cy - radius, cx + radius, cy + radius);

        for (int i = 0; i < segments; i++)
        {
            float start = baseAngle + (i * (360f / segments));
            canvas.DrawArc(rect, start, 24f, false, paint);
        }
    }

    public static void DrawCheckCircle(SKCanvas canvas, float cx, float cy, float radius, SKColor color)
    {
        using var stroke = CreateStroke(color, 2.3f);
        canvas.DrawCircle(cx, cy, radius, stroke);
        using var path = new SKPath();
        path.MoveTo(cx - (radius * 0.45f), cy + (radius * 0.02f));
        path.LineTo(cx - (radius * 0.12f), cy + (radius * 0.36f));
        path.LineTo(cx + (radius * 0.48f), cy - (radius * 0.32f));
        canvas.DrawPath(path, stroke);
    }

    public static void DrawShield(SKCanvas canvas, float cx, float cy, float radius, SKColor color)
    {
        using var stroke = CreateStroke(color, 2.3f);
        using var path = new SKPath();
        path.MoveTo(cx, cy - radius);
        path.LineTo(cx + (radius * 0.82f), cy - (radius * 0.58f));
        path.LineTo(cx + (radius * 0.72f), cy + (radius * 0.2f));
        path.QuadTo(cx + (radius * 0.4f), cy + (radius * 0.78f), cx, cy + radius);
        path.QuadTo(cx - (radius * 0.4f), cy + (radius * 0.78f), cx - (radius * 0.72f), cy + (radius * 0.2f));
        path.LineTo(cx - (radius * 0.82f), cy - (radius * 0.58f));
        path.Close();
        canvas.DrawPath(path, stroke);
    }

    public static void DrawQuestionCircle(SKCanvas canvas, float cx, float cy, float radius, SKColor color)
    {
        using var stroke = CreateStroke(color, 2.2f);
        canvas.DrawCircle(cx, cy, radius, stroke);
        using var arc = new SKPath();
        arc.MoveTo(cx - (radius * 0.28f), cy - (radius * 0.22f));
        arc.CubicTo(
            cx - (radius * 0.28f), cy - (radius * 0.62f),
            cx + (radius * 0.36f), cy - (radius * 0.62f),
            cx + (radius * 0.32f), cy - (radius * 0.14f));
        arc.QuadTo(cx + (radius * 0.28f), cy + (radius * 0.08f), cx, cy + (radius * 0.18f));
        canvas.DrawPath(arc, stroke);

        using var dot = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };
        canvas.DrawCircle(cx, cy + (radius * 0.52f), 1.6f, dot);
    }

    public static void DrawStopCircle(SKCanvas canvas, float cx, float cy, float radius, SKColor color)
    {
        using var stroke = CreateStroke(color, 2.2f);
        canvas.DrawCircle(cx, cy, radius, stroke);
        using var fill = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };
        float sq = radius * 0.42f;
        canvas.DrawRoundRect(new SKRect(cx - sq, cy - sq, cx + sq, cy + sq), 1.8f, 1.8f, fill);
    }

    public static void DrawMicrophone(SKCanvas canvas, float cx, float cy, float scale, SKColor color)
    {
        using var stroke = CreateStroke(color, 3.6f * scale);
        float capW = 14f * scale;
        float capH = 22f * scale;
        var capsule = new SKRect(cx - (capW * 0.5f), cy - (capH * 0.72f), cx + (capW * 0.5f), cy + (capH * 0.28f));
        canvas.DrawRoundRect(capsule, capW * 0.5f, capW * 0.5f, stroke);

        float arcR = 13f * scale;
        var arcRect = new SKRect(cx - arcR, cy - (arcR * 0.55f), cx + arcR, cy + (arcR * 1.15f));
        canvas.DrawArc(arcRect, 0f, 180f, false, stroke);

        float stemTop = cy + (arcR * 1.15f);
        float stemBot = stemTop + (8f * scale);
        canvas.DrawLine(cx, stemTop, cx, stemBot, stroke);
        canvas.DrawLine(cx - (9f * scale), stemBot, cx + (9f * scale), stemBot, stroke);
    }

    public static void DrawChevron(SKCanvas canvas, float cx, float cy, float size, bool expanded, SKColor color)
    {
        using var stroke = CreateStroke(color, 2.2f);
        using var path = new SKPath();
        if (expanded)
        {
            path.MoveTo(cx - size, cy - (size * 0.45f));
            path.LineTo(cx, cy + (size * 0.55f));
            path.LineTo(cx + size, cy - (size * 0.45f));
        }
        else
        {
            path.MoveTo(cx - (size * 0.45f), cy - size);
            path.LineTo(cx + (size * 0.55f), cy);
            path.LineTo(cx - (size * 0.45f), cy + size);
        }

        canvas.DrawPath(path, stroke);
    }

    public static void DrawWrench(SKCanvas canvas, float cx, float cy, float radius, SKColor color)
    {
        using var stroke = CreateStroke(color, 2f);
        canvas.DrawLine(cx - (radius * 0.65f), cy + (radius * 0.65f), cx + (radius * 0.2f), cy - (radius * 0.2f), stroke);
        canvas.DrawArc(
            new SKRect(cx - (radius * 0.1f), cy - (radius * 0.9f), cx + (radius * 0.9f), cy + (radius * 0.1f)),
            135f,
            245f,
            false,
            stroke);
    }

    public static void DrawChecklist(SKCanvas canvas, float cx, float cy, float radius, SKColor color)
    {
        using var stroke = CreateStroke(color, 2f);
        float left = cx - radius;
        float right = cx + radius;
        canvas.DrawLine(left + (radius * 0.7f), cy - (radius * 0.55f), right, cy - (radius * 0.55f), stroke);
        canvas.DrawLine(left + (radius * 0.7f), cy, right, cy, stroke);
        canvas.DrawLine(left + (radius * 0.7f), cy + (radius * 0.55f), right, cy + (radius * 0.55f), stroke);
        canvas.DrawRect(left, cy - (radius * 0.75f), radius * 0.4f, radius * 0.4f, stroke);
        canvas.DrawRect(left, cy - (radius * 0.2f), radius * 0.4f, radius * 0.4f, stroke);
        canvas.DrawRect(left, cy + (radius * 0.35f), radius * 0.4f, radius * 0.4f, stroke);
    }

    public static void DrawBrain(SKCanvas canvas, float cx, float cy, float radius, SKColor color)
    {
        using var stroke = CreateStroke(color, 1.9f);
        canvas.DrawOval(cx - (radius * 0.36f), cy, radius * 0.48f, radius * 0.78f, stroke);
        canvas.DrawOval(cx + (radius * 0.36f), cy, radius * 0.48f, radius * 0.78f, stroke);
        canvas.DrawLine(cx, cy - (radius * 0.65f), cx, cy + (radius * 0.65f), stroke);
    }

    public static void DrawDownArrow(SKCanvas canvas, float cx, float cy, float size, SKColor color)
    {
        using var stroke = CreateStroke(color, 2.8f);
        canvas.DrawLine(cx, cy - size, cx, cy + size, stroke);
        canvas.DrawLine(cx - (size * 0.7f), cy + (size * 0.25f), cx, cy + size, stroke);
        canvas.DrawLine(cx + (size * 0.7f), cy + (size * 0.25f), cx, cy + size, stroke);
    }

    private static SKPaint CreateStroke(SKColor color, float width) => new()
    {
        Color = color,
        IsAntialias = true,
        Style = SKPaintStyle.Stroke,
        StrokeWidth = width,
        StrokeCap = SKStrokeCap.Round,
        StrokeJoin = SKStrokeJoin.Round,
    };
}
