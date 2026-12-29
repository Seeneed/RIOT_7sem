using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Shared.Models;

namespace Tests
{
    public class KubernetesIntegrationTests : IDisposable
    {
        private readonly HttpClient _client;

        public KubernetesIntegrationTests()
        {
            _client = new HttpClient
            {
                BaseAddress = new Uri(Environment.GetEnvironmentVariable("FITNESS_API_URL") ?? "http://localhost:5001"),
                Timeout = TimeSpan.FromSeconds(30)
            };
        }

        [Fact]
        public async Task KubernetesDeployment_ShouldBeAccessible()
        {
            var response = await _client.GetAsync("/api/consensus/status");
            Assert.True(response.IsSuccessStatusCode, $"Ожидался успех, но получен статус: {response.StatusCode}");
        }

        [Fact]
        public async Task KubernetesDeployment_ShouldHandleClientRegistration()
        {
            var uniquePhone = $"+7999K8S{Guid.NewGuid().ToString().Substring(0, 4)}";
            var clientData = new Client { Name = "K8S Test User", Phone = uniquePhone };

            var response = await _client.PostAsJsonAsync("/api/clients/register", clientData);
            Assert.True(response.IsSuccessStatusCode, $"Ошибка регистрации: {await response.Content.ReadAsStringAsync()}");
            
            var result = await response.Content.ReadFromJsonAsync<Client>();
            Assert.NotNull(result);
            Assert.Equal("K8S Test User", result.Name);
        }

        [Fact]
        public async Task KubernetesDeployment_ShouldHandleTrainingBooking()
        {
            await _client.PostAsync("/api/test/reset", null);

            await _client.PostAsync("/api/consensus/elect-leader", null);

            var uniquePhone = $"+7999K8S{Guid.NewGuid().ToString().Substring(0, 4)}";
            var clientData = new Client { Name = "Booking Test", Phone = uniquePhone };
            
            var regResponse = await _client.PostAsJsonAsync("/api/clients/register", clientData);
            var createdClient = await regResponse.Content.ReadFromJsonAsync<Client>();
            
            Assert.NotNull(createdClient);
            Assert.True(createdClient.Id > 0, "ID клиента должен быть больше 0");

            var dateStr = Uri.EscapeDataString(DateTime.Now.AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss"));
            var bookResponse = await _client.PostAsync(
                $"/api/consensus/training/book?clientId={createdClient.Id}&trainerId=1&date={dateStr}",
                null);

            Assert.True(bookResponse.IsSuccessStatusCode, 
                $"Бронирование не удалось. Статус: {bookResponse.StatusCode}. Ответ сервера: {await bookResponse.Content.ReadAsStringAsync()}");
        }

        [Fact]
        public async Task KubernetesDeployment_ShouldHandleInvalidRequest()
        {
            var invalidClientId = 99999;
            var dateStr = Uri.EscapeDataString(DateTime.Now.AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss"));

            var response = await _client.PostAsync(
                $"/api/consensus/training/book?clientId={invalidClientId}&trainerId=1&date={dateStr}",
                null);

            Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task KubernetesDeployment_ShouldHandleMultipleConcurrentRequests()
        {
            var tasks = new List<Task<HttpResponseMessage>>();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 50; i++)
            {
                tasks.Add(_client.GetAsync("/api/consensus/nodes"));
            }

            var responses = await Task.WhenAll(tasks);
            var successCount = responses.Count(r => r.IsSuccessStatusCode);

            timer.Stop();
            Console.WriteLine($"50 requests completed in {timer.ElapsedMilliseconds} ms");
            Assert.Equal(50, successCount);
            foreach (var response in responses) response.Dispose();
        }

        [Fact]
        public async Task KubernetesDeployment_ShouldUseConfigMapParameter()
        {
            var response = await _client.GetAsync("/api/debug/app-mode");
            var responseBody = await response.Content.ReadAsStringAsync();
            
            Assert.True(response.IsSuccessStatusCode, 
                $"Запрос к /api/debug/app-mode не успешен. Статус: {response.StatusCode}. Ответ: {responseBody}");
            
            Assert.Equal(Environment.GetEnvironmentVariable("FITNESS_EXPECTED_APP_MODE") ?? "kubernetes", responseBody.Trim().Trim('"'));
        }

        public void Dispose()
        {
            _client?.Dispose();
        }
    }
}
