namespace VrT3Code.Domain.Spatial;

public static class DurationFormatter
{
    public static string FormatElapsed(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        int totalSeconds = (int)elapsed.TotalSeconds;
        if (totalSeconds < 60)
        {
            return $"{totalSeconds}s";
        }

        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;
        if (minutes < 60)
        {
            return $"{minutes}m {seconds}s";
        }

        int hours = minutes / 60;
        int remMinutes = minutes % 60;
        return $"{hours}h {remMinutes:D2}m";
    }

    public static string FormatResetCountdown(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
        {
            return "now";
        }

        int totalMinutes = (int)Math.Ceiling(remaining.TotalMinutes);
        if (totalMinutes < 60)
        {
            return $"{totalMinutes}m";
        }

        int totalHours = totalMinutes / 60;
        int remMinutes = totalMinutes % 60;
        if (totalHours < 24)
        {
            return remMinutes == 0 ? $"{totalHours}h" : $"{totalHours}h {remMinutes}m";
        }

        int days = totalHours / 24;
        int remHours = totalHours % 24;
        return remHours == 0 ? $"{days}d" : $"{days}d {remHours}h";
    }
}
