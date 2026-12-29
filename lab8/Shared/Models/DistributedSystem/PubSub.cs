using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.Models.DistributedSystem
{
    public static class FitnessEventTypes
    {
        public const string TrainingBooked = "TrainingBooked";
        public const string TrainingCancelled = "TrainingCancelled";
        public const string MembershipPurchased = "MembershipPurchased";
    }

    public class FitnessEvent
    {
        public string EventId { get; set; } = Guid.NewGuid().ToString("N");
        public string EventType { get; set; } = string.Empty;
        public int EntityId { get; set; }
        public string ClientId { get; set; } = "Unknown";
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public Dictionary<string, string> Payload { get; set; } = new();
    }

    public class DeliveryReport
    {
        public string SubscriberName { get; set; } = string.Empty;
        public bool IsSuccess { get; set; }
        public string Message { get; set; } = string.Empty;
        public TimeSpan Duration { get; set; }
        public int Attempts { get; set; } = 1;
    }

    public interface ISubscriber
    {
        string Name { get; }
        bool IsAvailable { get; set; }
        int ArtificialDelayMs { get; set; }
        int FailureCountBeforeSuccess { get; set; }
        List<string> Subscriptions { get; }
        Task<DeliveryReport> HandleEventAsync(FitnessEvent ev);
    }

    public abstract class BaseSubscriber : ISubscriber
    {
        public string Name { get; protected set; } = string.Empty;
        public bool IsAvailable { get; set; } = true;
        public int ArtificialDelayMs { get; set; } = 500;
        public int FailureCountBeforeSuccess { get; set; } = 0;
        public List<string> Subscriptions { get; } = new();

        public virtual async Task<DeliveryReport> HandleEventAsync(FitnessEvent ev)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (!IsAvailable)
                {
                    sw.Stop();
                    return new DeliveryReport
                    {
                        SubscriberName = Name,
                        IsSuccess = false,
                        Message = "Подписчик недоступен (UNAVAILABLE)",
                        Duration = sw.Elapsed
                    };
                }

                if (FailureCountBeforeSuccess > 0)
                {
                    FailureCountBeforeSuccess--;
                    sw.Stop();
                    return new DeliveryReport
                    {
                        SubscriberName = Name,
                        IsSuccess = false,
                        Message = "Временный сетевой сбой подписчика (Transient error)",
                        Duration = sw.Elapsed
                    };
                }

                if (ArtificialDelayMs > 0) await Task.Delay(ArtificialDelayMs);

                var report = await ProcessEventInternalAsync(ev);
                sw.Stop();
                report.Duration = sw.Elapsed;
                report.SubscriberName = Name;
                return report;
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new DeliveryReport
                {
                    SubscriberName = Name,
                    IsSuccess = false,
                    Message = $"Внутренняя ошибка обработки: {ex.Message}",
                    Duration = sw.Elapsed
                };
            }
        }

        protected abstract Task<DeliveryReport> ProcessEventInternalAsync(FitnessEvent ev);
    }

    public class LoggerSubscriber : BaseSubscriber
    {
        public List<string> ExecutionHistory { get; } = new();

        public LoggerSubscriber()
        {
            Name = "Logger";
            ArtificialDelayMs = 400;
            Subscriptions.AddRange(new[] {
                FitnessEventTypes.TrainingBooked,
                FitnessEventTypes.TrainingCancelled,
                FitnessEventTypes.MembershipPurchased
            });
        }

        protected override Task<DeliveryReport> ProcessEventInternalAsync(FitnessEvent ev)
        {
            string record = $"[LOGGED] {ev.Timestamp:HH:mm:ss.fff} | Event={ev.EventType} | EntityId={ev.EntityId}";
            ExecutionHistory.Add(record);
            return Task.FromResult(new DeliveryReport { IsSuccess = true, Message = "Журнал обновлен успешно" });
        }
    }

    public class ScheduleServiceSubscriber : BaseSubscriber
    {
        public ConcurrentDictionary<int, string> ActiveSchedules { get; } = new();

        public ScheduleServiceSubscriber()
        {
            Name = "ScheduleService";
            ArtificialDelayMs = 800;
            Subscriptions.AddRange(new[] {
                FitnessEventTypes.TrainingBooked,
                FitnessEventTypes.TrainingCancelled
            });
        }

        protected override Task<DeliveryReport> ProcessEventInternalAsync(FitnessEvent ev)
        {
            if (ev.EventType == FitnessEventTypes.TrainingBooked)
            {
                ActiveSchedules[ev.EntityId] = $"Запланировано на {ev.Payload.GetValueOrDefault("Date", "не указано")}";
            }
            else if (ev.EventType == FitnessEventTypes.TrainingCancelled)
            {
                ActiveSchedules.TryRemove(ev.EntityId, out _);
            }

            return Task.FromResult(new DeliveryReport { IsSuccess = true, Message = "Расписание фитнес-центра обновлено" });
        }
    }

    public class NotificationServiceSubscriber : BaseSubscriber
    {
        public List<string> SentNotifications { get; } = new();

        public NotificationServiceSubscriber()
        {
            Name = "NotificationService";
            ArtificialDelayMs = 600;
            Subscriptions.AddRange(new[] {
                FitnessEventTypes.TrainingBooked,
                FitnessEventTypes.MembershipPurchased
            });
        }

        protected override Task<DeliveryReport> ProcessEventInternalAsync(FitnessEvent ev)
        {
            string message = $"Уведомление клиенту {ev.ClientId}: событие {ev.EventType} для объекта #{ev.EntityId}";
            SentNotifications.Add(message);
            return Task.FromResult(new DeliveryReport { IsSuccess = true, Message = "Уведомление клиенту отправлено" });
        }
    }

    public class BonusServiceSubscriber : BaseSubscriber
    {
        public ConcurrentDictionary<string, int> BonusPoints { get; } = new();

        public BonusServiceSubscriber()
        {
            Name = "BonusService";
            ArtificialDelayMs = 300;
            Subscriptions.AddRange(new[] {
                FitnessEventTypes.TrainingBooked,
                FitnessEventTypes.MembershipPurchased
            });
        }

        protected override Task<DeliveryReport> ProcessEventInternalAsync(FitnessEvent ev)
        {
            int points = ev.EventType == FitnessEventTypes.MembershipPurchased ? 100 : 20;
            BonusPoints.AddOrUpdate(ev.ClientId, points, (k, old) => old + points);
            return Task.FromResult(new DeliveryReport { IsSuccess = true, Message = $"Начислено {points} бонусов" });
        }
    }

    public class AnalyticsSubscriber : BaseSubscriber
    {
        public ConcurrentDictionary<string, int> EventStats { get; } = new();

        public AnalyticsSubscriber()
        {
            Name = "AnalyticsService";
            ArtificialDelayMs = 200;
            Subscriptions.AddRange(new[] {
                FitnessEventTypes.TrainingBooked,
                FitnessEventTypes.TrainingCancelled,
                FitnessEventTypes.MembershipPurchased
            });
        }

        protected override Task<DeliveryReport> ProcessEventInternalAsync(FitnessEvent ev)
        {
            EventStats.AddOrUpdate(ev.EventType, 1, (k, old) => old + 1);
            return Task.FromResult(new DeliveryReport { IsSuccess = true, Message = "Статистика аналитики обновлена" });
        }
    }

    public interface IBroker
    {
        string BrokerName { get; }
        bool IsAvailable { get; set; }
        void Subscribe(ISubscriber subscriber);
        void Unsubscribe(string subscriberName);
        IReadOnlyCollection<ISubscriber> GetSubscribers();
        Task<List<DeliveryReport>> PublishAsync(FitnessEvent ev);
    }

    public class MessageBroker : IBroker
    {
        public string BrokerName { get; }
        public bool IsAvailable { get; set; } = true;
        public int MaxRetryAttempts { get; set; } = 3;

        private readonly List<ISubscriber> _subscribers = new();
        private readonly object _sync = new();

        public ConcurrentQueue<FitnessEvent> EventQueue { get; } = new();

        public MessageBroker(string name = "PrimaryBroker")
        {
            BrokerName = name;
        }

        public void Subscribe(ISubscriber subscriber)
        {
            lock (_sync)
            {
                if (!_subscribers.Any(s => s.Name == subscriber.Name))
                {
                    _subscribers.Add(subscriber);
                }
            }
        }

        public void Unsubscribe(string subscriberName)
        {
            lock (_sync)
            {
                _subscribers.RemoveAll(s => s.Name == subscriberName);
            }
        }

        public IReadOnlyCollection<ISubscriber> GetSubscribers()
        {
            lock (_sync)
            {
                return _subscribers.ToList();
            }
        }

        public async Task<List<DeliveryReport>> PublishAsync(FitnessEvent ev)
        {
            if (!IsAvailable)
            {
                throw new InvalidOperationException($"Брокер {BrokerName} недоступен (UNAVAILABLE)!");
            }

            EventQueue.Enqueue(ev);

            List<ISubscriber> matched;
            lock (_sync)
            {
                matched = _subscribers.Where(s => s.Subscriptions.Contains(ev.EventType)).ToList();
            }

            string time = DateTime.Now.ToString("HH:mm:ss.fff");
            Console.WriteLine($"[{time}] Broker [{BrokerName}] -> EVENT RECEIVED: {ev.EventType} (#{ev.EntityId}) | Очередь: {EventQueue.Count}");

            var reports = new ConcurrentBag<DeliveryReport>();

            var tasks = matched.Select(async sub =>
            {
                int attempt = 0;
                DeliveryReport report;

                while (true)
                {
                    attempt++;
                    string sendTime = DateTime.Now.ToString("HH:mm:ss.fff");
                    Console.WriteLine($"[{sendTime}] Broker [{BrokerName}] -> {sub.Name} (Попытка {attempt})");

                    report = await sub.HandleEventAsync(ev);
                    report.Attempts = attempt;

                    string finishTime = DateTime.Now.ToString("HH:mm:ss.fff");
                    if (report.IsSuccess)
                    {
                        Console.WriteLine($"[{finishTime}] {sub.Name} -> SUCCESS (Длительность: {report.Duration.TotalMilliseconds:F0} мс)");
                        break;
                    }
                    else
                    {
                        Console.WriteLine($"[{finishTime}] {sub.Name} -> UNAVAILABLE / ERROR: {report.Message}");
                        if (attempt >= MaxRetryAttempts || !sub.IsAvailable)
                        {
                            break;
                        }
                        await Task.Delay(200);
                    }
                }

                reports.Add(report);
            });

            await Task.WhenAll(tasks);
            return reports.ToList();
        }
    }

    public interface IPublisher
    {
        Task<List<DeliveryReport>> PublishEventAsync(FitnessEvent ev);
    }

    public class EventPublisher : IPublisher
    {
        private readonly IBroker _primaryBroker;
        private readonly IBroker? _secondaryBroker;

        public EventPublisher(IBroker primaryBroker, IBroker? secondaryBroker = null)
        {
            _primaryBroker = primaryBroker;
            _secondaryBroker = secondaryBroker;
        }

        public async Task<List<DeliveryReport>> PublishEventAsync(FitnessEvent ev)
        {
            string time = DateTime.Now.ToString("HH:mm:ss.fff");
            Console.WriteLine($"[{time}] Publisher -> PUBLISH: {ev.EventType} (EntityId={ev.EntityId})");

            try
            {
                if (_primaryBroker.IsAvailable)
                {
                    return await _primaryBroker.PublishAsync(ev);
                }
                else if (_secondaryBroker != null && _secondaryBroker.IsAvailable)
                {
                    Console.WriteLine($"[{time}] Publisher -> ПЕРЕКЛЮЧЕНИЕ НА ВТОРИЧНЫЙ БРОКЕР [{_secondaryBroker.BrokerName}]");
                    return await _secondaryBroker.PublishAsync(ev);
                }
                else
                {
                    throw new Exception("Все брокеры событий недоступны!");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Publisher -> ERROR: {ex.Message}");
                throw;
            }
        }
    }
}
