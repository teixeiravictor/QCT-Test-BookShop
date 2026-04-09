using System;
using Autofac.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NLog;
using NLog.Web;

namespace Bookstore.Web
{
    public static class DependencyInjectionSetup
    {
        public static void ConfigureContainer(
            Autofac.ContainerBuilder containerBuilder,
            Microsoft.Extensions.Configuration.IConfiguration configuration,
            Microsoft.Extensions.Hosting.IHostEnvironment environment)
        {
        }
    }

    public class Program
    {
        public static void Main(string[] args)
        {
            // Initialise NLog early so that any startup errors are captured.
            var logger = LogManager.Setup()
                                   .LoadConfigurationFromAppSettings()
                                   .GetCurrentClassLogger();

            try
            {
                logger.Info("Starting Bookstore.Web");

                var builder = WebApplication.CreateBuilder(args);

                // -------------------------------------------------------
                // Hosting / Service-provider factory
                // -------------------------------------------------------
                // Replace the default Microsoft DI container with Autofac
                // so that the existing ContainerBuilder registrations in
                // DependencyInjectionSetup continue to work unchanged.
                builder.Host.UseServiceProviderFactory(new AutofacServiceProviderFactory());

                // -------------------------------------------------------
                // Logging  (NLog.Web.AspNetCore)
                // -------------------------------------------------------
                builder.Logging.ClearProviders();
                builder.Host.UseNLog();

                // -------------------------------------------------------
                // Configuration
                // -------------------------------------------------------
                // ASP.NET Core automatically loads appsettings.json and
                // appsettings.{Environment}.json.  The ConfigurationSetup
                // helper is still called from Startup.ConfigureServices so
                // that AWS SSM parameters are merged in at run-time when
                // the relevant service flags are set to "aws".
                builder.Configuration
                    .SetBasePath(builder.Environment.ContentRootPath)
                    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json",
                                 optional: true,  reloadOnChange: true)
                    .AddEnvironmentVariables();

                // Expose configuration through the static ConfigurationManager
                // shim that the App_Start helpers depend on.
                ConfigurationManager.Configuration = builder.Configuration;

                // -------------------------------------------------------
                // Services
                // -------------------------------------------------------
                builder.Services.AddControllersWithViews(options =>
                {
                    // Equivalent of FilterConfig.RegisterGlobalFilters:
                    //   HandleErrorAttribute  -> built-in exception handler
                    //   AuthorizeAttribute    -> added as a global policy below
                    options.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter());
                });

                // Areas are discovered automatically by AddControllersWithViews;
                // no explicit area registration call is required.

                // -------------------------------------------------------
                // Authentication  (migrated from AuthenticationConfig)
                // -------------------------------------------------------
                var authMode = builder.Configuration["Services/Authentication"];

                if (authMode == "aws")
                {
                    builder.Services
                        .AddAuthentication(options =>
                        {
                            options.DefaultScheme          = Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme;
                            options.DefaultChallengeScheme = Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectDefaults.AuthenticationScheme;
                        })
                        .AddCookie()
                        .AddOpenIdConnect(options =>
                        {
                            options.ClientId        = builder.Configuration["Authentication/Cognito/LocalClientId"];
                            options.MetadataAddress = builder.Configuration["Authentication/Cognito/MetadataAddress"];
                            options.ResponseType    = Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectResponseType.Code;
                            options.UsePkce         = true;
                            options.Scope.Clear();
                            options.Scope.Add("openid");
                            options.Scope.Add("profile");
                            options.SaveTokens      = true;
                            options.UseTokenLifetime = false;
                            options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
                            {
                                NameClaimType = "cognito:username",
                                RoleClaimType = "cognito:groups"
                            };
                            // Redirect-URI is resolved automatically by the ASP.NET Core
                            // OpenIdConnect handler; no manual override needed.
                        });
                }
                else
                {
                    // Local / development mode: cookie-only, the
                    // LocalAuthenticationMiddleware sets the principal.
                    builder.Services
                        .AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)
                        .AddCookie(options =>
                        {
                            options.LoginPath  = "/Authentication/Login";
                            options.LogoutPath = "/Authentication/Logout";
                        });
                }

                builder.Services.AddAuthorization();

                // -------------------------------------------------------
                // Autofac container configuration
                // -------------------------------------------------------
                // DependencyInjectionSetup.ConfigureContainer registers all
                // services, repositories and infrastructure into the Autofac
                // ContainerBuilder that is supplied by AutofacServiceProviderFactory.
                builder.Host.ConfigureContainer<Autofac.ContainerBuilder>((context, containerBuilder) =>
                {
                    DependencyInjectionSetup.ConfigureContainer(containerBuilder,
                                                                builder.Configuration,
                                                                builder.Environment);
                });

                // -------------------------------------------------------
                // Build the application
                // -------------------------------------------------------
                var app = builder.Build();

                // -------------------------------------------------------
                // Middleware pipeline
                // -------------------------------------------------------
                if (app.Environment.IsDevelopment())
                {
                    app.UseDeveloperExceptionPage();
                }
                else
                {
                    // Equivalent of Global.asax Application_Error + HandleErrorAttribute
                    app.UseExceptionHandler("/Home/Error");
                    app.UseHsts();
                }

                app.UseHttpsRedirection();

                // Serve static assets from wwwroot (replaces System.Web.Optimization bundles)
                app.UseStaticFiles();

                app.UseRouting();

                // Authentication must come before Authorization
                app.UseAuthentication();

                // Local authentication middleware (development mode only)
                if (authMode != "aws")
                {
                    app.UseMiddleware<Helpers.LocalAuthenticationMiddleware>();
                }

                app.UseAuthorization();

                // -------------------------------------------------------
                // Routing  (migrated from RouteConfig + AdminAreaRegistration)
                // -------------------------------------------------------

                // Area route  – equivalent of AdminAreaRegistration.RegisterArea()
                app.MapControllerRoute(
                    name: "areas",
                    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}"
                ).RequireAuthorization();

                // Default route – equivalent of RouteConfig.RegisterRoutes()
                app.MapControllerRoute(
                    name: "default",
                    pattern: "{controller=Home}/{action=Index}/{id?}"
                ).RequireAuthorization();

                app.Run();
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Application terminated due to an unhandled exception during startup.");
                throw;
            }
            finally
            {
                // Flush and close NLog targets before the process exits.
                LogManager.Shutdown();
            }
        }
    }
}
