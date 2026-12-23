using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using ShiftManager.Api.Services;

namespace ShiftManager.Tests;

public class HolidayServiceTests
{
    private static (HolidayService Service, StubHttpMessageHandler Handler) CreateSut(
        Func<HttpRequestMessage, int, HttpResponseMessage> responder)
    {
        var handler = new StubHttpMessageHandler(responder);
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://date.nager.at/")
        };
        var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new HolidayService(httpClient, cache, NullLogger<HolidayService>.Instance);

        return (service, handler);
    }

    [Fact]
    public async Task GetPublicHolidaysAsync_ValidResponse_ReturnsHolidaysAndUsesCache()
    {
        const string json = """
            [
              { "date": "2027-01-01", "localName": "Año Nuevo", "name": "New Year's Day", "countryCode": "ES" },
              { "date": "2027-12-25", "localName": "Navidad", "name": "Christmas Day", "countryCode": "ES" }
            ]
            """;

        var (service, handler) = CreateSut((_, _) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        var first = await service.GetPublicHolidaysAsync(" es ", 2027);
        var second = await service.GetPublicHolidaysAsync("ES", 2027);

        Assert.True(first.IsAvailable);
        Assert.Equal("ES", first.CountryCode);
        Assert.Equal(2, first.Holidays.Count);
        Assert.Equal(new DateOnly(2027, 1, 1), first.Holidays[0].Date);
        Assert.Equal("Año Nuevo", first.Holidays[0].LocalName);

        Assert.True(second.IsAvailable);
        Assert.Equal(2, second.Holidays.Count);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal("/api/v3/PublicHolidays/2027/ES", handler.LastRequestUri?.AbsolutePath);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task GetPublicHolidaysAsync_EmptyOrNotFound_ReturnsAvailableEmptyAndCaches(HttpStatusCode statusCode)
    {
        var (service, handler) = CreateSut((_, _) => new HttpResponseMessage(statusCode));

        var first = await service.GetPublicHolidaysAsync("XX", 2027);
        var second = await service.GetPublicHolidaysAsync("XX", 2027);

        Assert.True(first.IsAvailable);
        Assert.Empty(first.Holidays);
        Assert.True(second.IsAvailable);
        Assert.Empty(second.Holidays);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task GetPublicHolidaysAsync_ServerError_DegradesGracefullyWithoutCachingFailure()
    {
        const string json = """
            [
              { "date": "2027-01-01", "localName": "Año Nuevo", "name": "New Year's Day", "countryCode": "ES" }
            ]
            """;

        var (service, handler) = CreateSut((_, call) => call == 1
            ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });

        var failed = await service.GetPublicHolidaysAsync("ES", 2027);
        var recovered = await service.GetPublicHolidaysAsync("ES", 2027);

        Assert.False(failed.IsAvailable);
        Assert.Empty(failed.Holidays);

        Assert.True(recovered.IsAvailable);
        Assert.Single(recovered.Holidays);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task GetPublicHolidaysAsync_Timeout_DegradesGracefully()
    {
        var (service, handler) = CreateSut((_, _) =>
            throw new TaskCanceledException("The request timed out."));

        var result = await service.GetPublicHolidaysAsync("ES", 2027);

        Assert.False(result.IsAvailable);
        Assert.Empty(result.Holidays);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task GetPublicHolidaysAsync_NetworkError_DegradesGracefully()
    {
        var (service, handler) = CreateSut((_, _) =>
            throw new HttpRequestException("Simulated DNS failure."));

        var result = await service.GetPublicHolidaysAsync("BR", 2027);

        Assert.False(result.IsAvailable);
        Assert.Empty(result.Holidays);
        Assert.Equal(1, handler.CallCount);
    }

    [Theory]
    [InlineData("", 2027)]
    [InlineData("   ", 2027)]
    [InlineData("ES", 1899)]
    [InlineData("ES", 2101)]
    public async Task GetPublicHolidaysAsync_InvalidInputs_ReturnsUnavailableWithoutHttpCall(
        string countryCode,
        int year)
    {
        var (service, handler) = CreateSut((_, _) => new HttpResponseMessage(HttpStatusCode.OK));

        var result = await service.GetPublicHolidaysAsync(countryCode, year);

        Assert.False(result.IsAvailable);
        Assert.Empty(result.Holidays);
        Assert.Equal(0, handler.CallCount);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, HttpResponseMessage> _responder;

        public int CallCount { get; private set; }
        public Uri? LastRequestUri { get; private set; }

        public StubHttpMessageHandler(Func<HttpRequestMessage, int, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequestUri = request.RequestUri;
            return Task.FromResult(_responder(request, CallCount));
        }
    }
}