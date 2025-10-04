var builder = DistributedApplication.CreateBuilder(args);

builder.AddProject<Projects.AgentFramework_Sample_API>("agentframework-sample-api");

builder.Build().Run();
