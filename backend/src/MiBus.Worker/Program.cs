using MiBus.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddMiBusWorker();

var host = builder.Build();
host.Run();
