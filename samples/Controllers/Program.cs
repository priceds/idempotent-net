using Idempotent;
using Idempotent.Stores.Memory;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddIdempotency().AddMemoryStore();

var app = builder.Build();
app.UseIdempotency();
app.MapControllers();
app.Run();
