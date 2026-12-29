using Shared.Models;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.NetworkInformation;

namespace Client
{
    class Program
    {
        static readonly HttpClient client = new HttpClient { BaseAddress = new Uri("http://localhost:5000"), Timeout = TimeSpan.FromSeconds(30) };
        static string ClientId = "Unknown";

        static TimeSpan clockOffset = TimeSpan.Zero;

        static DateTime GetLocalTime() => DateTime.UtcNow + clockOffset;
        static async Task Main(string[] args)
        {
            Console.Write("Введите номер клиента (например, 1 или 2): ");
            ClientId = Console.ReadLine() ?? "1";
            client.DefaultRequestHeaders.Add("X-Client-Id", $"Client_{ClientId}");

            clockOffset = ClientId == "1" ? TimeSpan.FromSeconds(7) : TimeSpan.FromSeconds(-5);

            Console.WriteLine("=== Система Управления Фитнес-Центром ===");

            while (true)
            {
                Console.WriteLine("\nВыберите операцию:");
                Console.WriteLine("1. Зарегистрировать клиента");
                Console.WriteLine("2. Купить абонемент");
                Console.WriteLine("3. Забронировать тренировку (Race Condition)");
                Console.WriteLine("4. Отменить тренировку");
                Console.WriteLine("5. Забронировать тренировку (Lock)");
                Console.WriteLine("6. Забронировать тренировку (SemaphoreSlim)");
                Console.WriteLine("7. Синхронизировать время с сервером");
                Console.WriteLine("8. Моделировать отказ/восстановление Subscriber");
                Console.WriteLine("9. Подключить нового Subscriber (BonusService) без изменения Publisher");
                Console.WriteLine("10. Просмотреть статистику AnalyticsService");
                Console.WriteLine("11. Демонстрация нескольких Broker и задержек доставки");
                Console.WriteLine("12. Симулировать временный сбой Subscriber (Retry демонстрация)");
                Console.WriteLine("0. Выход");
                Console.Write("Ваш выбор: ");

                var choice = Console.ReadLine();

                try
                {
                    switch (choice)
                    {
                        case "1": await RegisterClientAsync(); break;
                        case "2": await BuyMembershipAsync(); break;
                        case "3": await BookTrainingAsync("/api/trainings/book"); break;
                        case "4": await CancelTrainingAsync(); break;
                        case "5": await BookTrainingAsync("/api/trainings/book-locked"); break;
                        case "6": await BookTrainingAsync("/api/trainings/book-semaphore"); break;
                        case "7": await SyncTimeAsync(); break;
                        case "8": await ToggleSubscriberStatusAsync(); break;
                        case "9": await RegisterBonusSubscriberAsync(); break;
                        case "10": await ShowAnalyticsAsync(); break;
                        case "11": await DemoMultiBrokerAndDelaysAsync(); break;
                        case "12": await SimulateTransientFailureAsync(); break;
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

        static async Task BookTrainingAsync(string url)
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
            var response = await client.PostAsJsonAsync(url, training);
            await HandleResponse(response, "Тренировка успешно забронирована!");
        }

        static async Task SyncTimeAsync()
        {
            Console.WriteLine($"\nЛокальное время (до синхронизации): {GetLocalTime():HH:mm:ss.fff}");

            DateTime requestTime = GetLocalTime();
            var sw = Stopwatch.StartNew();

            Console.WriteLine("Отправка TIME_REQUEST...");
            var response = await client.GetFromJsonAsync<TimeResponse>("/api/time");

            sw.Stop();
            DateTime responseTime = GetLocalTime();

            if (response == null) return;

            TimeSpan rtt = sw.Elapsed;
            TimeSpan networkDelay = rtt / 2;
            DateTime estimatedServerTimeAtReceipt = response.ServerTime + networkDelay;

            TimeSpan calculatedOffset = estimatedServerTimeAtReceipt - responseTime;

            clockOffset += calculatedOffset;
            DateTime correctedTime = GetLocalTime();

            Console.WriteLine("=== Результаты синхронизации ===");
            Console.WriteLine($"Время сервера (из ответа):    {response.ServerTime:HH:mm:ss.fff}");
            Console.WriteLine($"RTT (Время туда-обратно):     {rtt.TotalSeconds:F3} сек");
            Console.WriteLine($"Оценка задержки сети (RTT/2): {networkDelay.TotalSeconds:F3} сек");
            Console.WriteLine($"Вычисленная поправка:         {calculatedOffset.TotalSeconds:F3} сек");
            Console.WriteLine($"Скорректированное локальное:  {correctedTime:HH:mm:ss.fff}");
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

        static async Task ToggleSubscriberStatusAsync()
        {
            Console.Write("Введите имя подписчика (ScheduleService, NotificationService, Logger): ");
            string subName = Console.ReadLine() ?? "ScheduleService";
            Console.Write("Сделать доступным? (1 - ДА, 0 - НЕТ/Отказ): ");
            bool isAvail = Console.ReadLine() == "1";

            var resp = await client.PostAsync($"/api/pubsub/subscribers/{subName}/status?available={isAvail}", null);
            if (resp.IsSuccessStatusCode)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"Статус подписчика {subName} успешно изменен на {(isAvail ? "AVAILABLE" : "UNAVAILABLE")}");
                Console.ResetColor();
            }
            else
            {
                Console.WriteLine("Не удалось обновить статус подписчика.");
            }
        }

        static async Task RegisterBonusSubscriberAsync()
        {
            Console.WriteLine("Регистрация нового подписчика 'BonusService' в брокере...");
            var resp = await client.PostAsync("/api/pubsub/subscribers/register-bonus", null);
            await HandleResponse(resp, "Новый Subscriber (BonusService) успешно подключен без перекомпиляции/изменения Publisher!");
        }

        static async Task ShowAnalyticsAsync()
        {
            var stats = await client.GetFromJsonAsync<Dictionary<string, int>>("/api/pubsub/analytics");
            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine("\n=== Данные компонента AnalyticsService ===");
            if (stats != null && stats.Count > 0)
            {
                foreach (var kvp in stats)
                {
                    Console.WriteLine($"Событие: {kvp.Key,-22} | Количество: {kvp.Value}");
                }
            }
            else
            {
                Console.WriteLine("Событий пока не зафиксировано.");
            }
            Console.ResetColor();
        }

        static async Task DemoMultiBrokerAndDelaysAsync()
        {
            Console.WriteLine("\n[Демонстрация работы с задержками и отчетами доставки]");
            var demoEvent = new FitnessEvent
            {
                EventType = FitnessEventTypes.TrainingBooked,
                EntityId = 999,
                ClientId = ClientId,
                Payload = { ["Demo"] = "MultiBrokerTest" }
            };

            var resp = await client.PostAsJsonAsync("/api/pubsub/publish-direct", demoEvent);
            if (resp.IsSuccessStatusCode)
            {
                string json = await resp.Content.ReadAsStringAsync();
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("\nРезультаты параллельной обработки всеми подписчиками:");
                Console.WriteLine(json);
                Console.ResetColor();
            }
        }

        static async Task SimulateTransientFailureAsync()
        {
            Console.Write("Введите имя подписчика (Logger, ScheduleService, NotificationService, BonusService, AnalyticsService): ");
            string subName = Console.ReadLine() ?? "Logger";

            Console.Write("Сколько раз подписчик должен 'упасть' перед успешной обработкой? (например, 2): ");
            if (!int.TryParse(Console.ReadLine(), out int failures)) failures = 2;

            Console.WriteLine($"\nУстанавливаем: {subName} будет имитировать {failures} временных сбоев...");

            var resp = await client.PostAsync(
                $"/api/pubsub/subscribers/{subName}/transient-failure?failureCount={failures}",
                null);

            if (resp.IsSuccessStatusCode)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"Настроено! Теперь при следующем событии Broker попытается доставить его {failures + 1} раз");
                Console.ResetColor();
            }
            else
            {
                Console.WriteLine("Не удалось настроить временный сбой.");
            }
        }
    }
}