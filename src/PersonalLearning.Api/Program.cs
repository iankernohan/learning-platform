using PersonalLearning.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddLearningPersistence(builder.Configuration.GetConnectionString("PersonalLearning"));
var app = builder.Build();

app.Run();
