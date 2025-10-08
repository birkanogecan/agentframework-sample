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

        [Description("Üretilecek sorunun seviyesine göre, vereceğin cevabın ne kadar detaylı olacağını belirler")]
        public static string GetTypeOfAnswer([Description("Sorunun zorluk seviyesi")]string questionLevel)
        { 
            string answerType = questionLevel == "İlkokul seviyesi" ? "Basit cevap ver" : "Detaylı cevap ver";
            return answerType;
        }
         
    }
}
