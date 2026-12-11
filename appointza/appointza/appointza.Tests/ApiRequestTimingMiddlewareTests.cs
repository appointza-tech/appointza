using appointza.Middlewares;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace appointza.Tests;

public class ApiRequestTimingMiddlewareTests
{
    [Fact]
    public async Task Invoke_api_path_adds_ServerTiming_and_preserves_status()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/OrganisationRoom/Save";
        context.Request.Method = "POST";
        context.Response.Body = new MemoryStream();

        var middleware = new ApiRequestTimingMiddleware(
            ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status200OK;
                return Task.CompletedTask;
            },
            NullLogger<ApiRequestTimingMiddleware>.Instance);

        await middleware.Invoke(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.True(context.Response.Headers.ContainsKey("Server-Timing"));
        var timing = context.Response.Headers["Server-Timing"].ToString();
        Assert.StartsWith("app;dur=", timing);
    }

    [Fact]
    public async Task Invoke_non_api_path_skips_ServerTiming()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/organization/dashboard";
        context.Request.Method = "GET";
        context.Response.Body = new MemoryStream();

        var middleware = new ApiRequestTimingMiddleware(
            async ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status200OK;
                await ctx.Response.WriteAsync("spa");
            },
            NullLogger<ApiRequestTimingMiddleware>.Instance);

        await middleware.Invoke(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.False(context.Response.Headers.ContainsKey("Server-Timing"));
    }
}
