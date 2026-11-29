using Backend.Application.Common.Results;
using Backend.Application.Repositories;
using Backend.Application.Services.DrugInteractionService.Dto;
using GTranslate.Translators;
using Microsoft.Extensions.Caching.Memory;

namespace Backend.Application.Services.DrugInteractionService
{
    public class DrugInteractionService:IDrugInteractionService
    {
        private static readonly TimeSpan TranslationCacheDuration = TimeSpan.FromHours(12);

        private readonly IDrugInteractionRepository _interactionRepository;
        private readonly IMemoryCache _cache;
        private readonly AggregateTranslator _translator = new AggregateTranslator();

        public DrugInteractionService(IDrugInteractionRepository interactionRepository, IMemoryCache cache)
        {
            _interactionRepository = interactionRepository;
            _cache = cache;
        }

        public async Task<ServiceResult<List<InteractionWarningDto>>> CheckInteractionsAsync(string newAtcCode, List<string> existingAtcCodes)
        {
            try
            {
                var warnings = new List<InteractionWarningDto>();

                if (string.IsNullOrWhiteSpace(newAtcCode))
                {
                    return ServiceResult<List<InteractionWarningDto>>.Invalid("Es wurde kein richtiger ATC Code gefunden.");
                }

                if (existingAtcCodes == null || !existingAtcCodes.Any())
                {
                    return ServiceResult<List<InteractionWarningDto>>.Invalid("Es gibt keine existierende Medikamente.");
                }

                var newDrugBankId = await _interactionRepository.GetDrugBankIdByAtcCodeAsync(newAtcCode);
                if (string.IsNullOrEmpty(newDrugBankId))
                {
                    return ServiceResult<List<InteractionWarningDto>>.NotFound("Das neue Medikament konnte nicht gefunden werden.");
                }

                var existingDrugBankIds = await _interactionRepository.GetDrugBankIdsByAtcCodesAsync(existingAtcCodes);
                if (!existingDrugBankIds.Any())
                {
                    return ServiceResult<List<InteractionWarningDto>>.NotFound("Es konnten keine existierende Medikamente gefunden werden.");
                }

                var interactions = await _interactionRepository.GetInteractionsAsync(newDrugBankId, existingDrugBankIds);

                var uniqueInteractions = interactions
                    .GroupBy(i => new { i.TargetName, i.Description })
                    .Select(g => g.First());

                foreach (var interaction in uniqueInteractions)
                {
                    var finalDescription = await TranslateSafeAsync(interaction.Description);
                    warnings.Add(new InteractionWarningDto
                    {
                        InteractingDrug = interaction.TargetName,
                        Description = finalDescription
                    });
                }

                return ServiceResult<List<InteractionWarningDto>>.Success(warnings);
            }
            catch (Exception ex)
            {
                return ServiceResult<List<InteractionWarningDto>>.InternalServerError($"Fehler bei der Wechselwirkungsprüfung: {ex.Message}");
            }
        }

        public async Task<ServiceResult<bool>> ImportDrugDataAsync(string xmlFilePath)
        {
            try
            {
                if (!File.Exists(xmlFilePath))
                {
                    return ServiceResult<bool>.NotFound("Die angegebene XML-Datei wurde nicht gefunden.");
                }

                await Task.Run(async () =>
                {
                    await _interactionRepository.RebuildFromXmlAsync(xmlFilePath);
                });

                return ServiceResult<bool>.Success(true);
            }
            catch (Exception ex)
            {
                return ServiceResult<bool>.InternalServerError($"Fehler beim Importieren der Medikamentendaten: {ex.Message}");
            }
        }

        public async Task<ServiceResult<MedicationRiskDto>> GetAllPatientRisksAsync(List<string> currentAtcCodes)
        {
            try
            {
                if (currentAtcCodes == null || !currentAtcCodes.Any())
                {
                    return ServiceResult<MedicationRiskDto>.Success(new MedicationRiskDto());
                }

                var resultDto = new MedicationRiskDto();

                var drugBankIds = await _interactionRepository.GetDrugBankIdsByAtcCodesAsync(currentAtcCodes);
                if (!drugBankIds.Any())
                {
                    return ServiceResult<MedicationRiskDto>.Success(resultDto);
                }

                var interactions = await _interactionRepository.GetInteractionsAmongAsync(drugBankIds);

                var uniqueInteractions = interactions
                    .GroupBy(i => new { i.TargetName, i.Description })
                    .Select(g => g.First());

                foreach (var interaction in uniqueInteractions)
                {
                    var translatedDesc = await TranslateSafeAsync(interaction.Description);
                    resultDto.Interactions.Add($"[WECHSELWIRKUNG] mit {interaction.TargetName}: {translatedDesc}");
                }

                var drugDetails = await _interactionRepository.GetDrugDetailsAsync(drugBankIds);

                foreach (var detail in drugDetails)
                {
                    var combinedInfo = new System.Text.StringBuilder();

                    if (!string.IsNullOrWhiteSpace(detail.Toxicity))
                    {
                        var translatedTox = await TranslateSafeAsync(detail.Toxicity);
                        combinedInfo.AppendLine($"Toxizität/Nebenwirkungen: {translatedTox}");
                    }

                    if (!string.IsNullOrWhiteSpace(detail.Pharmacodynamics))
                    {
                        var translatedPharma = await TranslateSafeAsync(detail.Pharmacodynamics);
                        combinedInfo.AppendLine($"Warnhinweise: {translatedPharma}");
                    }

                    if (combinedInfo.Length > 0)
                    {
                        resultDto.SideEffects.Add($"[INFOS FÜR MEDIKAMENT {detail.DrugBankId}]:\n{combinedInfo.ToString().Trim()}");
                    }
                }

                return ServiceResult<MedicationRiskDto>.Success(resultDto);
            }
            catch (Exception ex)
            {
                return ServiceResult<MedicationRiskDto>.InternalServerError($"Fehler beim Abrufen der Risiken: {ex.Message}");
            }
        }

        public async Task<VerifiedDrugDataDto> GetVerifiedDrugDataAsync(IEnumerable<string?> atcCodes)
        {
            var result = new VerifiedDrugDataDto();

            var distinctAtcCodes = atcCodes
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (distinctAtcCodes.Count == 0)
            {
                return result;
            }

            try
            {
                var drugBankIdByAtcCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var atcCode in distinctAtcCodes)
                {
                    var drugBankId = await _interactionRepository.GetDrugBankIdByAtcCodeAsync(atcCode);
                    if (!string.IsNullOrEmpty(drugBankId))
                    {
                        drugBankIdByAtcCode[atcCode] = drugBankId;
                    }
                }

                if (drugBankIdByAtcCode.Count == 0)
                {
                    return result;
                }

                var drugBankIds = drugBankIdByAtcCode.Values.Distinct().ToList();
                var detailsByDrugBankId = (await _interactionRepository.GetDrugDetailsAsync(drugBankIds))
                    .GroupBy(d => d.DrugBankId)
                    .ToDictionary(g => g.Key, g => g.First());

                foreach (var (atcCode, drugBankId) in drugBankIdByAtcCode)
                {
                    if (detailsByDrugBankId.TryGetValue(drugBankId, out var detail) && !string.IsNullOrWhiteSpace(detail.Toxicity))
                    {
                        result.SideEffectsByAtcCode[atcCode] = await TranslateSafeAsync(detail.Toxicity);
                    }
                }

                var interactions = await _interactionRepository.GetInteractionsAmongAsync(drugBankIds);
                foreach (var interaction in interactions.GroupBy(i => new { i.TargetName, i.Description }).Select(g => g.First()))
                {
                    var translatedDescription = await TranslateSafeAsync(interaction.Description);
                    result.Interactions.Add($"Wechselwirkung mit {interaction.TargetName}: {translatedDescription}");
                }
            }
            catch
            {
                // Ohne geprüfte Daten darf die KI keine Angaben machen; sie meldet dann "keine geprüften Angaben"
                return new VerifiedDrugDataDto();
            }

            return result;
        }

        private async Task<string> TranslateSafeAsync(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            var cacheKey = $"translation:en-de:{text}";
            if (_cache.TryGetValue(cacheKey, out string? cached) && cached != null)
            {
                return cached;
            }

            try
            {
                var translationResult = await _translator.TranslateAsync(text, "de", "en");
                // Nur erfolgreiche Übersetzungen cachen, damit nach einem Fehler erneut versucht wird
                _cache.Set(cacheKey, translationResult.Translation, new MemoryCacheEntryOptions
                {
                    SlidingExpiration = TranslationCacheDuration
                });
                return translationResult.Translation;
            }
            catch
            {
                return text;
            }
        }
    }
}
