using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Power7.Models;
using Power7.Web.Models;

var builder = WebApplication.CreateBuilder(args);
Stripe.StripeConfiguration.ApiKey = builder.Configuration["Stripe:SecretKey"];

// Add services to the container.
builder.Services.AddControllersWithViews();

builder.Services.AddDbContext<Power7Context>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Power7Db")));

builder.Services.AddScoped<Power7.Services.EmailService>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";
        options.Cookie.HttpOnly = true;
    });

Stripe.StripeConfiguration.ApiKey = builder.Configuration["Stripe:SecretKey"];
var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var context = services.GetRequiredService<Power7Context>();
    DbInitializer.Initialize(context);
    var admin = context.Users.FirstOrDefault(u => u.Email == "admin@power7.ro");
    if (admin == null)
    {
        context.Users.Add(new Power7.Models.User
        {
            FullName = "Admin",
            Email = "admin@power7.ro",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin123!"),
            Role = "Admin"
        });
    }
    else
    {
        admin.Role = "Admin";
        admin.PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin123!");
    }
    context.SaveChanges();
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
