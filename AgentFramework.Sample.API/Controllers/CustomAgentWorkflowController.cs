using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using System.Text.Json;
using System.Text.Json.Serialization;
using static AgentFramework.Sample.API.Controllers.CustomAgentWorkflowController;

namespace AgentFramework.Sample.API.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class CustomAgentWorkflowController : Controller
    {
        [HttpGet(Name = "StartWorkflow")]
        public async void GetAsycn()
        {
            IChatClient chatClient = new OllamaChatClient(new Uri("http://localhost:11434/"));

            var sloganWriter = new SloganWriterExecutor("SloganWriter", chatClient);
            var feedbackProvider = new FeedbackExecutor("FeedbackProvider", chatClient);

            var workflow = new WorkflowBuilder(sloganWriter)
                .AddEdge(sloganWriter, feedbackProvider)//slogan ve feedbacki birbirine bağlar. slogan return ettıgı sonucu feedbacke gönderır.
                .AddEdge(feedbackProvider, sloganWriter)//feedback return ettıgı sonucu tekrar slogana gönderır. feedbackte minimum ratinge ulaşana kadar döngü devam eder.
                .WithOutputFrom(feedbackProvider)//workflowu bitirecek executoru belirler. yieldoutput methodu ile bitirir.
                .Build();

            var run = await InProcessExecution.RunAsync(workflow, "Create a slogan for a new electric SUV that is affordable and fun to drive.");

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
              IMessageHandler<string, SloganResult>,
              IMessageHandler<FeedbackResult, SloganResult>
        {
            private readonly AIAgent _agent;
            private readonly AgentThread _thread;

            /// <summary>
            /// Initializes a new instance of the <see cref="SloganWriterExecutor"/> class.
            /// </summary>
            /// <param name="id">A unique identifier for the executor.</param>
            /// <param name="chatClient">The chat client to use for the AI agent.</param>
            public SloganWriterExecutor(string id, IChatClient chatClient) : base(id)
            {
                ChatClientAgentOptions agentOptions = new(instructions: "You are a professional slogan writer. You will be given a task to create a slogan.")
                {
                    ChatOptions = new()
                    {
                        ResponseFormat = ChatResponseFormat.ForJsonSchema<SloganResult>(),
                        ModelId = "qwen3:30b-a3b"
                    }
                };

                this._agent = new ChatClientAgent(chatClient, agentOptions);
                this._thread = this._agent.GetNewThread();
            }

            public async ValueTask<SloganResult> HandleAsync(string message, IWorkflowContext context, CancellationToken cancellationToken = default)
            {
                var result = await this._agent.RunAsync(message, this._thread, cancellationToken: cancellationToken);

                var sloganResult = JsonSerializer.Deserialize<SloganResult>(result.Text) ?? throw new InvalidOperationException("Failed to deserialize slogan result.");

                return sloganResult;
            }

            public async ValueTask<SloganResult> HandleAsync(FeedbackResult message, IWorkflowContext context, CancellationToken cancellationToken = default)
            {
                var feedbackMessage = $"""
            Here is the feedback on your previous slogan:
            Comments: {message.Comments}
            Rating: {message.Rating}
            Suggested Actions: {message.Actions}

            Please use this feedback to improve your slogan.
            """;

                var result = await this._agent.RunAsync(feedbackMessage, this._thread, cancellationToken: cancellationToken);
                var sloganResult = JsonSerializer.Deserialize<SloganResult>(result.Text) ?? throw new InvalidOperationException("Failed to deserialize slogan result.");

                return sloganResult;
            }
        }

        /// <summary>
        /// A custom executor that uses an AI agent to provide feedback on a slogan.
        /// </summary>
        internal sealed class FeedbackExecutor : ReflectingExecutor<FeedbackExecutor>, IMessageHandler<SloganResult>
        {
            private readonly AIAgent _agent;
            private readonly AgentThread _thread;

            public int MinimumRating { get; init; } = 7;

            public int MaxAttempts { get; init; } = 5;

            private int _attempts;

            /// <summary>
            /// Initializes a new instance of the <see cref="FeedbackExecutor"/> class.
            /// </summary>
            /// <param name="id">A unique identifier for the executor.</param>
            /// <param name="chatClient">The chat client to use for the AI agent.</param>
            public FeedbackExecutor(string id, IChatClient chatClient) : base(id)
            {
                ChatClientAgentOptions agentOptions = new(instructions: "You are a professional editor. You will be given a slogan and the task it is meant to accomplish.")
                {
                    ChatOptions = new()
                    {
                        ResponseFormat = ChatResponseFormat.ForJsonSchema<FeedbackResult>(),
                        ModelId = "qwen3:30b-a3b"
                    }
                };

                this._agent = new ChatClientAgent(chatClient, agentOptions);
                this._thread = this._agent.GetNewThread();
            }

            public async ValueTask HandleAsync(SloganResult message, IWorkflowContext context, CancellationToken cancellationToken = default)
            {
                var sloganMessage = $"""
            Slogan: {message.Slogan}
            Please provide feedback on this slogan, including comments, a rating from 1 to 10, and suggested actions for improvement.
            """;

                var response = await this._agent.RunAsync(sloganMessage, this._thread, cancellationToken: cancellationToken);
                var feedback = JsonSerializer.Deserialize<FeedbackResult>(response.Text) ?? throw new InvalidOperationException("Failed to deserialize feedback.");

                if (feedback.Rating >= this.MinimumRating)
                {
                    await context.YieldOutputAsync($"The following slogan was accepted:\n\n{message.Slogan}", cancellationToken);
                    return;
                }

                if (this._attempts >= this.MaxAttempts)
                {
                    await context.YieldOutputAsync($"The slogan was rejected after {this.MaxAttempts} attempts. Final slogan:\n\n{message.Slogan}", cancellationToken);
                    return;
                }

                await context.SendMessageAsync(feedback, cancellationToken: cancellationToken);
                this._attempts++;
            }
        }
    }
}
