using System.ComponentModel.DataAnnotations;

namespace API.Options;

public class BookingPolicyOptions
{
    public const string SectionName = "BookingPolicy";

    [Range(1, 1440)]
    public int MinDurationMinutes { get; set; } = 5;

    [Range(5, 10080)]
    public int MaxDurationMinutes { get; set; } = 480;

    [Range(1, 365)]
    public int MaxAdvanceDays { get; set; } = 14;

    [Range(1, 100)]
    public int MaxActiveBookingsPerUser { get; set; } = 10;
}