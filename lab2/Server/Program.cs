using Shared.Models;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var clients = new List<Client>();
var memberships = new List<Membership>();
var trainings = new List<Training>();
var trainers = new List<Trainer>
{
    new Trainer { Id = 1, Name = "Алексей Иванов", Specialization = "Тренажерный зал" }
};

int entityIdCounter = 1;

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

    bool clientExists = clients.Any(c =>
        c.Name.Equals(client.Name, StringComparison.OrdinalIgnoreCase) &&
        c.Phone == client.Phone);

    if (clientExists)
    {
        return Results.Conflict(new ErrorResponse { Message = "Ошибка: Клиент с таким именем и телефоном уже зарегистрирован!" });
    }

    client.Id = entityIdCounter++;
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

    membership.Id = entityIdCounter++;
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
            training.Id = entityIdCounter++;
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

app.MapPost("/api/test/reset", () =>
{
    availableTrainingPlaces = 1; 
    return Results.Ok();
});

app.MapPost("/api/test/full-reset-for-tests", () =>
{
    clients.Clear();
    memberships.Clear();
    trainings.Clear();
    entityIdCounter = 1;
    availableTrainingPlaces = 1;
    return Results.Ok();
});

app.MapGet("/api/test/state", () =>
{
    return Results.Ok(new
    {
        AvailablePlaces = availableTrainingPlaces,
        TrainingsCount = trainings.Count,
        EntityIdCounter = entityIdCounter
    });
});

app.Run("http://localhost:5000");

public partial class Program { }