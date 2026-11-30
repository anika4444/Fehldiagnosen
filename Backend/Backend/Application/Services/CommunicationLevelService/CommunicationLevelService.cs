using Backend.Application.Common.Access;
using Backend.Application.Common.Results;
using Backend.Application.Repositories;
using Backend.Application.Services.CommunicationLevelService.Dto;
using Backend.Domain.Entities;
using System.Text.Json;

namespace Backend.Application.Services.CommunicationLevelService
{
    public class CommunicationLevelService : ICommunicationLevelService
    {
        private readonly IPatientRepository _patientRepository;
        private readonly ICommunicationLevelRepository _levelRepository;
        private readonly List<CommunicationQuestion> _questions;

        public CommunicationLevelService(IPatientRepository patientRepository, ICommunicationLevelRepository levelRepository)
        {
            _patientRepository = patientRepository;
            _levelRepository = levelRepository;

            var filePath = Path.Combine(AppContext.BaseDirectory, "src", "CommunicationLevel", "communication_questions.json");

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException($"Could not find the questions file at: {filePath}");
            }

            var json = File.ReadAllText(filePath);
            _questions = JsonSerializer.Deserialize<List<CommunicationQuestion>>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        }

        public Task<ServiceResult<IEnumerable<CommunicationQuestionResponse>>> GetQuestionsAsync()
        {
            var response = _questions.Select(q => new CommunicationQuestionResponse
            {
                Id = q.Id,
                Text = q.Text,
                Answers = q.Answers.Select(a => new CommunicationAnswerResponse
                {
                    Id = a.Id,
                    Text = a.Text
                }).ToList()
            });

            return Task.FromResult(ServiceResult<IEnumerable<CommunicationQuestionResponse>>.Success(response));
        }


        public async Task<ServiceResult<CommunicationLevelResponse>> CreateAsync(int patientId, CreateCommunicationLevelRequest request, string? userId)
        {
            var access = await _patientRepository.EnsureAccessAsync(patientId, userId);

            if (!access.IsSuccess)
            {
                return access.ToFailure<CommunicationLevelResponse>();
            }

            var patient = access.Data!;

            var points = GetPointsForCompleteAnswers(request.Answers);
            if (!points.IsSuccess)
            {
                return points.ToFailure<CommunicationLevelResponse>();
            }

            // Calculate key (L1, L2, or L3) based on average points
            var levelKey = CalculateLevelKey(points.Data!);

            // Find the corresponding Entity in our Lookup table
            var levelEntity = await _levelRepository.FindByNameAsync(levelKey);
            if (levelEntity == null) return ServiceResult<CommunicationLevelResponse>.Conflict("Database error: Level not defined.");

            // Update the patient's foreign key
            patient.CommunicationLevelId = levelEntity.Id;
            await _patientRepository.UpdateAsync(patient);

            return ServiceResult<CommunicationLevelResponse>.Success(new CommunicationLevelResponse
            {
                Id = levelEntity.Id,
                PatientId = patient.Id,
                LevelName = levelEntity.Name,
                LevelDescription = levelEntity.Description,
                ActionRecommendation = levelEntity.ActionRecommendation
            });
        }

        public async Task<ServiceResult<CommunicationLevelResponse>> GetByPatientIdAsync(int patientId, string? userId)
        {
            var access = await _patientRepository.EnsureAccessAsync(patientId, userId);

            if (!access.IsSuccess)
            {
                return access.ToFailure<CommunicationLevelResponse>();
            }

            var patient = access.Data!;

            var communicationLevel = await _levelRepository.FindByPatientIdAsync(patientId);
            if (communicationLevel == null)
                return ServiceResult<CommunicationLevelResponse>.NotFound("No level assigned.");

            return ServiceResult<CommunicationLevelResponse>.Success(new CommunicationLevelResponse
            {
                Id = communicationLevel.Id,
                PatientId = patient.Id,
                LevelName = communicationLevel.Name,
                LevelDescription = communicationLevel.Description,
                ActionRecommendation = communicationLevel.ActionRecommendation
            });
        }

        // Prüft, dass jede Frage genau einmal mit einer gültigen Antwort beantwortet wurde,
        // und liefert die Punkte der gewählten Antworten.
        private ServiceResult<List<int>> GetPointsForCompleteAnswers(List<SelectedCommunicationAnswer>? answers)
        {
            answers ??= new();

            if (!_questions.Any())
            {
                return ServiceResult<List<int>>.InternalServerError("Es sind keine Fragen zum Kommunikationslevel hinterlegt.");
            }

            if (answers.GroupBy(a => a.QuestionId).Any(g => g.Count() > 1))
            {
                return ServiceResult<List<int>>.Invalid("Jede Frage darf nur einmal beantwortet werden.");
            }

            var points = new List<int>();
            var unanswered = new List<int>();

            foreach (var question in _questions)
            {
                var selected = answers.FirstOrDefault(a => a.QuestionId == question.Id);
                if (selected == null)
                {
                    unanswered.Add(question.Id);
                    continue;
                }

                var answer = question.Answers.FirstOrDefault(a => a.Id == selected.AnswerId);
                if (answer == null)
                {
                    return ServiceResult<List<int>>.Invalid($"Ungültige Antwort für Frage {question.Id}.");
                }

                points.Add(answer.Points);
            }

            if (unanswered.Any())
            {
                return ServiceResult<List<int>>.Invalid($"Bitte beantworten Sie alle Fragen. Offen: {string.Join(", ", unanswered)}.");
            }

            var knownQuestionIds = _questions.Select(q => q.Id).ToHashSet();
            if (answers.Any(a => !knownQuestionIds.Contains(a.QuestionId)))
            {
                return ServiceResult<List<int>>.Invalid("Die Antworten enthalten eine unbekannte Frage.");
            }

            return ServiceResult<List<int>>.Success(points);
        }

        private static string CalculateLevelKey(List<int> points)
        {
            var avg = points.Average();

            return avg <= 1.6 ? "L1" : avg <= 2.3 ? "L2" : "L3";
        }

    }
}