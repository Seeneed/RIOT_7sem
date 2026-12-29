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

app.MapPost("/api/clients/register", (Client client) =>
{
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

app.MapPost("/api/trainings/book", (Training training) =>
{
    if (!clients.Any(c => c.Id == training.ClientId))
        return Results.NotFound(new ErrorResponse { Message = "Клиент не найден" });

    if (!trainers.Any(t => t.Id == training.TrainerId))
        return Results.NotFound(new ErrorResponse { Message = "Тренер не найден" });

    if (training.Date <= DateTime.Now)
        return Results.BadRequest(new ErrorResponse { Message = "Дата тренировки должна быть в будущем" });

    training.Id = entityIdCounter++;
    training.IsCancelled = false;
    trainings.Add(training);
    return Results.Ok(training);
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

app.Run("http://localhost:5000");

public partial class Program { }