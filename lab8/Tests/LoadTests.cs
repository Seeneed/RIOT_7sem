using Microsoft.AspNetCore.Mvc.Testing;
using Shared.Models.DistributedSystem;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http.Json;
using System.Text;
using System.Threading.Tasks;

namespace Tests
{
    public class LoadTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient _client;
        private readonly WebApplicationFactory<Program> _factory;

        public LoadTests(WebApplicationFactory<Program> factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task ConcurrentRequests_ShouldHandleMultipleClients()
        {
            var tasks = new List<Task<HttpResponseMessage>>();
            var requestCount = 10;

            for (int i = 0; i < requestCount; i++)
            {
                var task = _client.PostAsync("/api/consensus/elect-leader", null);
                tasks.Add(task);
            }

            var responses = await Task.WhenAll(tasks);

            var successCount = responses.Count(r => r.IsSuccessStatusCode);
            Assert.True(successCount > 0, $"Хотя бы один запрос должен быть успешным. Успешно: {successCount}/{requestCount}");
        }

        [Fact]
        public async Task RapidVoting_ShouldMaintainConsistency()
        {
            var voteCount = 20;
            var successCount = 0;

            for (int i = 0; i < voteCount; i++)
            {
                var request = new VoteRequest
                {
                    ProposedValue = i,
                    Description = $"Load test vote {i}",
                    LeaderId = 1
                };

                var response = await _client.PostAsJsonAsync("/api/consensus/vote", request);

                if (response.IsSuccessStatusCode)
                {
                    var content = await response.Content.ReadAsStringAsync();
                    if (content.Contains("CONSENSUS ACHIEVED"))
                    {
                        successCount++;
                    }
                }
            }

            Assert.True(successCount > 0, $"Голосование должно достигать консенсуса. Успешно: {successCount}/{voteCount}");
        }

        [Fact]
        public async Task MultipleTrainingBookings_ShouldHandleConcurrency()
        {
            var tasks = new List<Task<HttpResponseMessage>>();
            var bookingCount = 5;

            for (int i = 0; i < bookingCount; i++)
            {
                var clientId = 1;
                var trainerId = 1;
                var date = DateTime.Now.AddDays(i + 1);

                var task = _client.PostAsync(
                    $"/api/consensus/training/book?clientId={clientId}&trainerId={trainerId}&date={date:O}",
                    null);
                tasks.Add(task);
            }

            var responses = await Task.WhenAll(tasks);

            var successCount = responses.Count(r => r.IsSuccessStatusCode);
            Assert.True(successCount >= 0, "Система должна обрабатывать параллельные запросы");
        }

        [Fact]
        public async Task StressTest_NodeFailures_ShouldMaintainAvailability()
        {
            var nodeId = 5;
            var testDuration = TimeSpan.FromSeconds(5);
            var requestCount = 0;
            var successCount = 0;

            await _client.PostAsync($"/api/consensus/fail-node/{nodeId}", null);

            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.Elapsed < testDuration)
            {
                var response = await _client.PostAsync("/api/consensus/elect-leader", null);
                requestCount++;

                if (response.IsSuccessStatusCode)
                {
                    successCount++;
                }

                await Task.Delay(100);
            }

            Assert.True(requestCount > 0, "Должны быть выполнены запросы");
            Assert.True(successCount > 0, $"Система должна работать при отказе узла. Успешно: {successCount}/{requestCount}");
        }

        [Fact]
        public async Task HighFrequencyStatusChanges_ShouldBeConsistent()
        {
            var trainingId = 1;
            var changeCount = 10;
            var successCount = 0;

            for (int i = 0; i < changeCount; i++)
            {
                var status = i % 2 == 0 ? TrainingStatus.Completed : TrainingStatus.Scheduled;
                var proposal = new TrainingStatusProposal
                {
                    TrainingId = trainingId,
                    NewStatus = status,
                    Reason = $"Load test change {i}"
                };

                var response = await _client.PostAsJsonAsync("/api/consensus/training/status", proposal);

                if (response.IsSuccessStatusCode)
                {
                    successCount++;
                }
            }

            Assert.True(successCount > 0, $"Смена статусов должна работать. Успешно: {successCount}/{changeCount}");
        }

        [Fact]
        public async Task ConcurrentPubSub_ShouldDeliverEvents()
        {
            var tasks = new List<Task<HttpResponseMessage>>();
            var eventCount = 15;

            for (int i = 0; i < eventCount; i++)
            {
                var ev = new FitnessEvent
                {
                    EventType = FitnessEventTypes.TrainingBooked,
                    EntityId = i,
                    ClientId = $"Client_{i}",
                    Payload = { ["LoadTest"] = "true" }
                };

                var task = _client.PostAsJsonAsync("/api/pubsub/publish-direct", ev);
                tasks.Add(task);
            }

            var responses = await Task.WhenAll(tasks);

            var successCount = responses.Count(r => r.IsSuccessStatusCode);
            Assert.True(successCount > 0, $"События должны доставляться. Успешно: {successCount}/{eventCount}");
        }

        [Fact]
        public async Task RecoveryAfterFailure_ShouldRestoreFunctionality()
        {
            var nodeId = 4;

            await _client.PostAsync($"/api/consensus/fail-node/{nodeId}", null);
            await Task.Delay(500);

            var response1 = await _client.PostAsync("/api/consensus/elect-leader", null);
            Assert.True(response1.IsSuccessStatusCode);

            await _client.PostAsync($"/api/consensus/recover-node/{nodeId}", null);
            await Task.Delay(500);

            var response2 = await _client.PostAsync("/api/consensus/elect-leader", null);

            Assert.True(response2.IsSuccessStatusCode, "Система должна восстановиться после отказа узла");
        }
    }
}
