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
    public class WeatherForecastController : ControllerBase
    {
        private static readonly string[] Summaries =
        [
            "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
        ];

        [HttpGet(Name = "GetWeatherForecast")]
        public async Task<IEnumerable<WeatherForecast>> GetAsync()
        {
            IChatClient chatClient = new OllamaChatClient(new Uri("http://localhost:11434/"));

            AIAgent writer = new ChatClientAgent(chatClient, new ChatClientAgentOptions
            {
                Name = "Writer",
                Instructions = "Write stories that are engaging and creative.",
                ChatOptions = new ChatOptions
                {
                    Tools = [
                AIFunctionFactory.Create(GetAuthor),
                AIFunctionFactory.Create(FormatStory)   
            ],
                    ModelId = "gpt-oss:20b"
                }
            });

            AIAgent editor = new ChatClientAgent(chatClient, new ChatClientAgentOptions
            {
                Name = "Editor",
                Instructions = "Make the story more engaging, fix grammar, and enhance the plot.",
                ChatOptions = new ChatOptions
                {
                    ModelId = "gpt-oss:20b"
                }
            });

            Workflow workflow = AgentWorkflowBuilder.BuildSequential(writer, editor);

            AgentRunResponse response = await writer.RunAsync("Write a short story about a haunted house.");

            return Enumerable.Range(1, 5).Select(index => new WeatherForecast
            {
                Date = DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
                TemperatureC = Random.Shared.Next(-20, 55),
                Summary = Summaries[Random.Shared.Next(Summaries.Length)]
            })
            .ToArray();
        }


    }
}
