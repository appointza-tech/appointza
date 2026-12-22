using appointza.Models;
using appointza.Services;

namespace appointza.Tests;

public class WhatsAppDripEnrollmentInboundTests
{
    [Theory]
    [InlineData(WhatsAppDripEnrollmentStatuses.Active, false)]
    [InlineData(WhatsAppDripEnrollmentStatuses.Replied, true)]
    [InlineData(WhatsAppDripEnrollmentStatuses.OptedOut, true)]
    [InlineData(WhatsAppDripEnrollmentStatuses.Completed, true)]
    public void ShouldStopSending_reflects_active_only(string status, bool expected)
    {
        Assert.Equal(expected, WhatsAppDripEnrollmentInboundRules.ShouldStopSending(status));
    }

    [Fact]
    public void StatusForInbound_reply_sets_replied()
    {
        Assert.Equal(
            WhatsAppDripEnrollmentStatuses.Replied,
            WhatsAppDripEnrollmentInboundRules.StatusForInbound(isStopKeyword: false));
    }

    [Fact]
    public void StatusForInbound_stop_sets_opted_out()
    {
        Assert.Equal(
            WhatsAppDripEnrollmentStatuses.OptedOut,
            WhatsAppDripEnrollmentInboundRules.StatusForInbound(isStopKeyword: true));
    }
}