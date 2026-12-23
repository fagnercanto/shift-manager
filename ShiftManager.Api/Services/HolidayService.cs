using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using ShiftManager.Api.DTOs;

namespace ShiftManager.Api.Services;

public class HolidayService : IHolidayService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);

    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private readonly ILogger<HolidayService> _logger;

    public HolidayService(
        HttpClient httpClient,
        IMemoryCache cache,
        ILogger<HolidayService> logger)
    {
        _httpClient = httpClient;
        _cache = cache;
        _logger = logger;
    }

    public async Task<HolidayLookupResultDto> GetPublicHolidaysAsync(
        string countryCode,
        int year,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(countryCode) || year < 1900 || year > 2100)
        {
            return new HolidayLookupResultDto(
                countryCode?.Trim().ToUpperInvariant() ?? string.Empty,
                year,
                IsAvailable: false,
                Holidays: []);
        }

        var normalizedCountry = countryCode.Trim().ToUpperInvariant();
        var cacheKey = $"holidays:{normalizedCountry}:{year}";

        if (_cache.TryGetValue(cacheKey, out IReadOnlyList<HolidayDto>? cachedHolidays)
            && cachedHolidays is not null)
        {
            return new HolidayLookupResultDto(normalizedCountry, year, IsAvailable: true, cachedHolidays);
        }

        try
        {
            var endpoint = $"api/v3/PublicHolidays/{year}/{normalizedCountry}";
            using var response = await _httpClient.GetAsync(endpoint, cancellationToken);

            if (response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound)
            {
                IReadOnlyList<HolidayDto> empty = [];
                _cache.Set(cacheKey, empty, TimeSpan.FromHours(1));
                return new HolidayLookupResultDto(normalizedCountry, year, IsAvailable: true, empty);
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Nager.Date devolvió estado {StatusCode} para {CountryCode}/{Year}.",
                    (int)response.StatusCode,
                    normalizedCountry,
                    year);

                return new HolidayLookupResultDto(normalizedCountry, year, IsAvailable: false, []);
            }

            var holidays = await response.Content.ReadFromJsonAsync<List<HolidayDto>>(JsonOptions, cancellationToken)
                ?? [];

            IReadOnlyList<HolidayDto> result = holidays;
            _cache.Set(cacheKey, result, CacheDuration);

            return new HolidayLookupResultDto(normalizedCountry, year, IsAvailable: true, result);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "Tiempo de espera agotado al consultar Nager.Date para {CountryCode}/{Year}.",
                normalizedCountry,
                year);

            return new HolidayLookupResultDto(normalizedCountry, year, IsAvailable: false, []);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            _logger.LogWarning(
                ex,
                "No se pudo obtener la lista de feriados desde Nager.Date para {CountryCode}/{Year}.",
                normalizedCountry,
                year);

            return new HolidayLookupResultDto(normalizedCountry, year, IsAvailable: false, []);
        }
    }
}