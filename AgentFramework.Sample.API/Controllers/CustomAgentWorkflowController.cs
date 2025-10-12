using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using System.Text.Json;
using System.Text.Json.Serialization;
using static AgentFramework.Sample.API.Controllers.CustomAgentWorkflowController;

namespace AgentFramework.Sample.API.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class CustomAgentWorkflowController : Controller
    {
        private readonly IConfiguration _configuration;

        public CustomAgentWorkflowController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet(Name = "StartWorkflow")]
        public async void GetAsycn()
        {
            IChatClient chatClient = new OllamaChatClient(new Uri(_configuration["AgentSettings:OllamaUri"]));

            var sloganWriter = new SloganWriterExecutor("SloganWriter", chatClient, _configuration);
            var feedbackProvider = new FeedbackExecutor("FeedbackProvider", chatClient, _configuration);

            var workflow = new WorkflowBuilder(sloganWriter)
                .AddEdge(sloganWriter, feedbackProvider)//slogan ve feedbacki birbirine bağlar. slogan return ettıgı sonucu feedbacke gönderır.
                .AddEdge(feedbackProvider, sloganWriter)//feedback return ettıgı sonucu tekrar slogana gönderır. feedbackte minimum ratinge ulaşana kadar döngü devam eder.
                .WithOutputFrom(feedbackProvider)//workflowu bitirecek executoru belirler. yieldoutput methodu ile bitirir.
                .Build();

            var run = await InProcessExecution.RunAsync(workflow, _configuration["AgentSettings:InitialPrompt"]);

            foreach (var output in run.OutgoingEvents)
            {
                switch (output)
                {
                    case WorkflowOutputEvent outputEvent:
                        Console.WriteLine($"Workflow completed with output: {outputEvent.Data}");
                        break;
                    case ExecutorInvokedEvent invokedEvent:
                        if (output.Data is SloganResult sloganResult)
                            Console.WriteLine($"Executor {invokedEvent.ExecutorId} invoked. With data: {sloganResult.Slogan}");
                        if (output.Data is FeedbackResult feedbackResult)
                            Console.WriteLine($"Executor {invokedEvent.ExecutorId} invoked. With data: Rating: {feedbackResult.Rating}, Comments: {feedbackResult.Comments}, Actions: {feedbackResult.Actions}");
                        break;
                    default:
                        break;
                }
            }
        }

        public sealed class SloganResult
        {
            [JsonPropertyName("slogan")]
            public required string Slogan { get; set; }
        }

        public sealed class FeedbackResult
        {
            [JsonPropertyName("comments")]
            public string Comments { get; set; } = string.Empty;

            [JsonPropertyName("rating")]
            public int Rating { get; set; }

            [JsonPropertyName("actions")]
            public string Actions { get; set; } = string.Empty;
        }

        internal sealed class SloganWriterExecutor : ReflectingExecutor<SloganWriterExecutor>,
              IMessageHandler<string>,
              IMessageHandler<FeedbackResult>
        {
            private readonly AIAgent _agent;
            private readonly AgentThread _thread;
            private readonly IConfiguration _config;

            public SloganWriterExecutor(string id, IChatClient chatClient, IConfiguration config) : base(id)
            {
                _config = config;
                string instructions = _config["AgentSettings:SloganWriterInstructions"];
                string modelId = _config["AgentSettings:ModelId"];

                ChatClientAgentOptions agentOptions = new(instructions: instructions)
                {
                    ChatOptions = new()
                    {
                        ResponseFormat = ChatResponseFormat.ForJsonSchema<SloganResult>(),
                        ModelId = modelId
                    }
                };

                this._agent = new ChatClientAgent(chatClient, agentOptions);
                this._thread = this._agent.GetNewThread();
            }

            public async ValueTask HandleAsync(string message, IWorkflowContext context, CancellationToken cancellationToken = default)
            {
                var result = await this._agent.RunAsync(message, this._thread, cancellationToken: cancellationToken);

                var sloganResult = JsonSerializer.Deserialize<SloganResult>(result.Text) ?? throw new InvalidOperationException("Failed to deserialize slogan result.");

                await context.SendMessageAsync(sloganResult, cancellationToken: cancellationToken);
            }

            public async ValueTask HandleAsync(FeedbackResult message, IWorkflowContext context, CancellationToken cancellationToken = default)
            {
                var feedbackMessage = string.Format(_config["AgentSettings:FeedbackMessageTemplate"], message.Comments, message.Rating, message.Actions);

                var result = await this._agent.RunAsync(feedbackMessage, this._thread, cancellationToken: cancellationToken);
                var sloganResult = JsonSerializer.Deserialize<SloganResult>(result.Text) ?? throw new InvalidOperationException("Failed to deserialize slogan result.");

                await context.SendMessageAsync(sloganResult, cancellationToken: cancellationToken);
            }
        }

        internal sealed class FeedbackExecutor : ReflectingExecutor<FeedbackExecutor>, IMessageHandler<SloganResult>
        {
            private readonly AIAgent _agent;
            private readonly AgentThread _thread;
            private readonly IConfiguration _config;

            public int MinimumRating { get; init; }

            public int MaxAttempts { get; init; }

            private int _attempts;

            public FeedbackExecutor(string id, IChatClient chatClient, IConfiguration config) : base(id)
            {
                _config = config;
                string instructions = _config["AgentSettings:FeedbackInstructions"];
                string modelId = _config["AgentSettings:ModelId"];
                MinimumRating = int.Parse(_config["AgentSettings:MinimumRating"]);
                MaxAttempts = int.Parse(_config["AgentSettings:MaxAttempts"]);

                ChatClientAgentOptions agentOptions = new(instructions: instructions)
                {
                    ChatOptions = new()
                    {
                        ResponseFormat = ChatResponseFormat.ForJsonSchema<FeedbackResult>(),
                        ModelId = modelId
                    }
                };

                this._agent = new ChatClientAgent(chatClient, agentOptions);
                this._thread = this._agent.GetNewThread();
            }

            public async ValueTask HandleAsync(SloganResult message, IWorkflowContext context, CancellationToken cancellationToken = default)
            {
                var sloganMessage = string.Format(_config["AgentSettings:SloganMessageTemplate"], message.Slogan);

                var response = await this._agent.RunAsync(sloganMessage, this._thread, cancellationToken: cancellationToken);
                var feedback = JsonSerializer.Deserialize<FeedbackResult>(response.Text) ?? throw new InvalidOperationException("Failed to deserialize feedback.");

                if (feedback.Rating >= this.MinimumRating)
                {
                    await context.YieldOutputAsync(string.Format(_config["AgentSettings:AcceptedOutputTemplate"], message.Slogan), cancellationToken);
                    return;
                }

                if (this._attempts >= this.MaxAttempts)
                {
                    await context.YieldOutputAsync(string.Format(_config["AgentSettings:RejectedOutputTemplate"], this.MaxAttempts, message.Slogan), cancellationToken);
                    return;
                }

                await context.SendMessageAsync(feedback, cancellationToken: cancellationToken);
                this._attempts++;
            }
        }
    }
}
