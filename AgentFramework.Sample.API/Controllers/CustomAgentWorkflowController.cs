using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentFramework.Sample.API.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class CustomAgentWorkflowController : Controller
    {
        [HttpGet(Name = "StartWorkflow")]
        public async Task<string> GetAsycn()
        {
            IChatClient chatClient = new OllamaChatClient(new Uri("http://localhost:11434/"));

            // Create the executors
            var sloganWriter = new SloganWriterExecutor("SloganWriter", chatClient);
            var feedbackProvider = new FeedbackExecutor("FeedbackProvider", chatClient);

            // Build the workflow by adding executors and connecting them
            var workflow = new WorkflowBuilder(sloganWriter)
                .AddEdge(sloganWriter, feedbackProvider)//slogan ve feedbacki birbirine bağlar. slogan return ettıgı sonucu feedbacke gönderır.
                .AddEdge(feedbackProvider, sloganWriter)//feedback return ettıgı sonucu tekrar slogana gönderır. feedbackte minimum ratinge ulaşana kadar döngü devam eder.
                .WithOutputFrom(feedbackProvider)//workflowu bitirecek executoru belirler. yieldoutput methodu ile bitirir.
                .Build();

            // Execute the workflow
            var run = await InProcessExecution.RunAsync(workflow, "Create a slogan for a new electric SUV that is affordable and fun to drive.");
            
            
            //var wf = await workflow.AsAgentAsync();
            //var  result = await wf.RunAsync("Create a slogan for a new electric SUV that is affordable and fun to drive.");

            return "";
        }

        /// <summary>
        /// A class representing the output of the slogan writer agent.
        /// </summary>
        public sealed class SloganResult
        {

            [JsonPropertyName("slogan")]
            public required string Slogan { get; set; }
        }

        /// <summary>
        /// A class representing the output of the feedback agent.
        /// </summary>
        public sealed class FeedbackResult
        {
            [JsonPropertyName("comments")]
            public string Comments { get; set; } = string.Empty;

            [JsonPropertyName("rating")]
            public int Rating { get; set; }

            [JsonPropertyName("actions")]
            public string Actions { get; set; } = string.Empty;
        }

        /// <summary>
        /// A custom executor that uses an AI agent to generate slogans based on a given task.
        /// Note that this executor has two message handlers:
        /// 1. HandleAsync(string message): Handles the initial task to create a slogan.
        /// 2. HandleAsync(Feedback message): Handles feedback to improve the slogan.
        /// </summary>
        internal sealed class SloganWriterExecutor
            : ReflectingExecutor<SloganWriterExecutor>,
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

            public int MinimumRating { get; init; } = 6;

            public int MaxAttempts { get; init; } = 3;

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
