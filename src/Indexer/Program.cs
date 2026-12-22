using Core;

// Worker 2: stores the OCR text in Elasticsearch
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService(p => ActivatorUtilities.CreateInstance<QueueWorker<IndexJob>>(p,
    Queues.Index, (Func<IndexJob, Task>)p.GetRequiredService<ISearch>().Index));
builder.Build().Run();
