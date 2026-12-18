using SkiaSharp;

namespace VrT3Code.Rendering.Layout;

/// <summary>
/// Shared geometric constants for the Top Surface (1536x762: up to 3 stacked 94px notifications + 440px base bar)
/// and Bottom Hinged Drawer (1536x656). Every action button is VR fingertip-sized (>= 74px tall, >= 88px wide).
/// </summary>
public static class PanelMetrics
{
    public const int TopBarWidth = 1536;
    public const int MaxVisibleNotifications = 3;
    public const float NotificationRowHeight = 94f;
    public const float NotificationRowGap = 12f;
    public const float NotificationStackGap = 16f;
    public const float BaseBarTop = (MaxVisibleNotifications * NotificationRowHeight)
        + ((MaxVisibleNotifications - 1) * NotificationRowGap)
        + NotificationStackGap; // 322px
    public const int BaseBarHeight = 440;
    public const int TopBarHeight = (int)BaseBarTop + BaseBarHeight; // 762px

    public const int DrawerWidth = 1536;
    public const int DrawerHeight = 656;

    public const float OuterRadius = 24f;
    public const float CardRadius = 18f;
    public const float PillRadius = 14f;

    // Top Base Bar layout (offset below transparent notification stack region)
    public const float PlusCenterX = 84f;
    public const float PlusCenterY = BaseBarTop + 152f;
    public const float PlusRadius = 60f;

    public const float CardsViewportLeft = 166f;
    public const float CardsViewportRight = 1512f;
    public const float CardTop = BaseBarTop + 26f;
    public const float CardWidth = 408f;
    public const float CardHeight = 250f;
    public const float CardGap = 20f;

    public const float UsageSectionTop = BaseBarTop + 306f;
    public const float UsageRowHeight = 50f;

    // Bottom Drawer layout (96px header for large VR Settle / Close / Thread / Queue controls)
    public const float DrawerHeaderHeight = 96f;
    public const float DrawerFeedLeft = 28f;
    public const float DrawerFeedRight = 1316f;
    public const float DrawerFeedTop = 104f;
    public const float DrawerFeedBottom = 644f;

    // Right Action Rail (circular STT mic + equal-sized crimson Stop directly underneath)
    public const float RightRailCenterX = 1426f;
    public const float ActionCircleRadius = 66f;
    public const float MicButtonCenterY = 266f;
    public const float StopButtonCenterY = 434f;

    public static SKRect TopBarBounds => new(0, 0, TopBarWidth, TopBarHeight);

    public static SKRect BaseBarOuterBounds => new(1f, BaseBarTop + 1f, TopBarWidth - 1f, TopBarHeight - 1f);

    public static SKRect DrawerBounds => new(0, 0, DrawerWidth, DrawerHeight);

    public static SKRect CardsViewport => new(CardsViewportLeft, CardTop - 4f, CardsViewportRight, CardTop + CardHeight + 16f);

    public static SKRect DrawerFeedViewport => new(DrawerFeedLeft, DrawerFeedTop, DrawerFeedRight, DrawerFeedBottom);

    /// <summary>
    /// Anchors 1 to 3 visible notifications directly above the wrist base bar with zero floating gap.
    /// Row 0 is the topmost visible notification; row (visibleCount - 1) sits 16px above the base bar.
    /// </summary>
    public static SKRect GetNotificationRowBounds(int rowIndexFromTop, int visibleCount)
    {
        int clampedCount = Math.Clamp(visibleCount, 1, MaxVisibleNotifications);
        int clampedIndex = Math.Clamp(rowIndexFromTop, 0, clampedCount - 1);
        float bottomOfStack = BaseBarTop - NotificationStackGap;
        int slotsFromBottom = clampedCount - 1 - clampedIndex;
        float bottom = bottomOfStack - (slotsFromBottom * (NotificationRowHeight + NotificationRowGap));
        float top = bottom - NotificationRowHeight;
        return new SKRect(1f, top, TopBarWidth - 1f, bottom);
    }
}
