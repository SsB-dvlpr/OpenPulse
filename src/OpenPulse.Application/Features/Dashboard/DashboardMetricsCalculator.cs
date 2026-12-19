namespace OpenPulse.Application.Features.Dashboard;

/// <summary>
/// Pure, division-by-zero-safe metric calculation helpers for dashboard and monitor summaries.
/// </summary>
public static class DashboardMetricsCalculator
{
    public static decimal? CalculateUptimePercentage(int successfulChecks, int totalChecks)
    {
        if (totalChecks <= 0)
        {
            return null;
        }

        var boundedSuccess = Math.Clamp(successfulChecks, 0, totalChecks);
        return Math.Round((decimal)boundedSuccess * 100m / totalChecks, 2, MidpointRounding.AwayFromZero);
    }

    public static int? CalculateAverageResponseTimeMs(double? averageMs, int totalChecks)
    {
        if (totalChecks <= 0 || !averageMs.HasValue)
        {
            return null;
        }

        return (int)Math.Round(Math.Max(0d, averageMs.Value), MidpointRounding.AwayFromZero);
    }
}
