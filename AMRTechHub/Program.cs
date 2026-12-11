using System.Threading.RateLimiting;
using AMRTechHub.Data;
using AMRTechHub.Hubs;
using AMRTechHub.Infrastructure;
using AMRTechHub.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Deployment override: set AMRTECHHUB_DB, DATABASE_URL, or the standard
// ConnectionStrings__DefaultConnection environment variable on the host.
string? dbValue = Environment.GetEnvironmentVariable("AMRTECHHUB_DB")
    ?? Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? builder.Configuration.GetConnectionString("DefaultConnection");
if (!string.IsNullOrWhiteSpace(dbValue))
    builder.Configuration["ConnectionStrings:DefaultConnection"] = NormalizeConnectionString(dbValue);

builder.Services.AddScoped<DatabaseHelper>();
builder.Services.AddScoped<UserActivityFilter>();
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<UserActivityFilter>();
    // Every state-changing form/API call must present an anti-forgery token.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// Fixed-window brute-force guard on the sign-in endpoint, partitioned per client IP.
builder.Services.AddAntiforgery(options => options.HeaderName = "RequestVerificationToken");
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            "Too many sign-in attempts. Please wait a minute and try again.", cancellationToken);
    };
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

builder.Services.AddSignalR();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<OutboundMessenger>();
builder.Services.AddScoped<SocialAuthService>();
builder.Services.AddSingleton<LiveUpdatesService>();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

try
{
    var dbHelper = new DatabaseHelper(app.Configuration);
    dbHelper.EnsureDatabaseInitialized();
}
catch (Exception ex)
{
    Console.WriteLine("Database initialization note: " + ex.Message);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseForwardedHeaders();
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/healthz"),
    branch => branch.UseHttpsRedirection());
app.UseStaticFiles();

app.UseRouting();
app.UseRateLimiter();
app.UseSession();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Login}/{id?}");

app.MapHub<LiveUpdatesHub>("/hubs/live");
app.MapGet("/healthz", () => Results.Text("ok"));

app.Run();

// Accepts a Npgsql key=value connection string, or converts the postgres:// URI
// form that Supabase's dashboard shows into one.
static string NormalizeConnectionString(string value)
{
    if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
        !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        return value;
    }

    var uri = new Uri(value);
    string[] userInfo = uri.UserInfo.Split(':', 2);
    var result = new NpgsqlConnectionStringBuilder
    {
        Host = uri.Host,
        Port = uri.IsDefaultPort ? 5432 : uri.Port,
        Database = uri.AbsolutePath.TrimStart('/'),
        Username = Uri.UnescapeDataString(userInfo[0]),
        Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty,
        SslMode = SslMode.Require
    };
    return result.ConnectionString;
}
