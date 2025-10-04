using System.ComponentModel;

namespace AgentFramework.Sample.API
{
    public static class AITools
    {
        [Description("Gets the author of the story.")]
        public static string GetAuthor() => "Jack Torrance";

        [Description("Formats the story for display.")]
        public static string FormatStory(string title, string author, string story) =>
            $"Title: {title}\nAuthor: {author}\n\n{story}";
    }
}
