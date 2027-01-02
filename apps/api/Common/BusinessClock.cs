namespace ImobiManager.Api.Common;

/// <summary>
/// Provides business dates and timestamps in Brazil's business time zone (America/Sao_Paulo).
/// </summary>
public interface IBusinessClock
{
    TimeZoneInfo TimeZone { get; }
    DateTime UtcNow { get; }
    DateOnly Today { get; }
    DateTime ToBusinessTime(DateTime utcDateTime);
}

public sealed class BusinessClock(TimeProvider timeProvider) : IBusinessClock
{
    public const string DefaultTimeZoneId = "America/Sao_Paulo";
    private const string WindowsTimeZoneId = "E. South America Standard Time";

    public static readonly TimeZoneInfo SaoPauloTimeZone = ResolveSaoPauloTimeZone();

    public TimeZoneInfo TimeZone => SaoPauloTimeZone;

    public DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public DateOnly Today => DateOnly.FromDateTime(ToBusinessTime(UtcNow));

    public DateTime ToBusinessTime(DateTime utcDateTime)
    {
        var utc = utcDateTime.Kind == DateTimeKind.Utc
            ? utcDateTime
            : DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZone);
    }

    private static TimeZoneInfo ResolveSaoPauloTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(DefaultTimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById(WindowsTimeZoneId);
        }
    }
}
