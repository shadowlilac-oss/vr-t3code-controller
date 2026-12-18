using SkiaSharp;

namespace VrT3Code.Rendering.Theme;

/// <summary>
/// Reusable SkiaSharp 3 SKFont instances sized for crisp legibility at arm's length on a curved VR wrist panel.
/// </summary>
public sealed class T3Fonts : IDisposable
{
    private readonly SKTypeface _sansRegular;
    private readonly SKTypeface _sansSemiBold;
    private readonly SKTypeface _sansBold;
    private readonly SKTypeface _monoRegular;

    public T3Fonts()
    {
        _sansRegular = ResolveTypeface(SKFontStyleWeight.Normal, "Segoe UI", "Inter", "Arial");
        _sansSemiBold = ResolveTypeface(SKFontStyleWeight.SemiBold, "Segoe UI", "Inter", "Arial");
        _sansBold = ResolveTypeface(SKFontStyleWeight.Bold, "Segoe UI", "Inter", "Arial");
        _monoRegular = ResolveTypeface(SKFontStyleWeight.Normal, "Cascadia Mono", "Consolas", "Courier New");

        TitleLarge = CreateFont(_sansSemiBold, 28f);
        CardTitle = CreateFont(_sansSemiBold, 26f);
        Heading = CreateFont(_sansSemiBold, 24f);
        Body = CreateFont(_sansRegular, 22f);
        BodyBold = CreateFont(_sansBold, 22f);
        BodyMedium = CreateFont(_sansSemiBold, 22f);
        Small = CreateFont(_sansRegular, 19f);
        SmallMedium = CreateFont(_sansSemiBold, 19f);
        Badge = CreateFont(_sansBold, 17f);
        MonoBody = CreateFont(_monoRegular, 20f);
        MonoSmall = CreateFont(_monoRegular, 18f);
    }

    public SKFont TitleLarge { get; }

    public SKFont CardTitle { get; }

    public SKFont Heading { get; }

    public SKFont Body { get; }

    public SKFont BodyBold { get; }

    public SKFont BodyMedium { get; }

    public SKFont Small { get; }

    public SKFont SmallMedium { get; }

    public SKFont Badge { get; }

    public SKFont MonoBody { get; }

    public SKFont MonoSmall { get; }

    public void Dispose()
    {
        TitleLarge.Dispose();
        CardTitle.Dispose();
        Heading.Dispose();
        Body.Dispose();
        BodyBold.Dispose();
        BodyMedium.Dispose();
        Small.Dispose();
        SmallMedium.Dispose();
        Badge.Dispose();
        MonoBody.Dispose();
        MonoSmall.Dispose();
        _sansRegular.Dispose();
        _sansSemiBold.Dispose();
        _sansBold.Dispose();
        _monoRegular.Dispose();
    }

    private static SKFont CreateFont(SKTypeface typeface, float size)
    {
        return new SKFont(typeface, size)
        {
            Edging = SKFontEdging.SubpixelAntialias,
            Subpixel = true,
            Hinting = SKFontHinting.Normal,
        };
    }

    private static SKTypeface ResolveTypeface(SKFontStyleWeight weight, params string[] families)
    {
        var style = new SKFontStyle(weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
        foreach (string family in families)
        {
            SKTypeface? tf = SKTypeface.FromFamilyName(family, style);
            if (tf is not null)
            {
                return tf;
            }
        }

        return SKTypeface.Default;
    }
}
