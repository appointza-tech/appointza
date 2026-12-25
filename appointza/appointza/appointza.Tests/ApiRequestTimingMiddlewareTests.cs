using System.Text;
using appointza.Middlewares;
using appointza.Utils;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace appointza.Tests;

public class ApiRequestTimingMiddlewareTests
{
    [Fact]
    public async Task Invoke_api_path_adds_ServerTiming_and_preserves_status()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "appointza-log-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var fileLogger = new RequestResponseFileLogger(tempDir);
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
                NullLogger<ApiRequestTimingMiddleware>.Instance,
                fileLogger);

            await middleware.Invoke(context);

            Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
            Assert.True(context.Response.Headers.ContainsKey("Server-Timing"));
            var timing = context.Response.Headers["Server-Timing"].ToString();
            Assert.StartsWith("app;dur=", timing);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Invoke_non_api_path_skips_ServerTiming()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "appointza-log-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var fileLogger = new RequestResponseFileLogger(tempDir);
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
                NullLogger<ApiRequestTimingMiddleware>.Instance,
                fileLogger);

            await middleware.Invoke(context);

            Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
            Assert.False(context.Response.Headers.ContainsKey("Server-Timing"));
            Assert.False(Directory.Exists(tempDir));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Invoke_api_path_writes_req_res_endpoint_and_timing_to_log_file_with_redaction()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "appointza-log-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var fileLogger = new RequestResponseFileLogger(tempDir);
            var context = new DefaultHttpContext();
            context.Request.Method = "POST";
            context.Request.Path = "/api/Auth/Login";
            context.Request.QueryString = new QueryString("?org=35");
            context.Request.ContentType = "application/json";
            var reqBytes = Encoding.UTF8.GetBytes("{\"mobile\":\"9999999999\",\"otp\":\"123456\"}");
            context.Request.Body = new MemoryStream(reqBytes);
            context.Request.ContentLength = reqBytes.Length;

            var responseStream = new MemoryStream();
            context.Response.Body = responseStream;

            context.SetEndpoint(new Endpoint(
                _ => Task.CompletedTask,
                EndpointMetadataCollection.Empty,
                "appointza.Authentication.Controllers.AuthController.Login"));

            var middleware = new ApiRequestTimingMiddleware(
                async ctx =>
                {
                    ctx.Response.StatusCode = StatusCodes.Status200OK;
                    ctx.Response.ContentType = "application/json";
                    await ctx.Response.WriteAsync("{\"accesstoken\":\"jwt-secret\",\"userid\":7}");
                },
                NullLogger<ApiRequestTimingMiddleware>.Instance,
                fileLogger);

            await middleware.Invoke(context);

            responseStream.Position = 0;
            var actualResponse = await new StreamReader(responseStream).ReadToEndAsync();
            Assert.Equal("{\"accesstoken\":\"jwt-secret\",\"userid\":7}", actualResponse);

            var logFile = fileLogger.GetLogFilePath();
            Assert.True(File.Exists(logFile));
            var content = await File.ReadAllTextAsync(logFile);

            Assert.Contains("POST /api/Auth/Login?org=35", content);
            Assert.Contains("status=200", content);
            Assert.Contains("timing_ms=", content);
            Assert.Contains("endpoint=appointza.Authentication.Controllers.AuthController.Login", content);
            Assert.Contains("\"mobile\":\"***\"", content);
            Assert.DoesNotContain("9999999999", content);
            Assert.Contains("\"otp\":\"***\"", content);
            Assert.DoesNotContain("123456", content);
            Assert.Contains("\"accesstoken\":\"***\"", content);
            Assert.DoesNotContain("jwt-secret", content);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
