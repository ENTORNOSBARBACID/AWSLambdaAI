using Amazon;
using Amazon.Lambda.Core;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using System.Text.Json;
using System.Text;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace AWSLambdaAI
{
    public class Function
    {
        // 1. Lo que recibimos del API Gateway Proxy
        public class ApiGatewayRequest
        {
            public string body { get; set; }
        }

        // 2. Lo que API Gateway Proxy nos OBLIGA a devolver
        public class ApiGatewayResponse
        {
            public int statusCode { get; set; }
            public string body { get; set; }
            public Dictionary<string, string> headers { get; set; } = new Dictionary<string, string>
            {
                { "Content-Type", "text/plain" }
            };
        }

        // Fíjate que ahora devolvemos un ApiGatewayResponse en lugar de un string
        public async Task<ApiGatewayResponse> FunctionHandler(ApiGatewayRequest input, ILambdaContext context)
        {
            try
            {
                string pregunta = input.body ?? "¿Cuándo ganó España el mundial?";

                // Leer Secretos
                string secretName = "secret-examen";
                IAmazonSecretsManager client = new AmazonSecretsManagerClient(RegionEndpoint.EUNorth1);

                GetSecretValueRequest request = new GetSecretValueRequest { SecretId = secretName };
                GetSecretValueResponse response = await client.GetSecretValueAsync(request);

                var secretDict = JsonSerializer.Deserialize<Dictionary<string, string>>(response.SecretString);
                string aiUrl = secretDict["ApiUrl"];
                string aiKey = secretDict["ApiKey"];

                // Llamar a IA
                using (HttpClient httpClient = new HttpClient())
                {
                    httpClient.DefaultRequestHeaders.Add("api-key", aiKey);

                    var payload = new
                    {
                        model = "gpt-4.1",
                        messages = new[] { new { role = "user", content = pregunta } },
                        max_tokens = 200
                    };

                    string jsonPayload = JsonSerializer.Serialize(payload);
                    StringContent content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                    HttpResponseMessage aiResponse = await httpClient.PostAsync(aiUrl, content);

                    if (aiResponse.IsSuccessStatusCode)
                    {
                        string jsonResult = await aiResponse.Content.ReadAsStringAsync();
                        using (JsonDocument doc = JsonDocument.Parse(jsonResult))
                        {
                            string textoRespuesta = doc.RootElement
                                .GetProperty("choices")[0]
                                .GetProperty("message")
                                .GetProperty("content")
                                .GetString();

                            // Devolvemos el 200 OK en formato Proxy
                            return new ApiGatewayResponse { statusCode = 200, body = textoRespuesta };
                        }
                    }

                    return new ApiGatewayResponse { statusCode = 400, body = "Error IA: " + await aiResponse.Content.ReadAsStringAsync() };
                }
            }
            catch (Exception ex)
            {
                return new ApiGatewayResponse { statusCode = 500, body = "Fallo interno en Lambda: " + ex.Message };
            }
        }
    }
}