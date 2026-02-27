using System.Diagnostics;
using System.IO.Compression;
using Geospatial.GDALAssist;
using MeshDemo.Api.Hubs;
using MeshDemo.Api.Services;
using Microsoft.AspNetCore.ResponseCompression;

// GDAL must be initialized before any projection/reprojection calls
GDALSetup.InitializeMultiplatform("C:\\GDAL");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddSignalR();

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        new[] { "application/json", "application/geo+json" });
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
    options.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options =>
    options.Level = CompressionLevel.Fastest);

var projDbPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "..", "proj.db"));
builder.Services.AddSingleton(new ProjDbService(projDbPath));

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins("http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

// Auto-start Vite dev server in Development mode
Process? viteProcess = null;
if (app.Environment.IsDevelopment())
{
    var clientDir = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "..", "client"));
    if (Directory.Exists(clientDir))
    {
        viteProcess = Process.Start(new ProcessStartInfo
        {
            FileName = "npm",
            Arguments = "run dev",
            WorkingDirectory = clientDir,
            UseShellExecute = true,
        });
        app.Lifetime.ApplicationStopping.Register(() =>
        {
            if (viteProcess is { HasExited: false })
            {
                viteProcess.Kill(entireProcessTree: true);
                viteProcess.Dispose();
            }
        });
    }
}

app.UseResponseCompression();
app.UseCors();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();
app.MapHub<MeshHub>("/hubs/mesh");

app.MapFallbackToFile("index.html");

app.Run();
