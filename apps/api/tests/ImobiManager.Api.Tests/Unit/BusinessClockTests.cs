using ImobiManager.Api.Common;

namespace ImobiManager.Api.Tests.Unit;

public class BusinessClockTests
{
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    [Fact]
    public void Today_After21hBrt_UsesPreviousUtcDate()
    {
        // 2026-06-16 01:30 UTC == 2026-06-15 22:30 BRT (UTC-3)
        var clock = new BusinessClock(new FixedTimeProvider(new DateTimeOffset(2026, 6, 16, 1, 30, 0, TimeSpan.Zero)));

        Assert.Equal(new DateOnly(2026, 6, 15), clock.Today);
        Assert.Equal(new DateTime(2026, 6, 15, 22, 30, 0), clock.ToBusinessTime(clock.UtcNow));
    }

    [Fact]
    public void Today_NewYearsEveLateBrt_KeepsPreviousYear()
    {
        // 2027-01-01 02:00 UTC == 2026-12-31 23:00 BRT (UTC-3)
        var clock = new BusinessClock(new FixedTimeProvider(new DateTimeOffset(2027, 1, 1, 2, 0, 0, TimeSpan.Zero)));

        Assert.Equal(new DateOnly(2026, 12, 31), clock.Today);
        Assert.Equal(2026, clock.Today.Year);
    }

    [Fact]
    public void ToBusinessTime_ConvertsUnspecifiedTimestampAsUtc()
    {
        var clock = new BusinessClock(new FixedTimeProvider(new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero)));
        var unspecified = new DateTime(2026, 10, 5, 15, 45, 0, DateTimeKind.Unspecified);

        Assert.Equal(new DateTime(2026, 10, 5, 12, 45, 0), clock.ToBusinessTime(unspecified));
    }
}
