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

        private async Task ResetStateAsync()
        {
            await _client.PostAsync("/api/test/full-reset-for-tests", null);
        }

        [Fact]
        public async Task SharedResource_SequentialRequests_SecondFails()
        {
            await ResetStateAsync();

            var c1 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "User1", Phone = "111" })).Content.ReadFromJsonAsync<Client>();
            var c2 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "User2", Phone = "222" })).Content.ReadFromJsonAsync<Client>();

            var req1 = new Training { ClientId = c1!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };
            var req2 = new Training { ClientId = c2!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };

            var resp1 = await _client.PostAsJsonAsync("/api/trainings/book", req1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);

            var resp2 = await _client.PostAsJsonAsync("/api/trainings/book", req2);
            Assert.Equal(HttpStatusCode.BadRequest, resp2.StatusCode);
        }

        [Fact]
        public async Task Concurrency_Semaphore_PreventsDoubleBooking()
        {
            await ResetStateAsync();

            var c1 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "C1", Phone = "333" })).Content.ReadFromJsonAsync<Client>();
            var c2 = await (await _client.PostAsJsonAsync("/api/clients/register", new Client { Name = "C2", Phone = "444" })).Content.ReadFromJsonAsync<Client>();

            var req1 = new Training { ClientId = c1!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };
            var req2 = new Training { ClientId = c2!.Id, TrainerId = 1, Date = DateTime.Now.AddDays(1) };

            var task1 = _client.PostAsJsonAsync("/api/trainings/book-semaphore", req1);
            var task2 = _client.PostAsJsonAsync("/api/trainings/book-semaphore", req2);
            var results = await Task.WhenAll(task1, task2);

            Assert.Contains(results, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Contains(results, r => r.StatusCode == HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task Transaction_CompositeOperation_SuccessAndCommit()
        {
            await ResetStateAsync();

            var response = await _client.PostAsync("/api/test/transaction-demo?causeError=false", null);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FitnessDbContext>();

            var savedClient = await db.Clients.FirstOrDefaultAsync(c => c.Name == "TransClient");
            var savedPayment = await db.Payments.FirstOrDefaultAsync(p => p.Amount == 5000);

            Assert.NotNull(savedClient);
            Assert.NotNull(savedPayment);
            Assert.Equal(savedClient.Id, savedPayment.ClientId); 
        }

        [Fact]
        public async Task Transaction_Rollback_PreventsPartialChanges()
        {
            await ResetStateAsync();

            using (var scopeInit = _factory.Services.CreateScope())
            {
                var dbInit = scopeInit.ServiceProvider.GetRequiredService<FitnessDbContext>();
                Assert.Equal(0, dbInit.Clients.Count());
            }

            var response = await _client.PostAsync("/api/test/transaction-demo?causeError=true", null);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

            using var scopeCheck = _factory.Services.CreateScope();
            var dbCheck = scopeCheck.ServiceProvider.GetRequiredService<FitnessDbContext>();

            var abortedClient = await dbCheck.Clients.FirstOrDefaultAsync(c => c.Name == "TransClient");
            var abortedPayment = await dbCheck.Payments.FirstOrDefaultAsync(p => p.Amount == 5000);

            Assert.Null(abortedClient);
            Assert.Null(abortedPayment);
        }
    }
}