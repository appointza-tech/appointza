using appointza.Authentication.Services;
using appointza.Authentication.Utils;
using appointza.Services;
using appointza.Utils;

namespace appointza.Authentication.Middlewares
{
    public class JwtMiddleware
    {
        private readonly RequestDelegate next;
        ILogger logger;
        IHttpContextAccessor httpcontextaccessor;
        
        public JwtMiddleware(
            RequestDelegate next, ILogger<JwtMiddleware> logger,
            IHttpContextAccessor httpcontextaccessor
            )
        {
            this.next = next;
            this.logger = logger;
            this.httpcontextaccessor = httpcontextaccessor;
            
        }

        public async Task Invoke(HttpContext context, AuthService authService, AdminService adminService, OrganisationScopeResolver organisationScope)
        {
            try
            {
                var token = context.Request.Headers["Authorization"].FirstOrDefault()?.Split(" ").Last();
                if (token == null)
                {
                    token = httpcontextaccessor.HttpContext.Request.Cookies[AppConstants.AccessTokenKey];
                }
                if (token != null)
                    await attachUserToContext(context, token, authService, adminService, organisationScope);
                await next(context);
            }
            catch (Exception)
            {
                throw;
            }
        }
        private async Task attachUserToContext(
            HttpContext context,
            string token,
            AuthService authService,
            AdminService adminService,
            OrganisationScopeResolver organisationScope)
        {
            try
            {
                var admin = adminService.JwtTokenToAdminContext(token);
                if (admin != null)
                {
                    httpcontextaccessor.HttpContext!.Items["admincontext"] = admin;
                    return;
                }

                var user = authService.JwtTokenToUserContext(token);
                httpcontextaccessor.HttpContext!.Items["usercontext"] = user;
                await organisationScope.EnrichStaffContextAsync(user);
            }
            catch (Exception)
            {

            }
        }

    }
}

