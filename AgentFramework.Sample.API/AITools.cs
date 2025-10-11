using System.ComponentModel;

namespace AgentFramework.Sample.API
{
    public static class AITools
    {
        [Description("Üretilecek sorunun zorluk seviyesini belirler.")]
        public static string GetLevelOfQuestion()
        {
            string questionLEvel = Random.Shared.Next(1, 100) / 2 == 0 ? "İlkokul seviyesi" : "Ortaokul seviyesi";
            return questionLEvel;
        }
         
    }
}
