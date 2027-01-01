using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace appointza.Middlewares
{
    public static class AppointzaRateLimiting
    {
        public const string AuthPolicy = "auth";
        public const string PublicWritePolicy = "public-write";
        public const string DashboardPolicy = "dashboard";

        public static bool IsEnabled(IHostEnvironment env, IConfiguration config)
        {
            if (string.Equals(env.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase))
                return false;
            return config.GetValue("RateLimiting:Enabled", true);
        }

        public static void AddAppointzaRateLimiter(this IServiceCollection services)
        {
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = async (ctx, token) =>
                {
                    ctx.HttpContext.Response.ContentType = "application/json";
                    await ctx.HttpContext.Response.WriteAsync("{\"message\":\"Too many requests. Try again shortly.\"}", token);
                };

                options.AddPolicy(AuthPolicy, httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        ClientKey(httpContext),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 12,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        }));

                options.AddPolicy(PublicWritePolicy, httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        ClientKey(httpContext),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 40,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        }));

                options.AddPolicy(DashboardPolicy, httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        UserOrClientKey(httpContext),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 300,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        }));

                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                {
                    var path = httpContext.Request.Path.Value ?? "";
                    if (path.StartsWith("/health", StringComparison.OrdinalIgnoreCase))
                        return RateLimitPartition.GetNoLimiter("health");

                    if (IsAuthPath(path))
                    {
                        return RateLimitPartition.GetFixedWindowLimiter("auth:" + ClientKey(httpContext), _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 12,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        });
                    }

                    if (IsPublicWrite(httpContext, path))
                    {
                        return RateLimitPartition.GetFixedWindowLimiter("pub:" + ClientKey(httpContext), _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 40,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        });
                    }

                    return RateLimitPartition.GetFixedWindowLimiter("dash:" + UserOrClientKey(httpContext), _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 300,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    });
                });
            });
        }

        public static bool IsAuthPath(string path) =>
            path.Contains("/api/Auth", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/api/Otp", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/api/Users/Login", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/api/Users/GetOtp", StringComparison.OrdinalIgnoreCase);

        public static bool IsPublicWrite(HttpContext ctx, string path) =>
            HttpMethods.IsPost(ctx.Request.Method)
            && (path.Contains("/api/Appoinment/Insert", StringComparison.OrdinalIgnoreCase)
                || path.Contains("/api/EventBooking", StringComparison.OrdinalIgnoreCase)
                || path.Contains("/api/Payment/CreateOrder", StringComparison.OrdinalIgnoreCase)
                || path.Contains("/api/Enquiry/Insert", StringComparison.OrdinalIgnoreCase));

        public static string ClientKey(HttpContext ctx) =>
            ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        public static string UserOrClientKey(HttpContext ctx)
        {
            var user = ctx.Items["usercontext"] as appointza.Models.UsersContext;
            if (user != null && user.userid > 0) return "user:" + user.userid;
            return "ip:" + ClientKey(ctx);
        }
    }
}
