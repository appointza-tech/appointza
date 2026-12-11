using appointza.Services;

namespace appointza.Tests;

public class BookingReferenceGeneratorTests
{
    [Fact]
    public void Format_uses_BK_yyMMdd_and_padded_suffix()
    {
        var utc = new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal("BK-261118-1981", BookingReferenceGenerator.Format(utc, 1981, 4));
        Assert.Equal("BK-261118-001981", BookingReferenceGenerator.Format(utc, 1981, 6));
    }

    [Fact]
    public void IsValidFormat_accepts_4_and_6_digit_suffixes()
    {
        Assert.True(BookingReferenceGenerator.IsValidFormat("BK-261118-1981"));
        Assert.True(BookingReferenceGenerator.IsValidFormat("BK-261118-012345"));
        Assert.False(BookingReferenceGenerator.IsValidFormat("BK-261118-12"));
        Assert.False(BookingReferenceGenerator.IsValidFormat("APT-103"));
        Assert.False(BookingReferenceGenerator.IsValidFormat(""));
        Assert.False(BookingReferenceGenerator.IsValidFormat(null));
    }

    [Fact]
    public void GenerateCandidate_narrow_attempts_use_4_digits_wide_use_6()
    {
        var utc = new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc);
        var rng = new Random(42);

        var narrow = BookingReferenceGenerator.GenerateCandidate(0, utc, rng);
        Assert.Matches(@"^BK-261211-\d{4}$", narrow);

        var wide = BookingReferenceGenerator.GenerateCandidate(
            BookingReferenceGenerator.DefaultRetries, utc, rng);
        Assert.Matches(@"^BK-261211-\d{6}$", wide);
    }

    [Fact]
    public void GenerateCandidate_retry_loop_can_produce_distinct_codes()
    {
        var utc = new DateTime(2026, 11, 18, 0, 0, 0, DateTimeKind.Utc);
        var rng = new Random(7);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 12; i++)
            seen.Add(BookingReferenceGenerator.GenerateCandidate(i, utc, rng));

        Assert.True(seen.Count >= 8);
        Assert.All(seen, code => Assert.True(BookingReferenceGenerator.IsValidFormat(code)));
    }
}
