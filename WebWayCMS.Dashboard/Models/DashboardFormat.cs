using System.Globalization;

namespace WebWayCMS.Models.Dashboard;

/// <summary>Display formatting for Dashboard figures.</summary>
public static class DashboardFormat
{
    private static readonly string[] Units = ["KB", "MB", "GB", "TB"];

    /// <summary>A byte count for people: "512 B", "1.5 KB", "20 MB" (1024-based, one decimal under 10).</summary>
    public static string Bytes(long bytes)
    {
        if (bytes < 1024)
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";

        double value = bytes;
        var unit = -1;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        var format = value < 10 ? "0.#" : "0";
        return value.ToString(format, CultureInfo.InvariantCulture) + " " + Units[unit];
    }
}
