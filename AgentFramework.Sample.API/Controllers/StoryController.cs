using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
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

            AIAgent writer = new ChatClientAgent(chatClient, new ChatClientAgentOptions
            {
                Name = "Writer",
                Instructions = "Matematik sorusu üret",
                ChatOptions = new ChatOptions
                {
                    Tools = [
                AIFunctionFactory.Create(GetLevelOfQuestion)
            ],
                    ModelId = "gpt-oss:20b"
                }
            });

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

            Workflow workflow = AgentWorkflowBuilder.BuildSequential(writer, resolver, formatter);

            var workflowAsAgent = await workflow.AsAgentAsync();
            var response = await workflowAsAgent.RunAsync();

            string text = response.AsChatResponse().Messages.Last().Text;

            return text;
        }


    }
}
