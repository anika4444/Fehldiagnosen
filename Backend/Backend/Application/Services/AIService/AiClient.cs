using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Backend.Infrastructure.Observability;

namespace Backend.Application.Services.AIService
{
    public class AiClient : IAiClient
    {
        // Node liefert Enums als Namen (z.B. conditionStatus = "Active")
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<AiClient> _logger;

        public AiClient(IHttpClientFactory httpClientFactory, ILogger<AiClient> logger)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public async Task<AiClientResult<T>> PostAsync<T>(string endpoint, object payload, TimeSpan? timeout = null)
        {
            try
            {
                var httpClient = _httpClientFactory.CreateClient();
                if (timeout.HasValue)
                {
                    httpClient.Timeout = timeout.Value;
                }

                using var response = await httpClient.PostAsJsonAsync(endpoint, payload);

                if (!response.IsSuccessStatusCode)
                {
                    AppMetrics.AiServiceErrors.WithLabels(OperationName(endpoint)).Inc();
                    _logger.LogWarning("KI-Service antwortete mit Status {StatusCode}", (int)response.StatusCode);

                    return new AiClientResult<T>(response.StatusCode == HttpStatusCode.UnprocessableEntity
                        ? AiClientOutcome.UnprocessableEntity
                        : AiClientOutcome.ErrorResponse);
                }

                var data = await response.Content.ReadFromJsonAsync<T>(JsonOptions);
                return new AiClientResult<T>(AiClientOutcome.Success, data);
            }
            catch (Exception ex)
            {
                AppMetrics.AiServiceErrors.WithLabels(OperationName(endpoint)).Inc();
                // Nur der Typ: Ausnahmetexte können Inhalte aus der KI-Antwort enthalten
                _logger.LogError("KI-Aufruf fehlgeschlagen: {ExceptionType}", ex.GetType().Name);
                return new AiClientResult<T>(AiClientOutcome.Unavailable);
            }
        }

        // Label für ai_service_errors_total: letzter Pfadteil des Endpoints, z.B. "explain" oder "interpret-medical-letter"
        private static string OperationName(string endpoint) =>
            Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ? uri.Segments[^1].Trim('/') : "unknown";
    }
}
