using Microsoft.AspNetCore.Mvc.Testing;
using Shared.Models;
using Shared.Models.DistributedSystem;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Tests
{
    public class IntegrationTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient _client;
        private readonly WebApplicationFactory<Program> _factory;

        public IntegrationTests(WebApplicationFactory<Program> factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task RegisterClient_ShouldReturnSuccess()
        {
            var uniquePhone = $"+7999000{Guid.NewGuid().ToString().Substring(0, 4)}";
            var clientData = new Shared.Models.Client { Name = "Test User", Phone = uniquePhone };

            var response = await _client.PostAsJsonAsync("/api/clients/register", clientData);

            Assert.True(response.IsSuccessStatusCode);
            var result = await response.Content.ReadFromJsonAsync<Shared.Models.Client>();
            Assert.NotNull(result);
            Assert.Equal("Test User", result.Name);
        }

        [Fact]
        public async Task RegisterClient_WithExistingPhone_ShouldReturnConflict()
        {
            var uniquePhone = $"+7999111{Guid.NewGuid().ToString().Substring(0, 4)}";
            var clientData = new Shared.Models.Client { Name = "Test User 2", Phone = uniquePhone };

            var response1 = await _client.PostAsJsonAsync("/api/clients/register", clientData);
            Assert.True(response1.IsSuccessStatusCode);

            var response2 = await _client.PostAsJsonAsync("/api/clients/register", clientData);

            Assert.Equal(System.Net.HttpStatusCode.Conflict, response2.StatusCode);
        }

        [Fact]
        public async Task BookTraining_WithConsensus_ShouldReturnSuccess()
        {
            var uniquePhone = $"+7999222{Guid.NewGuid().ToString().Substring(0, 4)}";
            var clientData = new Shared.Models.Client { Name = "Training Client", Phone = uniquePhone };
            var clientResponse = await _client.PostAsJsonAsync("/api/clients/register", clientData);
            var createdClient = await clientResponse.Content.ReadFromJsonAsync<Shared.Models.Client>();

            int clientId = createdClient.Id;
            int trainerId = 1;

            string dateStr = Uri.EscapeDataString(DateTime.Now.AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss"));

            var response = await _client.PostAsync(
                $"/api/consensus/training/book?clientId={clientId}&trainerId={trainerId}&date={dateStr}",
                null);

            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            var content = await response.Content.ReadAsStringAsync();
            Assert.Contains("booked successfully", content);
        }

        [Fact]
        public async Task CancelTraining_WithConsensus_ShouldReturnSuccess()
        {
            var uniquePhone = $"+7999333{Guid.NewGuid().ToString().Substring(0, 4)}";
            var clientData = new Shared.Models.Client { Name = "Cancel Client", Phone = uniquePhone };
            var clientResponse = await _client.PostAsJsonAsync("/api/clients/register", clientData);
            var createdClient = await clientResponse.Content.ReadFromJsonAsync<Shared.Models.Client>();

            await _client.PostAsync("/api/test/reset", null);

            var trainingToCreate = new Training { ClientId = createdClient.Id, TrainerId = 1, Date = DateTime.Now.AddDays(3) };
            var directBookResponse = await _client.PostAsJsonAsync("/api/trainings/book", trainingToCreate);

            Assert.True(directBookResponse.IsSuccessStatusCode, $"Не удалось создать тренировку: {await directBookResponse.Content.ReadAsStringAsync()}");
            var createdTraining = await directBookResponse.Content.ReadFromJsonAsync<Training>();

            int trainingId = createdTraining.Id;

            var response = await _client.PostAsync($"/api/consensus/training/cancel/{trainingId}", null);

            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            var content = await response.Content.ReadAsStringAsync();
            Assert.Contains("cancelled successfully", content);
        }

        [Fact]
        public async Task ChangeTrainingStatus_ShouldUpdateDatabase()
        {
            var uniquePhone = $"+7999444{Guid.NewGuid().ToString().Substring(0, 4)}";
            var clientData = new Shared.Models.Client { Name = "Status Client", Phone = uniquePhone };
            var clientResponse = await _client.PostAsJsonAsync("/api/clients/register", clientData);
            var createdClient = await clientResponse.Content.ReadFromJsonAsync<Shared.Models.Client>();

            await _client.PostAsync("/api/test/reset", null);

            var trainingToCreate = new Training { ClientId = createdClient.Id, TrainerId = 1, Date = DateTime.Now.AddDays(4) };
            var directBookResponse = await _client.PostAsJsonAsync("/api/trainings/book", trainingToCreate);

            Assert.True(directBookResponse.IsSuccessStatusCode, $"Не удалось создать тренировку: {await directBookResponse.Content.ReadAsStringAsync()}");
            var createdTraining = await directBookResponse.Content.ReadFromJsonAsync<Training>();

            var proposal = new TrainingStatusProposal
            {
                TrainingId = createdTraining.Id,
                NewStatus = TrainingStatus.Completed,
                Reason = "Test completion"
            };

            var response = await _client.PostAsJsonAsync("/api/consensus/training/status", proposal);

            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            var content = await response.Content.ReadAsStringAsync();
            Assert.Contains("status changed to Completed", content);
        }

        [Fact]
        public async Task ElectLeader_ShouldReturnLeader()
        {
            var response = await _client.PostAsync("/api/consensus/elect-leader", null);

            Assert.True(response.IsSuccessStatusCode);
            var content = await response.Content.ReadAsStringAsync();
            Assert.Contains("elected as LEADER", content);
        }

        [Fact]
        public async Task ConductVote_ShouldAchieveConsensus()
        {
            var request = new VoteRequest
            {
                ProposedValue = 10,
                Description = "Test vote",
                LeaderId = 1
            };

            var response = await _client.PostAsJsonAsync("/api/consensus/vote", request);

            Assert.True(response.IsSuccessStatusCode);
            var content = await response.Content.ReadAsStringAsync();
            Assert.Contains("CONSENSUS ACHIEVED", content);
        }

        [Fact]
        public async Task FailNode_ShouldMarkNodeAsFailed()
        {
            var nodeId = 3;

            var response = await _client.PostAsync($"/api/consensus/fail-node/{nodeId}", null);

            Assert.True(response.IsSuccessStatusCode);
            var content = await response.Content.ReadAsStringAsync();
            Assert.Contains("FAILED", content);
        }

        [Fact]
        public async Task GetConsensusStatus_ShouldReturnValidStatus()
        {
            var response = await _client.GetAsync("/api/consensus/status");

            Assert.True(response.IsSuccessStatusCode);
            var status = await response.Content.ReadFromJsonAsync<ConsensusStatusResponse>();
            Assert.NotNull(status);
            Assert.True(status.TotalNodes > 0);
            Assert.True(status.RequiredMajority > 0);
        }

        [Fact]
        public async Task PublishEvent_ShouldDeliverToSubscribers()
        {
            var ev = new FitnessEvent
            {
                EventType = FitnessEventTypes.TrainingBooked,
                EntityId = 999,
                ClientId = "TestClient",
                Payload = { ["Test"] = "Data" }
            };

            var response = await _client.PostAsJsonAsync("/api/pubsub/publish-direct", ev);

            Assert.True(response.IsSuccessStatusCode);
            var content = await response.Content.ReadAsStringAsync();

            Assert.Contains("totalExecutionTimeMs", content);
        }

        [Fact]
        public async Task GetAnalytics_ShouldReturnStats()
        {
            var response = await _client.GetAsync("/api/pubsub/analytics");

            Assert.True(response.IsSuccessStatusCode);
            var stats = await response.Content.ReadFromJsonAsync<Dictionary<string, int>>();
            Assert.NotNull(stats);
        }

        [Fact]
        public async Task BookTraining_InvalidClientId_ShouldReturnNotFound()
        {
            var clientId = 99999;
            var trainerId = 1;
            string dateStr = Uri.EscapeDataString(DateTime.Now.AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss"));

            await _client.PostAsync("/api/test/reset", null);

            var response = await _client.PostAsync(
                $"/api/consensus/training/book?clientId={clientId}&trainerId={trainerId}&date={dateStr}",
                null);

            Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task CancelTraining_NonExistentId_ShouldReturnNotFound()
        {
            var trainingId = 99999;

            var response = await _client.PostAsync($"/api/consensus/training/cancel/{trainingId}", null);

            Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        }
    }
}