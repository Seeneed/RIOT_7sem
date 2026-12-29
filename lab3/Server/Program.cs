using Shared.Models;
using System.Numerics;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var clients = new List<Client>();
var memberships = new List<Membership>();
var trainings = new List<Training>();
var trainers = new List<Trainer>
{
    new Trainer { Id = 1, Name = "Алексей Иванов", Specialization = "Тренажерный зал" }
};

int clientIdCounter = 1;
int membershipIdCounter = 1;
int trainingIdCounter = 1;


int availableTrainingPlaces = 1;

void Log(string clientId, string action, string details)
{
    string time = DateTime.Now.ToString("HH:mm:ss.fff");
    int threadId = Environment.CurrentManagedThreadId;
    Console.WriteLine($"[{time}] Client {clientId} -> {action,-8} | {details,-20} | [Thread/Task: {threadId}]");
}

app.MapPost("/api/clients/register", (Client client, HttpContext ctx) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "RegisterClient");

    if (string.IsNullOrWhiteSpace(client.Name) || string.IsNullOrWhiteSpace(client.Phone))
    {
        return Results.BadRequest(new ErrorResponse { Message = "Имя и телефон не могут быть пустыми" });
    }

    bool phoneExists = clients.Any(c => c.Phone == client.Phone);

    if (phoneExists)
    {
        return Results.Conflict(new ErrorResponse { Message = "Ошибка: Клиент с таким номером телефона уже зарегистрирован!" });
    }

    client.Id = clientIdCounter++;
    clients.Add(client);
    return Results.Ok(client);
});

app.MapPost("/api/memberships/buy", (Membership membership) =>
{
    if (!clients.Any(c => c.Id == membership.ClientId))
    {
        return Results.NotFound(new ErrorResponse { Message = "Клиент с таким ID не найден" });
    }

    bool hasMembership = memberships.Any(m => m.ClientId == membership.ClientId);

    if (hasMembership)
    {
        return Results.Conflict(new ErrorResponse { Message = "Ошибка: У данного клиента уже есть купленный абонемент!" });
    }

    if (membership.Price <= 0)
    {
        return Results.BadRequest(new ErrorResponse { Message = "Цена абонемента должна быть больше 0" });
    }

    membership.Id = membershipIdCounter++;
    memberships.Add(membership);
    return Results.Ok(membership);
});

app.MapPost("/api/trainings/book", async (Training training, HttpContext ctx, CancellationToken ct) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "BookTraining");

    try
    {
        if (!clients.Any(c => c.Id == training.ClientId)) return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });
        if (!trainers.Any(t => t.Id == training.TrainerId)) return Results.NotFound(new ErrorResponse { Message = "Тренер не найден" });

        Log(cId, "CHECK", $"Свободных мест: {availableTrainingPlaces}");

        if (availableTrainingPlaces > 0)
        {
            Log(cId, "PROCESS", "Оформление... (10 секунд)");

            await Task.Delay(10000, ct);

            availableTrainingPlaces--;
            training.Id = trainingIdCounter++;
            training.IsCancelled = false;
            trainings.Add(training);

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

app.MapPost("/api/trainings/cancel/{id}", (int id) =>
{
    var training = trainings.FirstOrDefault(t => t.Id == id);
    if (training == null)
    {
        return Results.NotFound(new ErrorResponse { Message = "Тренировка с таким ID не найдена" });
    }

    if (training.IsCancelled)
    {
        return Results.BadRequest(new ErrorResponse { Message = "Тренировка уже отменена" });
    }

    training.IsCancelled = true;
    return Results.Ok(training);
});

object _lockObject = new object();
SemaphoreSlim _semaphore = new SemaphoreSlim(1, 1);

app.MapPost("/api/trainings/book-locked", (Training training, HttpContext ctx) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "Reserve (Lock)");

    if (!clients.Any(c => c.Id == training.ClientId)) return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });
    if (!trainers.Any(t => t.Id == training.TrainerId)) return Results.NotFound(new ErrorResponse { Message = "Тренер не найден" });

    Log(cId, "WAITING", "Ожидание lock...");

    lock (_lockObject)
    {
        Log(cId, "LOCK", "Вошел в критическую секцию");
        Log(cId, "CHECK", $"Available = {availableTrainingPlaces}");

        if (availableTrainingPlaces > 0)
        {
            Thread.Sleep(10000);

            availableTrainingPlaces--;
            training.Id = trainingIdCounter++;
            training.IsCancelled = false;
            trainings.Add(training);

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

app.MapPost("/api/trainings/book-semaphore", async (Training training, HttpContext ctx, CancellationToken ct) =>
{
    string cId = ctx.Request.Headers["X-Client-Id"].FirstOrDefault() ?? "Unknown";
    Log(cId, "START", "Reserve (Semaphore)");

    if (!clients.Any(c => c.Id == training.ClientId)) return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });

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
            training.Id = trainingIdCounter++;
            trainings.Add(training);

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

app.MapGet("/api/time", async () =>
{
    await Task.Delay(4000);
    return Results.Ok(new TimeResponse { ServerTime = DateTime.UtcNow });
});

app.MapPost("/api/test/reset", () => { availableTrainingPlaces = 1; return Results.Ok(); });

app.MapPost("/api/test/full-reset-for-tests", () =>
{
    clients.Clear();
    memberships.Clear();
    trainings.Clear();
    clientIdCounter = 1;
    membershipIdCounter = 1;
    trainingIdCounter = 1;
    availableTrainingPlaces = 1;
    return Results.Ok();
});


app.Run("http://localhost:5000");

public partial class Program { }