using Shared.Models;
using System.Net.Http.Json;

namespace Client
{
    class Program
    {
        static readonly HttpClient client = new HttpClient { BaseAddress = new Uri("http://localhost:5000"), Timeout = TimeSpan.FromSeconds(30) };
        static string ClientId = "Unknown";
        static async Task Main(string[] args)
        {
            Console.Write("Введите номер клиента (например, 1 или 2): ");
            ClientId = Console.ReadLine() ?? "1";
            client.DefaultRequestHeaders.Add("X-Client-Id", $"Client_{ClientId}");

            Console.WriteLine("=== Система Управления Фитнес-Центром ===");

            while (true)
            {
                Console.WriteLine("\nВыберите операцию:");
                Console.WriteLine("1. Зарегистрировать клиента");
                Console.WriteLine("2. Купить абонемент");
                Console.WriteLine("3. Забронировать тренировку");
                Console.WriteLine("4. Отменить тренировку");
                Console.WriteLine("0. Выход");
                Console.Write("Ваш выбор: ");

                var choice = Console.ReadLine();

                try
                {
                    switch (choice)
                    {
                        case "1": await RegisterClientAsync(); break;
                        case "2": await BuyMembershipAsync(); break;
                        case "3": await BookTrainingAsync(); break;
                        case "4": await CancelTrainingAsync(); break;
                        case "0": return;
                        default:
                            Console.WriteLine("Ошибка: Неизвестная операция. Пожалуйста, выберите пункт из меню!");
                            break;
                    }
                }
                catch (HttpRequestException)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("\nСервер недоступен! Убедитесь, что серверное приложение запущено.");
                    Console.ResetColor();
                }
                catch (TaskCanceledException)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("\nПревышено время ожидания запроса. Проверьте ваше сетевое подключение.");
                    Console.ResetColor();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"\nПроизошла непредвиденная ошибка: {ex.Message}");
                }
            }
        }

        static async Task RegisterClientAsync()
        {
            Console.Write("Введите имя клиента: ");
            string name = Console.ReadLine() ?? "";
            Console.Write("Введите телефон: ");
            string phone = Console.ReadLine() ?? "";

            var newClient = new Shared.Models.Client { Name = name, Phone = phone };

            var response = await client.PostAsJsonAsync("/api/clients/register", newClient);
            await HandleResponse(response, "Клиент успешно зарегистрирован!");
        }

        static async Task BuyMembershipAsync()
        {
            Console.Write("Введите ID клиента: ");
            if (!int.TryParse(Console.ReadLine(), out int clientId)) clientId = -1;

            var newMembership = new Membership { ClientId = clientId, Type = "Месячный", Price = 3000 };

            var response = await client.PostAsJsonAsync("/api/memberships/buy", newMembership);
            await HandleResponse(response, "Абонемент успешно приобретен!");
        }

        static async Task BookTrainingAsync()
        {
            Console.Write("Введите ID клиента: ");
            int.TryParse(Console.ReadLine(), out int clientId);

            var training = new Training
            {
                ClientId = clientId,
                TrainerId = 1,
                Date = DateTime.Now.AddDays(1)
            };

            Console.WriteLine("Отправка запроса... Ожидайте ответа около 10 секунд...");
            var response = await client.PostAsJsonAsync("/api/trainings/book", training);
            await HandleResponse(response, "Тренировка успешно забронирована!");
        }

        static async Task CancelTrainingAsync()
        {
            Console.Write("Введите ID тренировки для отмены: ");
            string idInput = Console.ReadLine() ?? "";

            var response = await client.PostAsync($"/api/trainings/cancel/{idInput}", null);
            await HandleResponse(response, "Тренировка успешно отменена!");
        }

        static async Task HandleResponse(HttpResponseMessage response, string successMessage)
        {
            if (response.IsSuccessStatusCode)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"\nУспех: {successMessage}");
                var result = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Данные: {result}");
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
                Console.WriteLine($"\nОшибка сервера ({(int)response.StatusCode}): {error?.Message ?? "Неизвестная ошибка"}");
            }
            Console.ResetColor();
        }
    }
}