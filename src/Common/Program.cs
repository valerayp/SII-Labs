global using System.Drawing;
global using Emgu.CV;
global using Emgu.CV.CvEnum;
global using Emgu.CV.Util;
using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.StaticFiles;

Console.OutputEncoding = Encoding.UTF8;
try
{
    // В архиве ресурсы лежат рядом с каталогом bin. Для запуска из IDE ищем их выше.
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "www"))) dir = dir.Parent;
    if (dir == null) throw new DirectoryNotFoundException("Распакуйте архив целиком, папка www не найдена.");
    Directory.SetCurrentDirectory(dir.FullName);
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions {
        ContentRootPath = dir.FullName, WebRootPath = "www", Args = Array.Empty<string>() });
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(o => {
        o.Listen(IPAddress.Loopback, 0);
        o.Limits.MaxRequestBodySize = 24000000;
    });
    var app = builder.Build();
    app.Use(async (ctx, next) => {
        if (ctx.Request.Host.Host != "127.0.0.1" ||
            (ctx.Request.Method == "POST" && (ctx.Request.Headers["X-SII"] != "1" ||
             ctx.Request.Headers.Origin.Count > 0 && ctx.Request.Headers.Origin != $"http://{ctx.Request.Host}")))
        { ctx.Response.StatusCode = 403; return; }
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        ctx.Response.Headers["X-Frame-Options"] = "DENY";
        ctx.Response.Headers["Cache-Control"] = "no-store";
        await next();
    });
    var mime = new FileExtensionContentTypeProvider();
    mime.Mappings[".traineddata"] = "application/octet-stream";
    app.UseStaticFiles(new StaticFileOptions {ContentTypeProvider = mime});
    app.MapGet("/", () => Results.File(Path.GetFullPath("www/lab" + Lab.Id + ".html"),"text/html; charset=utf-8"));
    CvInvoke.NumThreads = Math.Clamp(Environment.ProcessorCount, 1, 4);
    using var lab = new Lab();
    using var gate = new SemaphoreSlim(1,1);
    app.MapPost("/api/{action}", async (HttpContext context, string action) => {
        try
        {
            using var ms = new MemoryStream();
            await context.Request.Body.CopyToAsync(ms);
            await gate.WaitAsync();
            try { return Results.Json(lab.Run(action, ms.ToArray(), context.Request.Query)); }
            finally { gate.Release(); }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Results.BadRequest(new {error = ex is ArgumentException ? ex.Message
                : "Не удалось обработать кадр. Проверьте изображение и параметры."});
        }
    });
    await app.StartAsync();
    var url = app.Urls.First();
    Console.WriteLine($"СИИ • Лабораторная работа № {Lab.Id}\n{url}\nОставьте это окно открытым. Для завершения нажмите Ctrl+C.");
    if (!args.Contains("--no-browser"))
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { Console.WriteLine("Откройте адрес вручную в браузере."); }
    await app.WaitForShutdownAsync();
}
catch(Exception ex)
{
    Console.Error.WriteLine(ex);
    if (!Console.IsInputRedirected && !args.Contains("--no-browser")) Console.ReadLine();
    Environment.ExitCode = 1;
}

static class Frame
{
    public static Mat Gray(byte[] bytes)
    {
        var m = new Mat();
        if (bytes.Length > 0) CvInvoke.Imdecode(bytes, ImreadModes.Grayscale, m);
        if (m.IsEmpty || m.Width < 12 || m.Height < 12 || m.Width > 3000 || m.Height > 3000)
        { m.Dispose(); throw new ArgumentException("Выберите изображение от 12 до 3000 пикселей по каждой стороне."); }
        return m;
    }
    public static int Number(IQueryCollection q, string name, int fallback, int lo, int hi) =>
        int.TryParse(q[name],out int n) ? Math.Clamp(n, lo, hi) : fallback;
    public static int[] Box(Rectangle r) => new [] {r.X, r.Y, r.Width, r.Height};
}

// Прямой захват Emgu CV для камеры с индексом 0.
// Камера открывается только по явному нажатию отдельной кнопки в интерфейсе.
sealed class LocalCamera : IDisposable
{
    VideoCapture? camera;
    readonly object sync = new();
    Timer? idle;
    long last;
    public byte[] Capture()
    {
        lock(sync)
        {
            last=Environment.TickCount64;
            idle ??= new Timer(_ => {
                lock(sync) if(Environment.TickCount64-last>8000) Dispose();
            },null,3000,3000);
            try { return ReadFrame(); }
            catch { Dispose(); throw; }
        }
    }
    byte[] ReadFrame()
    {
        camera ??= new VideoCapture(0);
        using var m = new Mat();
        if (!camera.IsOpened || !camera.Read(m) || m.IsEmpty)
        { Dispose(); throw new ArgumentException("Камера 0 недоступна. Освободите её или выберите камеру браузера."); }
        using var small = new Mat();
        double s = Math.Min(1, 800.0 / Math.Max(m.Width,m.Height));
        CvInvoke.Resize(m, small, Size.Empty, s, s, Inter.Area);
        return CvInvoke.Imencode(".jpg", small);
    }
    public void Dispose()
    {
        lock(sync)
        {
            camera?.Dispose(); camera = null;
            idle?.Dispose(); idle = null;
        }
    }
}
