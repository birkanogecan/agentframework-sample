using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using OllamaSharp.Models.Chat;
using System.ComponentModel;
using static AgentFramework.Sample.API.AITools;


namespace AgentFramework.Sample.API.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class AgentController : ControllerBase
    {

        [HttpGet(Name = "StartAgent")]
        public async Task<string> GetAsync()
        {
            IChatClient chatClient = new OllamaChatClient(new Uri("http://localhost:11434/"));

            AIAgent mathWriter = new ChatClientAgent(chatClient, new ChatClientAgentOptions
            {
                Name = "MathWriter",
                Instructions = "Matematik sorusu üret",
                ChatOptions = new ChatOptions
                {
                    Tools = [
                AIFunctionFactory.Create(GetLevelOfQuestion)
            ],
                    ModelId = "gpt-oss:20b"
                }
            });

            AIAgent physicWriter = new ChatClientAgent(chatClient, new ChatClientAgentOptions
            {
                Name = "PhysicWriter",
                Instructions = "Fizik sorusu üret",
                ChatOptions = new ChatOptions
                {
                    Tools = [
                AIFunctionFactory.Create(GetLevelOfQuestion)
            ],
                    ModelId = "gpt-oss:20b"
                }
            });

            var middlewareEnableAgent = physicWriter.AsBuilder()
                .Use(CustomAgentRunMiddleware)
                .Use(CustomFunctionCallingMiddleware)
                .Build();


            AIAgent resolver = new ChatClientAgent(chatClient, new ChatClientAgentOptions
            {
                Name = "Resolver",
                Instructions = "Üretilen matematik sorusunun seviyesine göre vereceğin cevabın ne kadar detaylı olacağını tespit et, sonra cevap ver.",
                ChatOptions = new ChatOptions
                {
                    Tools = [
                AIFunctionFactory.Create(GetTypeOfAnswer)
            ],
                    ModelId = "gpt-oss:20b"

                }
            });

            AIAgent formatter = new ChatClientAgent(chatClient, new ChatClientAgentOptions
            {
                Name = "Formatter",
                Instructions = "Üretilen soru ve cevabı json formatına dönüştür. yalnızca json yanıtı dön",
                ChatOptions = new ChatOptions
                {
                    ModelId = "gpt-oss:20b"
                }
            });

            Workflow workflowSequential = AgentWorkflowBuilder.BuildSequential(mathWriter, resolver, formatter);

            Workflow workflowConcurrent = AgentWorkflowBuilder.BuildConcurrent(new List<AIAgent> { mathWriter, physicWriter }, AggregatorHandler);

            var workflowAsAgent = await workflowSequential.AsAgentAsync();
            var response = await workflowAsAgent.RunAsync();
            string text = response.AsChatResponse().Messages.Last().Text;

            var workflowConcurentAsAgent = await workflowConcurrent.AsAgentAsync();
            var responseConcurent = await workflowConcurentAsAgent.RunAsync();
            var messages = responseConcurent.Text;

            return text;
        }

        private AIAgent CustomAgentRunMiddleware(AIAgent agent)
        {
           return agent;
        }

        private List<ChatMessage> AggregatorHandler(IList<List<ChatMessage>> list)
        {
            List<ChatMessage> messages = new List<ChatMessage>();
            foreach (var item in list)
            {
                messages.Add(item.LastOrDefault());
            }
            return messages;
        }

        async ValueTask<object?> CustomFunctionCallingMiddleware(
    AIAgent agent,
    FunctionInvocationContext context,
    Func<FunctionInvocationContext, CancellationToken, ValueTask<object?>> next,
    CancellationToken cancellationToken)
        {
            Console.WriteLine($"Function Name: {context!.Function.Name}");
            var result = await next(context, cancellationToken);
            Console.WriteLine($"Function Call Result: {result}");

            return result;
        }
    }
}
