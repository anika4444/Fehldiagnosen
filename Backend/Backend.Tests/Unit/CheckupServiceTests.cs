using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text;
using System.Text.Json;
using Backend.Application.Common.Results;
using Backend.Application.Repositories;
using Backend.Application.Services.AIService;
using Backend.Application.Services.CheckupService;
using Backend.Application.Services.CheckupService.Dto;
using Backend.Application.Services.DrugInteractionService;
using Backend.Application.Services.DrugInteractionService.Dto;
using Backend.Domain.Entities;
using Backend.Domain.Enums;
using Microsoft.Extensions.Options;
using Moq;

namespace Backend.Tests.Unit;

public class CheckupServiceTests
{
    private const int PatientId = 1;
    private const string OwnerUserId = "owner";
    private const string AiEndpoint = "http://ai.test/ai/checkup-summary";

    private static readonly DateTime From = new(2026, 1, 1);
    private static readonly DateTime To = new(2026, 3, 31);

    private readonly Mock<IPatientRepository> _patientRepository = new();
    private readonly Mock<IDiagnosisRepository> _diagnosisRepository = new();
    private readonly Mock<IMedicationRepository> _medicationRepository = new();
    private readonly Mock<IPatientSymptomRepository> _symptomRepository = new();
    private readonly Mock<ICommunicationLevelRepository> _communicationLevelRepository = new();
    private readonly Mock<IDrugInteractionService> _drugInteractionService = new();
    private readonly FakeHttpHandler _aiHandler = new();
    private readonly CheckupService _service;

    public CheckupServiceTests()
    {
        _patientRepository.Setup(r => r.FindByIdAsync(PatientId))
            .ReturnsAsync(new Patient { Id = PatientId, UserId = OwnerUserId, CommunicationLevelId = 2 });
        _communicationLevelRepository.Setup(r => r.GetAllAsync())
            .ReturnsAsync([
                new CommunicationLevel { Id = 1, Name = "L1", KiPrompt = "einfach" },
                new CommunicationLevel { Id = 2, Name = "L2", KiPrompt = "mittel" }
            ]);
        _diagnosisRepository.Setup(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, It.IsAny<DateTime>(), It.IsAny<DateTime>())).ReturnsAsync([]);
        _medicationRepository.Setup(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, It.IsAny<DateTime>(), It.IsAny<DateTime>())).ReturnsAsync([]);
        _symptomRepository.Setup(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, It.IsAny<DateTime>(), It.IsAny<DateTime>())).ReturnsAsync([]);
        _drugInteractionService.Setup(s => s.GetVerifiedDrugDataAsync(It.IsAny<IEnumerable<string?>>()))
            .ReturnsAsync(new VerifiedDrugDataDto());

        // Echter AiClient, nur die HTTP-Antwort ist simuliert: So wird auch der Payload geprüft
        var httpClientFactory = new Mock<IHttpClientFactory>();
        httpClientFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(_aiHandler));
        var aiClient = new AiClient(httpClientFactory.Object, NullLogger<AiClient>.Instance);

        var options = Options.Create(new AiServiceOptions { CheckupSummaryEndpoint = AiEndpoint });

        _service = new CheckupService(
            _patientRepository.Object,
            _diagnosisRepository.Object,
            _medicationRepository.Object,
            _symptomRepository.Object,
            _communicationLevelRepository.Object,
            _drugInteractionService.Object,
            aiClient,
            options);
    }

    private Task<ServiceResult<CheckupSummaryResponse>> Generate(string? userId = OwnerUserId) =>
        _service.GenerateCheckupSummary(PatientId, userId, new CheckupSummaryRequest { From = From, To = To });

    private static Diagnosis Diagnosis(int id, string title, DateTime date, ConditionStatus status = ConditionStatus.Active,
        string? icdCode = null, string? note = null)
    {
        var diagnosis = Backend.Domain.Entities.Diagnosis.Create(PatientId, title, status, EntryBy.Patient,
            icdCode: icdCode, note: note, diagnosisDate: date);
        diagnosis.Id = id;
        return diagnosis;
    }

    #region Zugriff

    [Fact]
    public async Task UnknownPatient_ReturnsNotFound()
    {
        var result = await _service.GenerateCheckupSummary(99, OwnerUserId, new CheckupSummaryRequest { From = From, To = To });

        Assert.Equal(ServiceErrorType.NotFound, result.ErrorType);
    }

    [Fact]
    public async Task ForeignUser_ReturnsForbidden()
    {
        var result = await Generate("someone-else");

        Assert.Equal(ServiceErrorType.Forbidden, result.ErrorType);
        Assert.Null(_aiHandler.LastRequestBody);
    }

    [Fact]
    public async Task Doctor_WithoutUserId_HasAccess()
    {
        var result = await Generate(userId: null);

        Assert.True(result.IsSuccess);
    }

    #endregion

    #region Zeitraum und Daten

    // Gefiltert wird in der Datenbank, der Service muss den Zeitraum nur weitergeben
    [Fact]
    public async Task PassesRequestedRange_ToAllRepositories()
    {
        await Generate();

        _diagnosisRepository.Verify(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, From, To), Times.Once);
        _medicationRepository.Verify(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, From, To), Times.Once);
        _symptomRepository.Verify(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, From, To), Times.Once);
    }

    [Fact]
    public async Task Diagnoses_AreMappedToResponse()
    {
        _diagnosisRepository.Setup(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, From, To)).ReturnsAsync([
            Diagnosis(3, "mitten", new DateTime(2026, 2, 15), ConditionStatus.Chronical, icdCode: "E11", note: "Notiz")
        ]);

        var result = await Generate();

        var mapped = Assert.Single(result.Data!.Diagnoses);
        Assert.Equal(3, mapped.Id);
        Assert.Equal("mitten", mapped.Diagnosis);
        Assert.Equal("E11", mapped.ICD10Code);
        Assert.Equal(2026, mapped.Year);
        Assert.Equal("Chronical", mapped.Status);
        Assert.Equal("Notiz", mapped.Comment);
    }

    [Fact]
    public async Task Medications_AndSymptoms_AreMappedToResponse()
    {
        _medicationRepository.Setup(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, From, To)).ReturnsAsync([
            new Medication { Id = 4, PatientId = PatientId, Name = "Metformin", AtcCode = "A10BA02", IntakeStartDate = From, DurationInDays = 7 }
        ]);
        _symptomRepository.Setup(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, From, To)).ReturnsAsync([
            new PatientSymptom { Id = 2, SymptomName = "Kopfschmerzen", OccurrenceTime = From.AddHours(5), Intensity = 6 }
        ]);

        var result = await Generate();

        var medication = Assert.Single(result.Data!.Medications);
        Assert.Equal("A10BA02", medication.AtcCode);
        Assert.Equal(From.AddDays(7), medication.EndDate);
        var symptom = Assert.Single(result.Data.Symptoms);
        Assert.Equal("Kopfschmerzen", symptom.SymptomName);
        Assert.Equal(6, symptom.Intensity);
    }

    #endregion

    #region KI-Aufruf

    [Fact]
    public async Task AiSummary_IsTakenFromAiResponse()
    {
        _aiHandler.ResponseBody = """{ "summary": "Alles im grünen Bereich" }""";

        var result = await Generate();

        Assert.Equal("Alles im grünen Bereich", result.Data!.AiSummary);
        Assert.Null(result.Data.AiSummaryError);
        Assert.Equal(AiEndpoint, _aiHandler.LastRequestUri?.ToString());
    }

    [Fact]
    public async Task AiPayload_ContainsCommunicationLevelOfPatient_AndData()
    {
        _diagnosisRepository.Setup(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, From, To)).ReturnsAsync([
            Diagnosis(1, "im Zeitraum", new DateTime(2026, 2, 1))
        ]);

        await Generate();

        using var payload = JsonDocument.Parse(_aiHandler.LastRequestBody!);
        Assert.Equal("L2", payload.RootElement.GetProperty("langLevel").GetString());
        Assert.Equal("mittel", payload.RootElement.GetProperty("kiPrompt").GetString());
        var diagnosis = Assert.Single(payload.RootElement.GetProperty("diagnoses").EnumerateArray());
        Assert.Equal("im Zeitraum", diagnosis.GetProperty("diagnosis").GetString());
    }

    [Fact]
    public async Task AiPayload_FallsBackToFirstCommunicationLevel()
    {
        _patientRepository.Setup(r => r.FindByIdAsync(PatientId))
            .ReturnsAsync(new Patient { Id = PatientId, UserId = OwnerUserId, CommunicationLevelId = null });

        await Generate();

        using var payload = JsonDocument.Parse(_aiHandler.LastRequestBody!);
        Assert.Equal("L1", payload.RootElement.GetProperty("langLevel").GetString());
    }

    // Die KI darf Nebenwirkungen und Wechselwirkungen nur aus geprüften DrugBank-Daten nennen
    [Fact]
    public async Task AiPayload_ContainsVerifiedDrugData_WithSource()
    {
        _medicationRepository.Setup(r => r.FindAllByPatientIdAndDateRangeAsync(PatientId, From, To)).ReturnsAsync([
            new Medication { Id = 1, PatientId = PatientId, Name = "Aspirin", AtcCode = "N02BA01" },
            new Medication { Id = 2, PatientId = PatientId, Name = "Ohne ATC" }
        ]);
        _drugInteractionService.Setup(s => s.GetVerifiedDrugDataAsync(It.IsAny<IEnumerable<string?>>()))
            .ReturnsAsync(new VerifiedDrugDataDto
            {
                SideEffectsByAtcCode = new(StringComparer.OrdinalIgnoreCase) { ["N02BA01"] = "Magenblutungen" },
                Interactions = ["Wechselwirkung mit Warfarin: erhöhtes Blutungsrisiko"]
            });

        await Generate();

        using var payload = JsonDocument.Parse(_aiHandler.LastRequestBody!);
        var medications = payload.RootElement.GetProperty("medications").EnumerateArray().ToList();
        Assert.Equal("Magenblutungen", medications[0].GetProperty("verifiedSideEffects").GetString());
        Assert.Equal(JsonValueKind.Null, medications[1].GetProperty("verifiedSideEffects").ValueKind);
        Assert.Equal("Wechselwirkung mit Warfarin: erhöhtes Blutungsrisiko",
            Assert.Single(payload.RootElement.GetProperty("verifiedInteractions").EnumerateArray()).GetString());
        Assert.Equal(VerifiedDrugDataDto.SourceName, payload.RootElement.GetProperty("verifiedSource").GetString());
    }

    [Fact]
    public async Task AiServiceError_ReturnsDataWithError()
    {
        _aiHandler.StatusCode = HttpStatusCode.InternalServerError;

        var result = await Generate();

        Assert.True(result.IsSuccess);
        Assert.Null(result.Data!.AiSummary);
        Assert.Equal("KI-Zusammenfassung aktuell nicht verfügbar.", result.Data.AiSummaryError);
    }

    [Fact]
    public async Task AiResponseWithoutSummary_ReturnsDataWithError()
    {
        _aiHandler.ResponseBody = """{ "other": "x" }""";

        var result = await Generate();

        Assert.Null(result.Data!.AiSummary);
        Assert.Equal("KI-Zusammenfassung konnte nicht erstellt werden.", result.Data.AiSummaryError);
    }

    [Fact]
    public async Task AiServiceUnreachable_ReturnsDataWithError()
    {
        _aiHandler.ExceptionToThrow = new HttpRequestException("Connection refused");

        var result = await Generate();

        Assert.True(result.IsSuccess);
        Assert.Null(result.Data!.AiSummary);
        Assert.Equal("KI-Service aktuell nicht erreichbar. Bitte später erneut versuchen.", result.Data.AiSummaryError);
    }

    #endregion

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
        public string ResponseBody { get; set; } = """{ "summary": "ok" }""";
        public Exception? ExceptionToThrow { get; set; }
        public string? LastRequestBody { get; private set; }
        public Uri? LastRequestUri { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            LastRequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);

            if (ExceptionToThrow is not null)
                throw ExceptionToThrow;

            return new HttpResponseMessage(StatusCode)
            {
                Content = new StringContent(ResponseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
