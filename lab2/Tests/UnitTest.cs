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
        public async Task SingleClient_NormalProcessing_ReturnsOk()
        {
            await ResetServerStateAsync();
            var clientData = new Client { Name = "Иван", Phone = "111" };
            var regResponse = await _client.PostAsJsonAsync("/api/clients/register", clientData);
            var createdClient = await regResponse.Content.ReadFromJsonAsync<Client>();

            var training = new Training { ClientId = createdClient!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };

            var response = await _client.PostAsJsonAsync("/api/trainings/book", training);
            var state = await _client.GetFromJsonAsync<ServerState>("/api/test/state");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.NotNull(state);
            Assert.Equal(0, state.AvailablePlaces);
            Assert.Equal(1, state.TrainingsCount); 
        }

        [Fact]
        public async Task TwoClientsSequential_SecondGetsNoPlaces()
        {
            await ResetServerStateAsync();

            var c1 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "T1", Phone = "1" })).Content.ReadFromJsonAsync<Client>();
            var c2 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "T2", Phone = "2" })).Content.ReadFromJsonAsync<Client>();

            var req1 = new Training { ClientId = c1!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };
            var req2 = new Training { ClientId = c2!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };

            var resp1 = await _client.PostAsJsonAsync("/api/trainings/book", req1);
            var resp2 = await _client.PostAsJsonAsync("/api/trainings/book", req2);

            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);       
            Assert.Equal(HttpStatusCode.BadRequest, resp2.StatusCode); 
        }

        [Fact]
        public async Task ParallelProcessing_TimeIsLessThan15Seconds()
        {
            await ResetServerStateAsync();
            var c1 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "P1", Phone = "3" })).Content.ReadFromJsonAsync<Client>();
            var c2 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "P2", Phone = "4" })).Content.ReadFromJsonAsync<Client>();

            var req1 = new Training { ClientId = c1!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };
            var req2 = new Training { ClientId = c2!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };

            var stopwatch = Stopwatch.StartNew();

            var task1 = _client.PostAsJsonAsync("/api/trainings/book", req1);
            var task2 = _client.PostAsJsonAsync("/api/trainings/book", req2);

            await Task.WhenAll(task1, task2);
            stopwatch.Stop();

            Assert.True(stopwatch.Elapsed.TotalSeconds < 15,
                $"Сервер работает не параллельно! Затраченное время: {stopwatch.Elapsed.TotalSeconds:F2} сек.");
        }

        [Fact]
        public async Task RaceCondition_AnalyzeSharedResourceState()
        {
            await ResetServerStateAsync(); 
            var c1 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "R1", Phone = "5" })).Content.ReadFromJsonAsync<Client>();
            var c2 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "R2", Phone = "6" })).Content.ReadFromJsonAsync<Client>();

            var req1 = new Training { ClientId = c1!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };
            var req2 = new Training { ClientId = c2!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };

            var task1 = _client.PostAsJsonAsync("/api/trainings/book", req1);
            var task2 = _client.PostAsJsonAsync("/api/trainings/book", req2);

            var results = await Task.WhenAll(task1, task2);

            var finalState = await _client.GetFromJsonAsync<ServerState>("/api/test/state");

            Assert.Equal(HttpStatusCode.OK, results[0].StatusCode);
            Assert.Equal(HttpStatusCode.OK, results[1].StatusCode);

            Assert.NotNull(finalState);
            Assert.Equal(2, finalState.TrainingsCount);      
            Assert.Equal(-1, finalState.AvailablePlaces);    
        }

        private class ServerState
        {
            public int AvailablePlaces { get; set; }
            public int TrainingsCount { get; set; }
            public int EntityIdCounter { get; set; }
        }
    }
}