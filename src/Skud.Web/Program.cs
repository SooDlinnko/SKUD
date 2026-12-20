using Skud.Web;
using Skud.Web.Import;

if (args.FirstOrDefault() == "import-json")
{
    Environment.ExitCode = await EventImport.RunAsync(args);
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages();
builder.Services.AddSingleton<JournalUpdates>();

var app = builder.Build();
app.UseStaticFiles();
app.MapRazorPages();
app.MapGet("/journal-updates", (HttpContext context, JournalUpdates updates) => updates.StreamAsync(context));
app.Run();
