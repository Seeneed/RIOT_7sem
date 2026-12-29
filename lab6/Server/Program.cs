using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.Models;
using System.Diagnostics;
using System.Numerics;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<FitnessDbContext>(options =>
    options.UseSqlServer("Server=localhost;Database=FitnessCenterDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true;"));

builder.Services.AddDbContext<FitnessReplicaDbContext>(options =>
    options.UseSqlServer("Server=localhost;Database=FitnessCenterDb_Replica;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true;"));

var primaryBroker = new MessageBroker("PrimaryBroker");
var secondaryBroker = new MessageBroker("SecondaryBroker");

var loggerSub = new LoggerSubscriber();
var scheduleSub = new ScheduleServiceSubscriber();
var notificationSub = new NotificationServiceSubscriber();
var analyticsSub = new AnalyticsSubscriber();

primaryBroker.Subscribe(loggerSub);
primaryBroker.Subscribe(scheduleSub);
primaryBroker.Subscribe(notificationSub);
primaryBroker.Subscribe(analyticsSub);

secondaryBroker.Subscribe(loggerSub);
secondaryBroker.Subscribe(scheduleSub);
secondaryBroker.Subscribe(notificationSub);
secondaryBroker.Subscribe(analyticsSub);

var publisher = new EventPublisher(primaryBroker, secondaryBroker);

builder.Services.AddSingleton<IBroker>(primaryBroker);
builder.Services.AddSingleton(primaryBroker);
builder.Services.AddSingleton(secondaryBroker);
builder.Services.AddSingleton<IPublisher>(publisher);
builder.Services.AddSingleton(loggerSub);
builder.Services.AddSingleton(scheduleSub);
builder.Services.AddSingleton(notificationSub);
builder.Services.AddSingleton(analyticsSub);

var app = builder.Build();

bool isPrimaryAvailable = true;

using (var scope = app.Services.CreateScope())
{
    var dbPrimary = scope.ServiceProvider.GetRequiredService<FitnessDbContext>();
    var dbReplica = scope.ServiceProvider.GetRequiredService<FitnessReplicaDbContext>();

    dbPrimary.Database.EnsureCreated();
    dbReplica.Database.EnsureCreated();

    if (!dbPrimary.Trainers.Any())
    {
        dbPrimary.Trainers.Add(new Trainer { Name = "Алексей Иванов", Specialization = "Тренажерный зал" });
        dbPrimary.SaveChanges();
    }

    if (!dbReplica.Trainers.Any())
    {
        var primaryTrainer = dbPrimary.Trainers.FirstOrDefault() ?? dbPrimary.Trainers.First();

        dbReplica.Trainers.Add(new Trainer
        {
            Name = primaryTrainer.Name,
            Specialization = primaryTrainer.Specialization
        });
        dbReplica.SaveChanges();
    }

    if (!dbPrimary.Resources.Any())
    {
        dbPrimary.Resources.Add(new FitnessResource { AvailablePlaces = 1 });
        dbPrimary.SaveChanges();
    }
    if (!dbReplica.Resources.Any())
    {
        dbReplica.Resources.Add(new FitnessResource { AvailablePlaces = 1 });
        dbReplica.SaveChanges();
    }
}

void Log(string clientId, string action, string details)
{
    string time = DateTime.Now.ToString("HH:mm:ss.fff");
    Console.WriteLine($"[{time}] {clientId,-10} -> {action,-15} | {details}");
}
void LogPubSub(string component, string action, string details = "")
{
    string time = DateTime.Now.ToString("HH:mm:ss.fff");
    string detailStr = string.IsNullOrEmpty(details) ? "" : $" -> {details}";
    Console.WriteLine($"[{time}] {component,-18} -> {action}{detailStr}");
}

async Task<(FitnessDbContext db, string dbName)> GetActiveDatabaseAsync(FitnessDbContext primaryDb, FitnessReplicaDbContext replicaDb)
{
    if (isPrimaryAvailable)
    {
        try
        {
            await primaryDb.Database.CanConnectAsync();
            return (primaryDb, "Primary (FitnessCenterDb)");
        }
        catch
        {
            Log("SYSTEM", "FAILOVER", "Primary недоступен! Переключение на Replica...");
            isPrimaryAvailable = false;
        }
    }

    var optionsBuilder = new DbContextOptionsBuilder<FitnessDbContext>();
    optionsBuilder.UseSqlServer("Server=localhost;Database=FitnessCenterDb_Replica;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true;");
    var dynamicReplicaDb = new FitnessDbContext(optionsBuilder.Options);

    return (dynamicReplicaDb, "Replica (FitnessCenterDb_Replica)");
}

async Task ReplicateToReplicaAsync(FitnessDbContext primaryDb, FitnessReplicaDbContext replicaDb)
{
    try
    {
        Log("System", "REPLICATE", "Передача изменений в Replica...");

        var primaryClients = await primaryDb.Clients.ToListAsync();
        var replicaClients = await replicaDb.Clients.ToListAsync();

        foreach (var client in primaryClients)
        {
            if (!replicaClients.Any(rc => rc.Phone == client.Phone))
            {
                replicaDb.Clients.Add(new Client { Name = client.Name, Phone = client.Phone });
            }
        }

        var primaryMemberships = await primaryDb.Memberships.ToListAsync();
        var replicaMemberships = await replicaDb.Memberships.ToListAsync();

        foreach (var m in primaryMemberships)
        {
            if (!replicaMemberships.Any(rm => rm.ClientId == m.ClientId))
            {
                replicaDb.Memberships.Add(new Membership { ClientId = m.ClientId, Type = m.Type, Price = m.Price });
            }
        }

        var primaryTrainings = await primaryDb.Trainings.ToListAsync();
        var replicaTrainings = await replicaDb.Trainings.ToListAsync();

        foreach (var t in primaryTrainings)
        {
            if (!replicaTrainings.Any(rt => rt.ClientId == t.ClientId && rt.Date == t.Date))
            {
                replicaDb.Trainings.Add(new Training { ClientId = t.ClientId, TrainerId = t.TrainerId, Date = t.Date, IsCancelled = t.IsCancelled });
            }
        }

        await replicaDb.SaveChangesAsync();
        Log("SYSTEM", "REPLICATE", "Репликация успешна! Данные согласованы.");
    }
    catch (Exception ex)
    {
        Log("SYSTEM", "REP_ERROR", $"Ошибка репликации: {ex.Message}");
    }
}

app.MapPost("/api/clients/register", async (Client client, FitnessDbContext primaryDb, FitnessReplicaDbContext replicaDb, HttpContext ctx) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "RegisterClient");

    if (string.IsNullOrWhiteSpace(client.Name) || string.IsNullOrWhiteSpace(client.Phone))
    {
        return Results.BadRequest(new ErrorResponse { Message = "Имя и телефон не могут быть пустыми" });
    }

    var (db, dbName) = await GetActiveDatabaseAsync(primaryDb, replicaDb);

    bool phoneExists = await db.Clients.AnyAsync(c => c.Phone == client.Phone);
    if (phoneExists)
    {
        return Results.Conflict(new ErrorResponse { Message = "Ошибка: Клиент с таким номером телефона уже зарегистрирован!" });
    }

    db.Clients.Add(client);
    await db.SaveChangesAsync();
    Log(cId, "DB_WRITE", $"Записано в {dbName}");

    if (isPrimaryAvailable)
    {
        await ReplicateToReplicaAsync(primaryDb, replicaDb);
    }

    return Results.Ok(client);
});

app.MapPost("/api/memberships/buy", async (Membership membership, FitnessDbContext primaryDb, FitnessReplicaDbContext replicaDb, IPublisher eventPublisher, HttpContext ctx) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    var (db, dbName) = await GetActiveDatabaseAsync(primaryDb, replicaDb);

    bool clientExists = await db.Clients.AnyAsync(c => c.Id == membership.ClientId);
    if (!clientExists)
    {
        return Results.NotFound(new ErrorResponse { Message = "Клиент с таким ID не найден" });
    }

    bool hasMembership = await db.Memberships.AnyAsync(m => m.ClientId == membership.ClientId);
    if (hasMembership)
    {
        return Results.Conflict(new ErrorResponse { Message = "Ошибка: У данного клиента уже есть купленный абонемент!" });
    }

    if (membership.Price <= 0)
    {
        return Results.BadRequest(new ErrorResponse { Message = "Цена абонемента должна быть больше 0" });
    }

    db.Memberships.Add(membership);
    await db.SaveChangesAsync();
    if (isPrimaryAvailable)
    {
        await ReplicateToReplicaAsync(primaryDb, replicaDb);
    }

    var ev = new FitnessEvent
    {
        EventType = FitnessEventTypes.MembershipPurchased,
        EntityId = membership.Id,
        ClientId = membership.ClientId.ToString(),
        Payload = { ["Price"] = membership.Price.ToString(), ["Type"] = membership.Type }
    };

    _ = Task.Run(() => eventPublisher.PublishEventAsync(ev));

    return Results.Ok(membership);
});

app.MapPost("/api/trainings/book", async (Training training, FitnessDbContext primaryDb, FitnessReplicaDbContext replicaDb, IPublisher eventPublisher, HttpContext ctx, CancellationToken ct) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "BookTraining");

    try
    {
        var (db, dbName) = await GetActiveDatabaseAsync(primaryDb, replicaDb);

        if (!await db.Clients.AnyAsync(c => c.Id == training.ClientId)) return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });
        if (!await db.Trainers.AnyAsync(t => t.Id == training.TrainerId)) return Results.NotFound(new ErrorResponse { Message = "Тренер не найден" });

        var resource = await db.Resources.FirstOrDefaultAsync() ?? new FitnessResource { AvailablePlaces = 1 };
        Log(cId, "CHECK", $"Свободных мест: {resource.AvailablePlaces}");

        if (resource.AvailablePlaces > 0)
        {
            Log(cId, "PROCESS", "Оформление... (10 секунд)");
            await Task.Delay(10000, ct);

            resource.AvailablePlaces--;
            training.IsCancelled = false;

            db.Trainings.Add(training);
            await db.SaveChangesAsync();

            if (isPrimaryAvailable)
            {
                await ReplicateToReplicaAsync(primaryDb, replicaDb);
            }

            Log(cId, "END", $"Бронь успешна! Осталось мест: {resource.AvailablePlaces}");

            var ev = new FitnessEvent
            {
                EventType = FitnessEventTypes.TrainingBooked,
                EntityId = training.Id,
                ClientId = training.ClientId.ToString(),
                Payload = { ["TrainerId"] = training.TrainerId.ToString(), ["Date"] = training.Date.ToString("yyyy-MM-dd HH:mm") }
            };

            _ = Task.Run(() => eventPublisher.PublishEventAsync(ev));

            return Results.Ok(training);
        }
        else
        {
            Log(cId, "END", "Отказ. Нет мест.");
            return Results.BadRequest(new ErrorResponse { Message = "Свободных мест на тренировке больше нет!" });
        }
    }
    catch (TaskCanceledException)
    {
        Log(cId, "ABORTED", "Клиент разорвал соединение!");
        return Results.StatusCode(499);
    }
    catch (Exception ex)
    {
        Log(cId, "ERROR", $"Сбой: {ex.Message}");
        return Results.Problem("Произошла внутренняя ошибка на сервере.");
    }
});

app.MapPost("/api/trainings/cancel/{id}", async (int id, FitnessDbContext primaryDb, FitnessReplicaDbContext replicaDb, IPublisher eventPublisher) =>
{
    var (db, dbName) = await GetActiveDatabaseAsync(primaryDb, replicaDb);

    var training = await db.Trainings.FirstOrDefaultAsync(t => t.Id == id);
    if (training == null)
    {
        return Results.NotFound(new ErrorResponse { Message = "Тренировка с таким ID не найдена" });
    }

    if (training.IsCancelled)
    {
        return Results.BadRequest(new ErrorResponse { Message = "Тренировка уже отменена" });
    }

    training.IsCancelled = true;
    await db.SaveChangesAsync();
    if (isPrimaryAvailable)
    {
        await ReplicateToReplicaAsync(primaryDb, replicaDb);
    }

    var ev = new FitnessEvent
    {
        EventType = FitnessEventTypes.TrainingCancelled,
        EntityId = training.Id,
        ClientId = training.ClientId.ToString(),
        Payload = { ["CancelledAt"] = DateTime.UtcNow.ToString("O") }
    };

    _ = Task.Run(() => eventPublisher.PublishEventAsync(ev));

    return Results.Ok(training);
});

object _lockObject = new object();

app.MapPost("/api/trainings/book-locked", async (Training training, FitnessDbContext db, IPublisher eventPublisher, HttpContext ctx) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "Reserve (Lock)");

    if (!await db.Clients.AnyAsync(c => c.Id == training.ClientId)) return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });
    if (!await db.Trainers.AnyAsync(t => t.Id == training.TrainerId)) return Results.NotFound(new ErrorResponse { Message = "Тренер не найден" });

    Log(cId, "WAITING", "Ожидание lock...");

    lock (_lockObject)
    {
        Log(cId, "LOCK", "Вошел в критическую секцию");

        var resource = db.Resources.FirstOrDefault() ?? new FitnessResource { AvailablePlaces = 1 };
        Log(cId, "CHECK", $"Available = {resource.AvailablePlaces}");

        if (resource.AvailablePlaces > 0)
        {
            Thread.Sleep(10000);

            resource.AvailablePlaces--;
            training.IsCancelled = false;

            db.Trainings.Add(training);
            db.SaveChanges();

            var ev = new FitnessEvent
            {
                EventType = FitnessEventTypes.TrainingBooked,
                EntityId = training.Id,
                ClientId = training.ClientId.ToString()
            };
            _ = Task.Run(() => eventPublisher.PublishEventAsync(ev));

            Log(cId, "SUCCESS", $"Осталось мест: {resource.AvailablePlaces}");
            Log(cId, "UNLOCK", "Выход из критической секции");
            return Results.Ok(training);
        }
        else
        {
            Log(cId, "FAIL", "Нет свободных мест");
            Log(cId, "UNLOCK", "Выход из критической секции");
            return Results.BadRequest(new ErrorResponse { Message = "Свободных мест больше нет!" });
        }
    }
});

SemaphoreSlim _semaphore = new SemaphoreSlim(1, 1);

app.MapPost("/api/trainings/book-semaphore", async (Training training, FitnessDbContext db, IPublisher eventPublisher, HttpContext ctx, CancellationToken ct) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "Reserve (Semaphore)");

    if (!await db.Clients.AnyAsync(c => c.Id == training.ClientId)) return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });

    Log(cId, "WAITING", "Ожидание семафора...");

    await _semaphore.WaitAsync(ct);
    try
    {
        Log(cId, "SEMA_ENTER", "Вошел в критическую секцию");

        var resource = await db.Resources.FirstOrDefaultAsync() ?? new FitnessResource { AvailablePlaces = 1 };
        Log(cId, "CHECK", $"Available = {resource.AvailablePlaces}");

        if (resource.AvailablePlaces > 0)
        {
            await Task.Delay(10000, ct);

            resource.AvailablePlaces--;
            training.IsCancelled = false;

            db.Trainings.Add(training);
            await db.SaveChangesAsync();

            var ev = new FitnessEvent
            {
                EventType = FitnessEventTypes.TrainingBooked,
                EntityId = training.Id,
                ClientId = training.ClientId.ToString()
            };
            _ = Task.Run(() => eventPublisher.PublishEventAsync(ev));

            Log(cId, "SUCCESS", $"Осталось мест: {resource.AvailablePlaces}");
            return Results.Ok(training);
        }
        else
        {
            Log(cId, "FAIL", "Нет свободных мест");
            return Results.BadRequest(new ErrorResponse { Message = "Свободных мест больше нет!" });
        }
    }
    finally
    {
        _semaphore.Release();
        Log(cId, "SEMA_EXIT", "Выход из критической секции");
    }
});

app.MapPost("/api/test/transaction-demo", async (bool causeError, FitnessDbContext db) =>
{
    using var transaction = await db.Database.BeginTransactionAsync();
    try
    {
        var dummyClient = new Client { Name = "TransClient", Phone = "999999" };
        db.Clients.Add(dummyClient);
        await db.SaveChangesAsync();

        if (causeError)
        {
            throw new Exception("Искусственный сбой между операциями!");
        }

        var dummyPayment = new Payment { ClientId = dummyClient.Id, Amount = 5000, PaymentDate = DateTime.UtcNow };
        db.Payments.Add(dummyPayment);
        await db.SaveChangesAsync();

        await transaction.CommitAsync();
        return Results.Ok(new { Status = "SUCCESS", Message = "Транзакция успешно подтверждена (COMMIT)" });
    }
    catch (Exception ex)
    {
        await transaction.RollbackAsync();
        return Results.BadRequest(new ErrorResponse { Message = $"Транзакция отменена (ROLLBACK) из-за ошибки: {ex.Message}" });
    }
});

app.MapPost("/api/test/failover/simulate-crash", () =>
{
    isPrimaryAvailable = false;
    Log("SYSTEM", "CRASH", "Primary искусственно выведен из строя (UNAVAILABLE)!");
    return Results.Ok(new { Message = "Primary база данных отключена. Система переведена на Replica" });
});

app.MapPost("/api/test/failover/recover", async (FitnessDbContext primaryDb, FitnessReplicaDbContext replicaDb) =>
{
    isPrimaryAvailable = true;
    Log("SYSTEM", "RECOVER", "Primary восстановлен (AVAILABLE). Синхронизация...");

    var replicaClients = await replicaDb.Clients.ToListAsync();
    foreach (var c in replicaClients)
    {
        if (!await primaryDb.Clients.AnyAsync(pc => pc.Phone == c.Phone))
        {
            primaryDb.Clients.Add(new Client { Name = c.Name, Phone = c.Phone });
        }
    }
    await primaryDb.SaveChangesAsync();

    var replicaTrainings = await replicaDb.Trainings.ToListAsync();
    foreach (var t in replicaTrainings)
    {
        if (!await primaryDb.Trainings.AnyAsync(pt => pt.ClientId == t.ClientId && pt.Date == t.Date))
        {
            primaryDb.Trainings.Add(new Training
            {
                ClientId = t.ClientId,
                TrainerId = t.TrainerId,
                Date = t.Date,
                IsCancelled = t.IsCancelled
            });
        }
    }

    var replicaMemberships = await replicaDb.Memberships.ToListAsync();
    foreach (var m in replicaMemberships)
    {
        if (!await primaryDb.Memberships.AnyAsync(pm => pm.ClientId == m.ClientId))
        {
            primaryDb.Memberships.Add(new Membership
            {
                ClientId = m.ClientId,
                Type = m.Type,
                Price = m.Price
            });
        }
    }

    var replicaPayments = await replicaDb.Payments.ToListAsync();
    foreach (var p in replicaPayments)
    {
        if (!await primaryDb.Payments.AnyAsync(pp => pp.ClientId == p.ClientId && pp.Amount == p.Amount))
        {
            primaryDb.Payments.Add(new Payment
            {
                ClientId = p.ClientId,
                Amount = p.Amount,
                PaymentDate = p.PaymentDate
            });
        }
    }

    var replicaResource = await replicaDb.Resources.FirstOrDefaultAsync();
    var primaryResource = await primaryDb.Resources.FirstOrDefaultAsync();
    if (replicaResource != null)
    {
        if (primaryResource != null)
        {
            primaryResource.AvailablePlaces = replicaResource.AvailablePlaces;
        }
        else
        {
            primaryDb.Resources.Add(new FitnessResource { AvailablePlaces = replicaResource.AvailablePlaces });
        }
    }

    await primaryDb.SaveChangesAsync();
    Log("SYSTEM", "RECOVER", $"Синхронизация завершена. Скопировано: {replicaClients.Count} клиентов, {replicaTrainings.Count} тренировок");

    return Results.Ok(new { Message = "Primary восстановлен и синхронизирован с Replica" });
});

app.MapPost("/api/pubsub/subscribers/{name}/status", (string name, [FromQuery] bool available, IServiceProvider serviceProvider) =>
{
    var brokers = serviceProvider.GetServices<MessageBroker>().ToList();
    var primary = brokers.FirstOrDefault(b => b.BrokerName == "PrimaryBroker");
    var secondary = brokers.FirstOrDefault(b => b.BrokerName == "SecondaryBroker");

    var subPrimary = primary?.GetSubscribers().FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    var subSecondary = secondary?.GetSubscribers().FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    if (subPrimary == null && subSecondary == null)
        return Results.NotFound(new { Message = $"Подписчик {name} не найден" });

    if (subPrimary != null) subPrimary.IsAvailable = available;
    if (subSecondary != null) subSecondary.IsAvailable = available;

    Log("SYSTEM", "SUB_STATUS", $"Подписчик {name} -> {(available ? "AVAILABLE" : "UNAVAILABLE")}");
    return Results.Ok(new { Name = name, IsAvailable = available });
});

app.MapPost("/api/pubsub/subscribers/register-bonus", (IServiceProvider serviceProvider) =>
{
    var brokers = serviceProvider.GetServices<MessageBroker>().ToList();
    var primary = brokers.FirstOrDefault(b => b.BrokerName == "PrimaryBroker");
    var secondary = brokers.FirstOrDefault(b => b.BrokerName == "SecondaryBroker");

    if (primary == null || secondary == null) return Results.Problem("Брокеры не найдены");

    var existing = primary.GetSubscribers().FirstOrDefault(s => s.Name == "BonusService");
    if (existing == null)
    {
        var bonus = new BonusServiceSubscriber();
        primary.Subscribe(bonus);
        secondary.Subscribe(bonus);
        Log("SYSTEM", "NEW_SUB", "Зарегистрирован новый подписчик: BonusService");
        return Results.Ok(new { Message = "BonusService успешно зарегистрирован в Broker", bonus.Subscriptions });
    }
    return Results.Ok(new { Message = "BonusService уже был зарегистрирован", existing.Subscriptions });
});

app.MapPost("/api/pubsub/brokers/primary/status", ([FromQuery] bool available, IServiceProvider serviceProvider) =>
{
    var brokers = serviceProvider.GetServices<MessageBroker>().ToList();
    var primaryBroker = brokers.First(b => b.BrokerName == "PrimaryBroker");

    primaryBroker.IsAvailable = available;
    Log("SYSTEM", "BROKER_STATUS", $"PrimaryBroker -> {(available ? "AVAILABLE" : "UNAVAILABLE")}");
    return Results.Ok(new { Broker = primaryBroker.BrokerName, primaryBroker.IsAvailable });
});

app.MapGet("/api/pubsub/analytics", (AnalyticsSubscriber analytics) =>
{
    return Results.Ok(analytics.EventStats);
});

app.MapPost("/api/pubsub/publish-direct", async (FitnessEvent ev, IPublisher publisher) =>
{
    var sw = Stopwatch.StartNew();
    var reports = await publisher.PublishEventAsync(ev);
    sw.Stop();

    return Results.Ok(new
    {
        Event = ev.EventType,
        TotalExecutionTimeMs = sw.ElapsedMilliseconds,
        Deliveries = reports
    });
});

app.MapPost("/api/pubsub/subscribers/{name}/transient-failure", (string name, [FromQuery] int failureCount, IServiceProvider serviceProvider) =>
{
    var brokers = serviceProvider.GetServices<MessageBroker>().ToList();
    var primary = brokers.First(b => b.BrokerName == "PrimaryBroker");
    var secondary = brokers.First(b => b.BrokerName == "SecondaryBroker");
    
    var subPrimary = primary.GetSubscribers().FirstOrDefault(s =>
        s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    var subSecondary = secondary.GetSubscribers().FirstOrDefault(s =>
        s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    
    if (subPrimary == null && subSecondary == null)
        return Results.NotFound(new { Message = $"Подписчик {name} не найден" });
    
    if (subPrimary != null) subPrimary.FailureCountBeforeSuccess = failureCount;
    if (subSecondary != null) subSecondary.FailureCountBeforeSuccess = failureCount;
    
    Log("SYSTEM", "TRANSIENT_FAILURE",
        $"Подписчик {name} будет имитировать {failureCount} временных сбоев перед успехом");
    
    return Results.Ok(new
    {
        Name = name,
        FailureCountBeforeSuccess = failureCount,
        Message = $"При следующих {failureCount} вызовах подписчик вернёт ошибку, затем восстановится"
    });
});

app.MapGet("/api/time", async () =>
{
    await Task.Delay(4000);
    return Results.Ok(new TimeResponse { ServerTime = DateTime.UtcNow });
});

app.MapPost("/api/test/reset", async (FitnessDbContext primaryDb) =>
{
    var resource = await primaryDb.Resources.FirstOrDefaultAsync();
    if (resource != null)
    {
        resource.AvailablePlaces = 1;
        await primaryDb.SaveChangesAsync();
    }
    return Results.Ok(new { Message = "Ресурс (Количество свободных мест) сброшен в значение 1" });
});

app.Run("http://localhost:5000");

public partial class Program { }