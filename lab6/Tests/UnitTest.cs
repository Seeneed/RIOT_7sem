using Shared.Models;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Tests
{
    public class FitnessApiTests
    {
        [Fact]
        public void Event_Creation_ShouldBeValid()
        {
            var ev = new FitnessEvent
            {
                EventType = FitnessEventTypes.TrainingBooked,
                EntityId = 123,
                ClientId = "Client_7",
                Payload = { ["Test"] = "Data" }
            };

            Assert.NotNull(ev.EventId);
            Assert.NotEmpty(ev.EventId);
            Assert.Equal(FitnessEventTypes.TrainingBooked, ev.EventType);
            Assert.Equal(123, ev.EntityId);
            Assert.Equal("Client_7", ev.ClientId);
            Assert.True((DateTime.UtcNow - ev.Timestamp).TotalSeconds < 5);
        }

        [Fact]
        public async Task PubSub_RegisterAndPublish_ShouldDeliverToSubscribedSubscriber()
        {
            var broker = new MessageBroker("TestBroker");
            var publisher = new EventPublisher(broker);
            var logger = new LoggerSubscriber { ArtificialDelayMs = 0 };

            broker.Subscribe(logger); 

            var ev = new FitnessEvent { EventType = FitnessEventTypes.TrainingBooked, EntityId = 456 };

            var reports = await publisher.PublishEventAsync(ev);

            Assert.Single(reports);
            Assert.True(reports.First().IsSuccess);
            Assert.Equal("Logger", reports.First().SubscriberName);

            Assert.Contains(logger.ExecutionHistory, h => h.Contains("TrainingBooked") && h.Contains("456"));
        }

        [Fact]
        public async Task PubSub_Filtering_ShouldNotDeliverToUnsubscribedSubscriber()
        {
            var broker = new MessageBroker("FilterBroker");
            var publisher = new EventPublisher(broker);

            var schedule = new ScheduleServiceSubscriber { ArtificialDelayMs = 0 };
            broker.Subscribe(schedule);

            var ev = new FitnessEvent { EventType = FitnessEventTypes.MembershipPurchased, EntityId = 55 };

            var reports = await publisher.PublishEventAsync(ev);

            Assert.Empty(reports);
        }

        [Fact]
        public async Task PubSub_MultipleSubscribers_ShouldReceiveOneEventIndependently()
        {
            var broker = new MessageBroker("MultiSubBroker");
            var publisher = new EventPublisher(broker);

            var logger = new LoggerSubscriber { ArtificialDelayMs = 0 };
            var schedule = new ScheduleServiceSubscriber { ArtificialDelayMs = 0 };
            var notification = new NotificationServiceSubscriber { ArtificialDelayMs = 0 };

            broker.Subscribe(logger);
            broker.Subscribe(schedule);
            broker.Subscribe(notification);

            var ev = new FitnessEvent { EventType = FitnessEventTypes.TrainingBooked, EntityId = 789 };

            var reports = await publisher.PublishEventAsync(ev);

            Assert.Equal(3, reports.Count);
            Assert.All(reports, r => Assert.True(r.IsSuccess));

            Assert.True(schedule.ActiveSchedules.ContainsKey(789));
            Assert.Contains(notification.SentNotifications, n => n.Contains("789"));
        }

        [Fact]
        public async Task PubSub_SubscriberFailure_BrokerShouldContinueDeliveryToOthers()
        {
            var broker = new MessageBroker("FaultToleranceBroker");
            var publisher = new EventPublisher(broker);

            var logger = new LoggerSubscriber { ArtificialDelayMs = 0 };
            var schedule = new ScheduleServiceSubscriber { ArtificialDelayMs = 0, IsAvailable = false };
            var notification = new NotificationServiceSubscriber { ArtificialDelayMs = 0 };

            broker.Subscribe(logger);
            broker.Subscribe(schedule);
            broker.Subscribe(notification);

            var ev = new FitnessEvent { EventType = FitnessEventTypes.TrainingBooked, EntityId = 999 };

            var reports = await publisher.PublishEventAsync(ev);

            Assert.Equal(3, reports.Count);

            var failedReport = reports.First(r => r.SubscriberName == "ScheduleService");
            Assert.False(failedReport.IsSuccess);
            Assert.Contains("UNAVAILABLE", failedReport.Message);

            var successfulReports = reports.Where(r => r.SubscriberName != "ScheduleService").ToList();
            Assert.Equal(2, successfulReports.Count);
            Assert.All(successfulReports, r => Assert.True(r.IsSuccess));
        }

        [Fact]
        public async Task PubSub_AddNewSubscriber_DynamicRegistrationWithoutPublisherChanges()
        {
            var broker = new MessageBroker("DynamicBroker");
            var publisher = new EventPublisher(broker);

            var logger = new LoggerSubscriber { ArtificialDelayMs = 0 };
            broker.Subscribe(logger);

            var ev1 = new FitnessEvent { EventType = FitnessEventTypes.MembershipPurchased, EntityId = 111 };

            var reportsBefore = await publisher.PublishEventAsync(ev1);

            Assert.Single(reportsBefore); 

            var bonusSub = new BonusServiceSubscriber { ArtificialDelayMs = 0 };
            broker.Subscribe(bonusSub); 

            var ev2 = new FitnessEvent { EventType = FitnessEventTypes.MembershipPurchased, EntityId = 222, ClientId = "Client_Bonus" };

            var reportsAfter = await publisher.PublishEventAsync(ev2);

            Assert.Equal(2, reportsAfter.Count);
            Assert.Contains(reportsAfter, r => r.SubscriberName == "BonusService" && r.IsSuccess);

            Assert.Equal(100, bonusSub.BonusPoints["Client_Bonus"]);
        }

        [Fact]
        public async Task PubSub_TransientError_ShouldRetryAndSucceed()
        {
            var broker = new MessageBroker("RetryBroker") { MaxRetryAttempts = 3 };
            var publisher = new EventPublisher(broker);

            var sub = new NotificationServiceSubscriber
            {
                ArtificialDelayMs = 0,
                FailureCountBeforeSuccess = 2 
            };
            broker.Subscribe(sub);

            var ev = new FitnessEvent { EventType = FitnessEventTypes.MembershipPurchased, EntityId = 333 };

            var reports = await publisher.PublishEventAsync(ev);

            Assert.Single(reports);
            var report = reports.First();
            Assert.True(report.IsSuccess); 
            Assert.Equal(3, report.Attempts); 
        }
    }
}