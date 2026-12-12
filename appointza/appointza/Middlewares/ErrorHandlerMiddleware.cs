using appointza.Utils;
using Microsoft.Extensions.Hosting;
using System.Net;
using System.Text.Json;

namespace appointza.Middlewares
{
    public class ErrorHandlerMiddleware
    {
        private readonly RequestDelegate _next;
        ILogger _logger;

        public ErrorHandlerMiddleware(RequestDelegate next,ILogger<ErrorHandlerMiddleware> logger)
        {
            _next = next;
            this._logger = logger;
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
                response.ContentType = "application/json";

                switch (error)
                {
                    case UnauthorizedAccessException:
                        _logger.LogWarning("Unauthorized request {Path}", context.Request.Path);
                        response.StatusCode = (int)HttpStatusCode.Unauthorized;
                        await response.WriteAsync(JsonSerializer.Serialize(new { message = "Unauthorized" }));
                        break;
                    case AppException e:
                        _logger.LogError("[ HANDLED EXCEPTION ] {1}", e.Message);
                        response.StatusCode = (int)HttpStatusCode.BadRequest;
                        await response.WriteAsync(JsonSerializer.Serialize(new { message = e.Message }));
                        break;
                    default:
                        _logger.LogError(error, "[ UNHANDLED EXCEPTION ]");
                        response.StatusCode = (int)HttpStatusCode.InternalServerError;
                        var message = context.RequestServices.GetService(typeof(IHostEnvironment)) is IHostEnvironment env && env.IsDevelopment()
                            ? error.Message
                            : "An unexpected error occurred.";
                        await response.WriteAsync(JsonSerializer.Serialize(new { message }));
                        break;
                }
            }
        }
    }
}
