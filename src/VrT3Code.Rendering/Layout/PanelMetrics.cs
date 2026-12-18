using SkiaSharp;

namespace VrT3Code.Rendering.Layout;

/// <summary>
/// Shared geometric constants for the Top Base Bar (1536x432) and Bottom Hinged Drawer (1536x620).
/// Every interactive button target is VR-sized for effortless fingertip tapping.
/// </summary>
public static class PanelMetrics
{
    public const int TopBarWidth = 1536;
    public const int TopBarHeight = 432;

    public const int DrawerWidth = 1536;
    public const int DrawerHeight = 620;

    public const float OuterRadius = 24f;
    public const float CardRadius = 18f;
    public const float PillRadius = 12f;

    // Top Bar layout
    public const float PlusCenterX = 84f;
    public const float PlusCenterY = 152f;
    public const float PlusRadius = 58f;

    public const float CardsViewportLeft = 166f;
    public const float CardsViewportRight = 1512f;
    public const float CardTop = 26f;
    public const float CardWidth = 408f;
    public const float CardHeight = 250f;
    public const float CardGap = 20f;

    public const float UsageSectionTop = 304f;
    public const float UsageRowHeight = 48f;

    // Bottom Drawer layout (no nested empty padding box)
    public const float DrawerHeaderHeight = 68f;
    public const float DrawerFeedLeft = 28f;
    public const float DrawerFeedRight = 1316f;
    public const float DrawerFeedTop = 76f;
    public const float DrawerFeedBottom = 608f;

    // Right Action Rail (half-sized circular STT + same-sized crimson Stop directly underneath)
    public const float RightRailCenterX = 1426f;
    public const float ActionCircleRadius = 62f;
    public const float MicButtonCenterY = 238f;
    public const float StopButtonCenterY = 398f;

    public static SKRect TopBarBounds => new(0, 0, TopBarWidth, TopBarHeight);

    public static SKRect DrawerBounds => new(0, 0, DrawerWidth, DrawerHeight);

    public static SKRect CardsViewport => new(CardsViewportLeft, CardTop - 4f, CardsViewportRight, CardTop + CardHeight + 16f);

    public static SKRect DrawerFeedViewport => new(DrawerFeedLeft, DrawerFeedTop, DrawerFeedRight, DrawerFeedBottom);
}
