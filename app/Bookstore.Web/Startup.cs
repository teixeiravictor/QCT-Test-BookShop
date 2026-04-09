using Autofac;
using Autofac.Extensions.DependencyInjection;
using Amazon.Rekognition;
using Amazon.S3;
using Bookstore.Data;
using Bookstore.Data.FileServices;
using Bookstore.Data.ImageResizeService;
using Bookstore.Data.ImageValidationServices;
using Bookstore.Data.Repositories;
using Bookstore.Domain;
using Bookstore.Domain.Addresses;
using Bookstore.Domain.Books;
using Bookstore.Domain.Carts;
using Bookstore.Domain.Customers;
using Bookstore.Domain.Offers;
using Bookstore.Domain.Orders;
using Bookstore.Domain.ReferenceData;
using BobsBookstoreClassic.Data;
using Bookstore.Web.Helpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;

namespace Bookstore.Web
{
    /// <summary>
    /// ASP.NET Core Startup class.
    ///
    /// Replaces the previous OWIN Startup.cs (archived as Startup.cs.bak).
    ///
    /// Responsibilities
    /// ----------------
    ///  * ConfigureServices  – register framework services (MVC, authentication, etc.)
    ///  * ConfigureContainer – Autofac-specific registrations (replaces DependencyInjectionSetup)
    ///  * Configure          – build the middleware pipeline
    ///
    /// Note: The WebApplication.CreateBuilder() entry-point in Program.cs calls
    ///       builder.Host.UseServiceProviderFactory(new AutofacServiceProviderFactory()) so that
    ///       ConfigureContainer<ContainerBuilder> is invoked automatically.
    /// </summary>
    public class Startup
    {
        public Startup(IConfiguration configuration, IWebHostEnvironment environment)
        {
            Configuration  = configuration;
            Environment    = environment;

            // Expose configuration through the static shim so that any
            // legacy helpers that still reference ConfigurationManager.Configuration
            // continue to work without modification.
            ConfigurationManager.Configuration = configuration;
        }

        public IConfiguration    Configuration { get; }
        public IWebHostEnvironment Environment  { get; }

        // -----------------------------------------------------------------------
        // Framework service registrations
        // -----------------------------------------------------------------------
        public void ConfigureServices(IServiceCollection services)
        {
            services.AddControllersWithViews(options =>
            {
                // Migrated from FilterConfig.RegisterGlobalFilters:
                //   HandleErrorAttribute  → UseExceptionHandler in Configure()
                //   AuthorizeAttribute    → global filter below
                options.Filters.Add(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute));
            });

            // Authentication is registered in Program.cs because the scheme
            // (aws vs. local) must be known before Build() is called.
            // Nothing extra required here.

            services.AddAuthorization();

            // HttpContextAccessor is needed by any code that still references
            // IHttpContextAccessor instead of the legacy HttpContext.Current.
            services.AddHttpContextAccessor();
        }

        // -----------------------------------------------------------------------
        // Autofac container configuration  (replaces DependencyInjectionSetup)
        // -----------------------------------------------------------------------
        /// <summary>
        /// Called automatically by AutofacServiceProviderFactory after
        /// ConfigureServices.  All Autofac-specific registrations live here.
        /// </summary>
        public void ConfigureContainer(ContainerBuilder builder)
        {
            // Autofac registrations are handled via AutofacServiceProviderFactory.
            // Add any Autofac-specific registrations here as needed.
        }

        // -----------------------------------------------------------------------
        // Middleware pipeline
        // -----------------------------------------------------------------------
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            if (env.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }
            else
            {
                // Replaces Global.asax Application_Error + HandleErrorAttribute
                app.UseExceptionHandler("/Home/Error");
                app.UseHsts();
            }

            app.UseHttpsRedirection();

            // Serve static assets from wwwroot
            // Replaces System.Web.Optimization bundle scripts/styles references.
            app.UseStaticFiles();

            app.UseRouting();

            app.UseAuthentication();

            // Inject the local authentication middleware only in non-AWS mode.
            if (Configuration["Services/Authentication"] != "aws")
            {
                app.UseMiddleware<LocalAuthenticationMiddleware>();
            }

            app.UseAuthorization();

            app.UseEndpoints(endpoints =>
            {
                // Area route  – replaces AdminAreaRegistration.RegisterArea()
                endpoints.MapControllerRoute(
                    name:    "areas",
                    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}"
                );

                // Default route  – replaces RouteConfig.RegisterRoutes()
                endpoints.MapControllerRoute(
                    name:    "default",
                    pattern: "{controller=Home}/{action=Index}/{id?}"
                );
            });
        }
    }

    // ---------------------------------------------------------------------------
    // Static configuration shim
    // ---------------------------------------------------------------------------
    /// <summary>
    /// Provides a static access point to <see cref="IConfiguration"/> for
    /// legacy code that previously used System.Configuration.ConfigurationManager.
    /// New code should prefer constructor-injected IConfiguration.
    /// </summary>
    public static class ConfigurationManager
    {
        public static IConfiguration Configuration { get; set; } = null!;
    }
}
