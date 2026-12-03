using Nite;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNite();
var app = builder.Build();
app.UseNite();
app.MapNiteSpa();
app.Run();
