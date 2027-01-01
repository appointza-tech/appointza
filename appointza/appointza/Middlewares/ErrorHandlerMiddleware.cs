using System.Diagnostics;
using System.Net;
using System.Text.Json;
using appointza.Utils;

namespace appointza.Middlewares
{
    public class ErrorHandlerMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ErrorHandlerMiddleware> _logger;
        private readonly IHostEnvironment _environment;

        public ErrorHandlerMiddleware(
            RequestDelegate next,
            ILogger<ErrorHandlerMiddleware> logger,
            IHostEnvironment environment)
        {
            _next = next;
            _logger = logger;
            _environment = environment;
        }

        public async Task Invoke(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception error)
            {
                var response = context.Response;
                if (response.HasStarted)
                    throw;

                response.ContentType = "application/json";
                var traceId = Activity.Current?.Id ?? context.TraceIdentifier;

                if (error is UnauthorizedAccessException)
                {
                    _logger.LogWarning("Unauthorized request {Path} {TraceId}", context.Request.Path, traceId);
                    response.StatusCode = (int)HttpStatusCode.Unauthorized;
                    await response.WriteAsync(JsonSerializer.Serialize(new
                    {
                        title = "Unauthorized",
                        message = "Unauthorized",
                        traceId,
                    }));
                    return;
                }

                if (error is AppException appEx)
                {
                    _logger.LogWarning(appEx, "[HANDLED EXCEPTION] {Message}", appEx.Message);
                    response.StatusCode = (int)HttpStatusCode.BadRequest;
                    var payload = new
                    {
                        title = appEx.Message,
                        detail = appEx.Message,
                        message = appEx.Message,
                        traceId,
                    };
                    await response.WriteAsync(JsonSerializer.Serialize(payload));
                    return;
                }

                _logger.LogError(error, "[UNHANDLED EXCEPTION] {TraceId}", traceId);
                response.StatusCode = (int)HttpStatusCode.InternalServerError;

                object body;
                if (_environment.IsDevelopment())
                {
                    body = new
                    {
                        title = "Something went wrong",
                        detail = error.Message,
                        message = error.Message,
                        traceId,
                    };
                }
                else
                {
                    body = new
                    {
                        title = "Something went wrong",
                        message = "An unexpected error occurred.",
                        traceId,
                    };
                }

                await response.WriteAsync(JsonSerializer.Serialize(body));
            }
        }
    }
}
