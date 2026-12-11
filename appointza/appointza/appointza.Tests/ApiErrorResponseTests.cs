using appointza.Utils;

namespace appointza.Tests;

public class ApiErrorResponseTests
{
    [Fact]
    public void IsClientFacing_keeps_validation_and_AppException()
    {
        Assert.True(ApiErrorResponse.IsClientFacing(new ArgumentException("Check-out date must be after check-in date.")));
        Assert.True(ApiErrorResponse.IsClientFacing(new InvalidOperationException("Room not found.")));
        Assert.True(ApiErrorResponse.IsClientFacing(new AppException(AppException.ErrorCodes.BadRequest, "Invalid credential")));
        Assert.True(ApiErrorResponse.IsClientFacing(new Exception("Organisation is required.")));
    }

    [Fact]
    public void IsClientFacing_hides_framework_messages()
    {
        Assert.False(ApiErrorResponse.IsClientFacing(new NullReferenceException()));
        Assert.False(ApiErrorResponse.IsClientFacing(new Exception("Object reference not set to an instance of an object.")));
        Assert.False(ApiErrorResponse.IsClientFacing(new Exception("A command is already in progress")));
    }

    [Fact]
    public void MessageOrSafe_returns_fallback_for_framework_errors()
    {
        var msg = ApiErrorResponse.MessageOrSafe(
            new Exception("Object reference not set to an instance of an object."),
            "Request failed.");
        Assert.Equal("Request failed.", msg);
    }
}
