using Skud.Web.Import;

if (args.FirstOrDefault() == "import-json")
{
    Environment.ExitCode = await EventImport.RunAsync(args);
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages();

var app = builder.Build();
app.UseStaticFiles();
app.MapRazorPages();
app.Run();
