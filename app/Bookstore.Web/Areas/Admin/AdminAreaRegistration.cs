using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;


namespace Bookstore.Web.Areas
{
    public class AdminAreaRegistration
    {
        public void RegisterArea(IApplicationBuilder app)
        {
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapAreaControllerRoute("Admin_default", "Admin_default", "{controller=Home}/{action=Index}/{id?}");
            });
        }
    }
}
