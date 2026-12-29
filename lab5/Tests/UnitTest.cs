using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shared.Models;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Xunit;

namespace Tests
{
    public class FitnessApiTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient _client;
        private readonly WebApplicationFactory<Program> _factory;

        public FitnessApiTests(WebApplicationFactory<Program> factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        private async Task ResetEnvironmentAsync()
        {
            await _client.PostAsync("/api/test/full-reset-for-tests", null);
        }

        [Fact]
        public async Task InitialState_PrimaryAndReplica_AreCreatedAndMatch()
        {
            await ResetEnvironmentAsync();

            using var scope = _factory.Services.CreateScope();
            var primaryDb = scope.ServiceProvider.GetRequiredService<FitnessDbContext>();
            var replicaDb = scope.ServiceProvider.GetRequiredService<FitnessReplicaDbContext>();

            var primaryTrainer = await primaryDb.Trainers.FirstOrDefaultAsync();
            var replicaTrainer = await replicaDb.Trainers.FirstOrDefaultAsync();
            var primaryResource = await primaryDb.Resources.FirstOrDefaultAsync();
            var replicaResource = await replicaDb.Resources.FirstOrDefaultAsync();

            Assert.NotNull(primaryTrainer);
            Assert.NotNull(replicaTrainer);
            Assert.Equal(primaryTrainer.Name, replicaTrainer.Name);

            Assert.NotNull(primaryResource);
            Assert.NotNull(replicaResource);
            Assert.Equal(primaryResource.AvailablePlaces, replicaResource.AvailablePlaces);
        }

        [Fact]
        public async Task Replication_DataChanges_ArePropagatedToReplica()
        {
            await ResetEnvironmentAsync();

            var newClient = new Client { Name = "ReplicaTestClient", Phone = "+79998887766" };
            var response = await _client.PostAsJsonAsync("/api/clients/register", newClient);
            response.EnsureSuccessStatusCode();

            using var scope = _factory.Services.CreateScope();
            var primaryDb = scope.ServiceProvider.GetRequiredService<FitnessDbContext>();
            var replicaDb = scope.ServiceProvider.GetRequiredService<FitnessReplicaDbContext>();

            var inPrimary = await primaryDb.Clients.AnyAsync(c => c.Phone == "+79998887766");
            var inReplica = await replicaDb.Clients.AnyAsync(c => c.Phone == "+79998887766");

            Assert.True(inPrimary, "Данные не записаны в Primary");
            Assert.True(inReplica, "Данные не реплицированы в Replica");
        }

        [Fact]
        public async Task Failover_PrimaryDown_WritesToReplicaSuccessfully()
        {
            await ResetEnvironmentAsync();

            var crashResponse = await _client.PostAsync("/api/test/failover/simulate-crash", null);
            crashResponse.EnsureSuccessStatusCode();

            var failoverClient = new Client { Name = "FailoverClient", Phone = "+71112223344" };
            var response = await _client.PostAsJsonAsync("/api/clients/register", failoverClient);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            using var scope = _factory.Services.CreateScope();
            var replicaDb = scope.ServiceProvider.GetRequiredService<FitnessReplicaDbContext>();
            var savedInReplica = await replicaDb.Clients.AnyAsync(c => c.Phone == "+71112223344");

            Assert.True(savedInReplica, "После Failover данные не были записаны в Replica");
        }

        [Fact]
        public async Task Recovery_PrimaryRestored_DataSynchronizedAndMatches()
        {
            await ResetEnvironmentAsync();

            await _client.PostAsync("/api/test/failover/simulate-crash", null);
            var outageClient = new Client { Name = "OutageClient", Phone = "+75554443322" };
            await _client.PostAsJsonAsync("/api/clients/register", outageClient);

            var recoverResponse = await _client.PostAsync("/api/test/failover/recover", null);
            recoverResponse.EnsureSuccessStatusCode();

            using var scope = _factory.Services.CreateScope();
            var primaryDb = scope.ServiceProvider.GetRequiredService<FitnessDbContext>();
            var replicaDb = scope.ServiceProvider.GetRequiredService<FitnessReplicaDbContext>();

            var syncedInPrimary = await primaryDb.Clients.FirstOrDefaultAsync(c => c.Phone == "+75554443322");
            var inReplica = await replicaDb.Clients.FirstOrDefaultAsync(c => c.Phone == "+75554443322");

            Assert.NotNull(syncedInPrimary);
            Assert.Equal("OutageClient", syncedInPrimary.Name);
            Assert.NotNull(inReplica);
            Assert.Equal(syncedInPrimary.Name, inReplica.Name);
        }
    }
}