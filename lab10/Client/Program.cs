using Shared.Models;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using Shared.Models.DistributedSystem;

namespace Client
{
    class Program
    {
        static readonly HttpClient client = new HttpClient { BaseAddress = new Uri("http://localhost:5001"), Timeout = TimeSpan.FromSeconds(30) };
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
                Console.WriteLine("13. Показать узлы распределенной системы");
                Console.WriteLine("14. Выбрать лидера");
                Console.WriteLine("15. Сымитировать отказ узла");
                Console.WriteLine("16. Восстановить узел");
                Console.WriteLine("17. Провести голосование");
                Console.WriteLine("18. Показать статус консенсуса");
                Console.WriteLine("19. Запустить эксперимент");
                Console.WriteLine("20. Изменить статус тренировки (через консенсус)");
                Console.WriteLine("21. Забронировать тренировку (через консенсус с БД)");
                Console.WriteLine("22. Отменить тренировку (через консенсус с БД)");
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
                        case "13": await ShowConsensusNodesAsync(); break;
                        case "14": await ElectLeaderAsync(); break;
                        case "15": await FailNodeAsync(); break;
                        case "16": await RecoverNodeAsync(); break;
                        case "17": await ConductVoteAsync(); break;
                        case "18": await ShowConsensusStatusAsync(); break;
                        case "19": await RunExperimentAsync(); break;
                        case "20": await ChangeTrainingStatusAsync(); break;
                        case "21": await BookTrainingWithConsensusAsync(); break;
                        case "22": await CancelTrainingWithConsensusAsync(); break;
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

        static async Task ShowConsensusNodesAsync()
        {
            Console.WriteLine("\n=== Узлы распределенной системы ===");
            var response = await client.GetAsync("/api/consensus/nodes");
            if (response.IsSuccessStatusCode)
            {
                var nodes = await response.Content.ReadFromJsonAsync<List<Shared.Models.DistributedSystem.Node>>();
                foreach (var node in nodes)
                {
                    Console.WriteLine($"Node {node.Id}: State={node.State}, Role={node.Role}");
                }
            }
        }

        static async Task ElectLeaderAsync()
        {
            Console.WriteLine("\n=== Выбор лидера ===");
            var response = await client.PostAsync("/api/consensus/elect-leader", null);
            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Результат: {result}");
            }
        }

        static async Task FailNodeAsync()
        {
            Console.Write("Введите ID узла для отказа: ");
            string id = Console.ReadLine() ?? "5";

            var response = await client.PostAsync($"/api/consensus/fail-node/{id}", null);
            if (response.IsSuccessStatusCode)
            {
                Console.WriteLine($"Узел {id} переведен в состояние FAILED");
            }
        }

        static async Task RecoverNodeAsync()
        {
            Console.Write("Введите ID узла для восстановления: ");
            string id = Console.ReadLine() ?? "5";

            var response = await client.PostAsync($"/api/consensus/recover-node/{id}", null);
            if (response.IsSuccessStatusCode)
            {
                Console.WriteLine($"Узел {id} восстановлен");
            }
        }

        static async Task ConductVoteAsync()
        {
            Console.Write("Предлагаемое значение: ");
            int value = int.Parse(Console.ReadLine() ?? "10");

            Console.Write("Описание: ");
            string desc = Console.ReadLine() ?? "Configuration";

            var request = new Shared.Models.DistributedSystem.VoteRequest
            {
                ProposedValue = value,
                Description = desc,
                LeaderId = 1
            };

            var response = await client.PostAsJsonAsync("/api/consensus/vote", request);
            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Результат голосования: {result}");
            }
        }

        static async Task ShowConsensusStatusAsync()
        {
            Console.WriteLine("\n=== Статус консенсуса ===");
            var response = await client.GetAsync("/api/consensus/status");
            if (response.IsSuccessStatusCode)
            {
                var status = await response.Content.ReadFromJsonAsync<ConsensusStatusResponse>();
                if (status != null)
                {
                    Console.WriteLine($"Всего узлов: {status.TotalNodes}");
                    Console.WriteLine($"Доступно: {status.AvailableNodes}");
                    Console.WriteLine($"Требуется большинство: {status.RequiredMajority}");
                    Console.WriteLine($"Возможен консенсус: {status.CanAchieveConsensus}");
                    Console.WriteLine($"Текущий лидер: {(status.CurrentLeader != null ? $"Node {status.CurrentLeader.Id}" : "Нет")}");
                }
            }
        }

        static async Task RunExperimentAsync()
        {
            Console.WriteLine("\nВыберите эксперимент:");
            Console.WriteLine("1. Все узлы доступны (5/5)");
            Console.WriteLine("2. Один узел отказал (4/5)");
            Console.WriteLine("3. Два узла отказали (3/5)");
            Console.WriteLine("4. Три узла отказали (2/5)");
            Console.Write("Ваш выбор: ");

            string choice = Console.ReadLine() ?? "1";
            string endpoint = choice switch
            {
                "1" => "/api/consensus/experiment/all-available",
                "2" => "/api/consensus/experiment/one-failed",
                "3" => "/api/consensus/experiment/two-failed",
                "4" => "/api/consensus/experiment/three-failed",
                _ => "/api/consensus/experiment/all-available"
            };

            var response = await client.PostAsync(endpoint, null);
            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"\nРезультат эксперимента:\n{result}");
            }
        }

        static async Task ChangeTrainingStatusAsync()
        {
            Console.WriteLine("\n=== Изменение статуса тренировки через консенсус (с БД) ===");

            Console.Write("ID тренировки: ");
            if (!int.TryParse(Console.ReadLine(), out int trainingId))
            {
                Console.WriteLine("Неверный ID");
                return;
            }

            Console.WriteLine("Выберите новый статус:");
            Console.WriteLine("1. Scheduled (Запланирована)");
            Console.WriteLine("2. InProgress (В процессе)");
            Console.WriteLine("3. Completed (Завершена)");
            Console.WriteLine("4. Cancelled (Отменена)");
            Console.Write("Ваш выбор: ");

            string statusChoice = Console.ReadLine() ?? "1";
            var newStatus = statusChoice switch
            {
                "1" => Shared.Models.DistributedSystem.TrainingStatus.Scheduled,
                "2" => Shared.Models.DistributedSystem.TrainingStatus.InProgress,
                "3" => Shared.Models.DistributedSystem.TrainingStatus.Completed,
                "4" => Shared.Models.DistributedSystem.TrainingStatus.Cancelled,
                _ => Shared.Models.DistributedSystem.TrainingStatus.Scheduled
            };

            Console.Write("Причина изменения: ");
            string reason = Console.ReadLine() ?? "Manual change";

            var proposal = new Shared.Models.DistributedSystem.TrainingStatusProposal
            {
                TrainingId = trainingId,
                NewStatus = newStatus,
                Reason = reason
            };

            var response = await client.PostAsJsonAsync("/api/consensus/training/status", proposal);

            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadAsStringAsync();
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"\nУспех: {result}");
                Console.ResetColor();
            }
            else
            {
                var error = await response.Content.ReadAsStringAsync();
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\nОшибка: {error}");
                Console.ResetColor();
            }
        }

        static async Task BookTrainingWithConsensusAsync()
        {
            Console.WriteLine("\n=== Бронирование тренировки через консенсус ===");

            int clientId;
            while (true)
            {
                Console.Write("ID клиента: ");
                string? input = Console.ReadLine();

                if (int.TryParse(input, out clientId) && clientId > 0)
                {
                    break;
                }

                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Ошибка: ID клиента должен быть положительным числом (> 0)");
                Console.ResetColor();
            }

            int trainerId;
            while (true)
            {
                Console.Write("ID тренера: ");
                string? input = Console.ReadLine();

                if (int.TryParse(input, out trainerId) && trainerId > 0)
                {
                    break;
                }

                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Ошибка: ID тренера должен быть положительным числом (> 0)");
                Console.ResetColor();
            }

            DateTime date;
            while (true)
            {
                Console.Write("Дата и время (формат: yyyy-MM-dd HH:mm): ");
                string? dateStr = Console.ReadLine();

                if (string.IsNullOrWhiteSpace(dateStr))
                {
                    date = DateTime.Now.AddDays(1).Date.AddHours(12);
                    Console.WriteLine($"Использована дата по умолчанию: {date:yyyy-MM-dd HH:mm}");
                    break;
                }

                if (!DateTime.TryParseExact(dateStr, "yyyy-MM-dd HH:mm",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out date))
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("Ошибка: Неверный формат даты. Используйте формат: yyyy-MM-dd HH:mm");
                    Console.WriteLine("Пример: 2026-12-25 15:30");
                    Console.ResetColor();
                    continue;
                }

                if (date < DateTime.Now)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"Ошибка: Нельзя забронировать тренировку в прошлом!");
                    Console.WriteLine($"Текущее время: {DateTime.Now:yyyy-MM-dd HH:mm}");
                    Console.WriteLine($"Введите дату не раньше: {DateTime.Now.AddMinutes(5):yyyy-MM-dd HH:mm}");
                    Console.ResetColor();
                    continue;
                }

                if (date > DateTime.Now.AddYears(1))
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"Ошибка: Нельзя забронировать тренировку более чем на год вперед!");
                    Console.WriteLine($"Максимальная дата: {DateTime.Now.AddYears(1):yyyy-MM-dd HH:mm}");
                    Console.ResetColor();
                    continue;
                }

                break;
            }

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"\nПроверка данных:");
            Console.WriteLine($"  Клиент ID: {clientId}");
            Console.WriteLine($"  Тренер ID: {trainerId}");
            Console.WriteLine($"  Дата: {date:yyyy-MM-dd HH:mm}");
            Console.ResetColor();

            try
            {
                var response = await client.PostAsync(
                    $"/api/consensus/training/book?clientId={clientId}&trainerId={trainerId}&date={date:O}",
                    null);

                if (response.IsSuccessStatusCode)
                {
                    var result = await response.Content.ReadAsStringAsync();
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine($"\n✓ Успех: {result}");
                    Console.ResetColor();
                }
                else
                {
                    var error = await response.Content.ReadAsStringAsync();
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"\n✗ Ошибка сервера: {error}");
                    Console.ResetColor();
                }
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n✗ Ошибка подключения: {ex.Message}");
                Console.ResetColor();
            }
        }

        static async Task CancelTrainingWithConsensusAsync()
        {
            Console.WriteLine("\n=== Отмена тренировки через консенсус ===");

            Console.Write("ID тренировки: ");
            if (!int.TryParse(Console.ReadLine(), out int trainingId))
            {
                Console.WriteLine("Неверный ID тренировки");
                return;
            }

            var response = await client.PostAsync($"/api/consensus/training/cancel/{trainingId}", null);

            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadAsStringAsync();
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"\nУспех: {result}");
                Console.ResetColor();
            }
            else
            {
                var error = await response.Content.ReadAsStringAsync();
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\nОшибка: {error}");
                Console.ResetColor();
            }
        }
    }
}