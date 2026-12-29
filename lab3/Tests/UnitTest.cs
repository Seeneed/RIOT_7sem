using Xunit;
using Shared.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Net.Http.Json;
using System.Diagnostics;

namespace Tests
{
    public class FitnessApiTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient _client;

        public FitnessApiTests(WebApplicationFactory<Program> factory)
        {
            _client = factory.CreateClient();
        }

        private async Task ResetServerStateAsync()
        {
            await _client.PostAsync("/api/test/full-reset-for-tests", null);
        }

        [Fact]
        public async Task RaceCondition_Unsynchronized_AllowsDoubleBooking()
        {
            await ResetServerStateAsync();

            var c1 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "R1", Phone = "1" })).Content.ReadFromJsonAsync<Client>();
            var c2 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "R2", Phone = "2" })).Content.ReadFromJsonAsync<Client>();

            var req1 = new Training { ClientId = c1!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };
            var req2 = new Training { ClientId = c2!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };

            var task1 = _client.PostAsJsonAsync("/api/trainings/book", req1);
            var task2 = _client.PostAsJsonAsync("/api/trainings/book", req2);
            var results = await Task.WhenAll(task1, task2);

            Assert.Equal(HttpStatusCode.OK, results[0].StatusCode);
            Assert.Equal(HttpStatusCode.OK, results[1].StatusCode);
        }

        [Fact]
        public async Task Synchronization_Lock_PreventsRaceCondition()
        {
            await ResetServerStateAsync();

            var c1 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "L1", Phone = "3" })).Content.ReadFromJsonAsync<Client>();
            var c2 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "L2", Phone = "4" })).Content.ReadFromJsonAsync<Client>();

            var req1 = new Training { ClientId = c1!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };
            var req2 = new Training { ClientId = c2!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };

            var task1 = _client.PostAsJsonAsync("/api/trainings/book-locked", req1);
            var task2 = _client.PostAsJsonAsync("/api/trainings/book-locked", req2);
            var results = await Task.WhenAll(task1, task2);

            Assert.Contains(results, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Contains(results, r => r.StatusCode == HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task Synchronization_Semaphore_PreventsRaceCondition()
        {
            await ResetServerStateAsync();

            var c1 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "S1", Phone = "5" })).Content.ReadFromJsonAsync<Client>();
            var c2 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "S2", Phone = "6" })).Content.ReadFromJsonAsync<Client>();

            var req1 = new Training { ClientId = c1!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };
            var req2 = new Training { ClientId = c2!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };

            var task1 = _client.PostAsJsonAsync("/api/trainings/book-semaphore", req1);
            var task2 = _client.PostAsJsonAsync("/api/trainings/book-semaphore", req2);
            var results = await Task.WhenAll(task1, task2);

            Assert.Contains(results, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Contains(results, r => r.StatusCode == HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task TimeSync_ReturnsValidUtcTime()
        {
            var stopwatch = Stopwatch.StartNew();

            var response = await _client.GetFromJsonAsync<TimeResponse>("/api/time");

            stopwatch.Stop();

            Assert.NotNull(response);

            var timeDifference = Math.Abs((response.ServerTime - DateTime.UtcNow).TotalSeconds);

            Assert.True(timeDifference < 1.0, $"Время сервера рассинхронизировано. Разница: {timeDifference} сек.");

            Assert.True(stopwatch.Elapsed.TotalSeconds >= 3.5, "Запрос выполнился слишком быстро, задержка сервера не сработала.");
        }
    }
}