using Xunit; 
using Shared.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Net.Http.Json;

namespace Tests
{
    public class FitnessApiTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient _client;

        public FitnessApiTests(WebApplicationFactory<Program> factory)
        {
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task RegisterClient_WithValidData_ReturnsOk()
        {
            var newClient = new Client { Name = "Тестовый Клиент", Phone = "+79991234567" };

            var response = await _client.PostAsJsonAsync("/api/clients/register", newClient);

            response.EnsureSuccessStatusCode();
            var createdClient = await response.Content.ReadFromJsonAsync<Client>();

            Assert.NotNull(createdClient);
            Assert.True(createdClient.Id > 0);
        }

        [Fact]
        public async Task UnknownOperation_ReturnsNotFound()
        {
            var response = await _client.GetAsync("/api/clients/unknown-operation");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        [Fact]
        public async Task RegisterClient_WithEmptyName_ReturnsBadRequest()
        {
            var badClient = new Client { Name = "", Phone = "+79991234567" };

            var response = await _client.PostAsJsonAsync("/api/clients/register", badClient);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();

            Assert.NotNull(error);
            Assert.Contains("не могут быть пустыми", error.Message);
        }

        [Fact]
        public async Task NetworkError_ServerDown_ThrowsHttpRequestException()
        {
            var deadClient = new HttpClient { BaseAddress = new Uri("http://localhost:55555") };
            var dummyData = new Client { Name = "Тест", Phone = "+79990000000" };

            await Assert.ThrowsAsync<HttpRequestException>(() =>
                deadClient.PostAsJsonAsync("/api/clients/register", dummyData)
            );
        }
    }
}