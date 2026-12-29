using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Shared.Models;
using System.Numerics;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<FitnessDbContext>(options =>
    options.UseSqlServer("Server=localhost;Database=FitnessCenterDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true;"));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FitnessDbContext>();
    db.Database.EnsureCreated();

    if (!db.Trainers.Any())
    {
        db.Trainers.Add(new Trainer { Name = "Алексей Иванов", Specialization = "Тренажерный зал" });
        db.SaveChanges();
    }
}

int availableTrainingPlaces = 1;

void Log(string clientId, string action, string details)
{
    string time = DateTime.Now.ToString("HH:mm:ss.fff");
    int threadId = Environment.CurrentManagedThreadId;
    Console.WriteLine($"[{time}] Client {clientId} -> {action,-8} | {details,-20} | [Thread/Task: {threadId}]");
}

app.MapPost("/api/clients/register", async (Client client, FitnessDbContext db, HttpContext ctx) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "RegisterClient");

    if (string.IsNullOrWhiteSpace(client.Name) || string.IsNullOrWhiteSpace(client.Phone))
    {
        return Results.BadRequest(new ErrorResponse { Message = "Имя и телефон не могут быть пустыми" });
    }

    bool phoneExists = await db.Clients.AnyAsync(c => c.Phone == client.Phone);
    if (phoneExists)
    {
        return Results.Conflict(new ErrorResponse { Message = "Ошибка: Клиент с таким номером телефона уже зарегистрирован!" });
    }

    db.Clients.Add(client);
    await db.SaveChangesAsync(); 
    return Results.Ok(client);
});

app.MapPost("/api/memberships/buy", async (Membership membership, FitnessDbContext db) =>
{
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
    return Results.Ok(membership);
});

app.MapPost("/api/trainings/book", async (Training training, FitnessDbContext db, HttpContext ctx, CancellationToken ct) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "BookTraining");

    try
    {
        if (!await db.Clients.AnyAsync(c => c.Id == training.ClientId)) return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });
        if (!await db.Trainers.AnyAsync(t => t.Id == training.TrainerId)) return Results.NotFound(new ErrorResponse { Message = "Тренер не найден" });

        Log(cId, "CHECK", $"Свободных мест: {availableTrainingPlaces}");

        if (availableTrainingPlaces > 0)
        {
            Log(cId, "PROCESS", "Оформление... (10 секунд)");
            await Task.Delay(10000, ct);

            availableTrainingPlaces--;
            training.IsCancelled = false;

            db.Trainings.Add(training);
            await db.SaveChangesAsync();

            Log(cId, "END", $"Бронь успешна! Осталось мест: {availableTrainingPlaces}");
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

app.MapPost("/api/trainings/cancel/{id}", async (int id, FitnessDbContext db) =>
{
    var training = await db.Trainings.FindAsync(id);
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
    return Results.Ok(training);
});

object _lockObject = new object();

app.MapPost("/api/trainings/book-locked", async (Training training, FitnessDbContext db, HttpContext ctx) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "Reserve (Lock)");

    if (!await db.Clients.AnyAsync(c => c.Id == training.ClientId)) return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });
    if (!await db.Trainers.AnyAsync(t => t.Id == training.TrainerId)) return Results.NotFound(new ErrorResponse { Message = "Тренер не найден" });

    Log(cId, "WAITING", "Ожидание lock...");

    lock (_lockObject)
    {
        Log(cId, "LOCK", "Вошел в критическую секцию");
        Log(cId, "CHECK", $"Available = {availableTrainingPlaces}");

        if (availableTrainingPlaces > 0)
        {
            Thread.Sleep(10000);

            availableTrainingPlaces--;
            training.IsCancelled = false;

            db.Trainings.Add(training);
            db.SaveChanges();

            Log(cId, "SUCCESS", $"Осталось мест: {availableTrainingPlaces}");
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

app.MapPost("/api/trainings/book-semaphore", async (Training training, FitnessDbContext db, HttpContext ctx, CancellationToken ct) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "Reserve (Semaphore)");

    if (!await db.Clients.AnyAsync(c => c.Id == training.ClientId)) return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });

    Log(cId, "WAITING", "Ожидание семафора...");

    await _semaphore.WaitAsync(ct);
    try
    {
        Log(cId, "SEMA_ENTER", "Вошел в критическую секцию");
        Log(cId, "CHECK", $"Available = {availableTrainingPlaces}");

        if (availableTrainingPlaces > 0)
        {
            await Task.Delay(10000, ct);

            availableTrainingPlaces--;
            training.IsCancelled = false;

            db.Trainings.Add(training);
            await db.SaveChangesAsync();

            Log(cId, "SUCCESS", $"Осталось мест: {availableTrainingPlaces}");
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

app.MapGet("/api/time", async () =>
{
    await Task.Delay(4000);
    return Results.Ok(new TimeResponse { ServerTime = DateTime.UtcNow });
});

app.MapPost("/api/test/reset", () => { availableTrainingPlaces = 1; return Results.Ok(); });

app.MapPost("/api/test/full-reset-for-tests", async (FitnessDbContext db) =>
{
    db.Trainings.RemoveRange(db.Trainings);
    db.Memberships.RemoveRange(db.Memberships);
    db.Payments.RemoveRange(db.Payments);
    db.Clients.RemoveRange(db.Clients);
    await db.SaveChangesAsync();

    availableTrainingPlaces = 1;

    return Results.Ok();
});


app.Run("http://localhost:5000");

public partial class Program { }