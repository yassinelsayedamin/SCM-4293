
using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using ServiceA.Clients;
using ServiceA.Soap;
using ServiceA.Services;
using SoapCore;

var builder = WebApplication.CreateBuilder(args);

// JWT Secret from environment variable
var jwtKey = Environment.GetEnvironmentVariable("JWT_SECRET")
    ?? throw new InvalidOperationException(
        "JWT_SECRET environment variable is not configured.");

// JWT Configuration
builder.Services.AddAuthentication(
    JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddAuthorization();

// Register services
builder.Services.AddSingleton<RentalCreditsClient>();
builder.Services.AddSingleton<NotificationService>();
builder.Services.AddSoapCore();
builder.Services.AddSingleton<IAvailabilitySoapService, AvailabilitySoapService>();
builder.Services.AddOpenApi();

var app = builder.Build();

// OpenAPI
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

// WebSocket configuration
app.UseWebSockets();

app.Use(async (context, next) =>
{
    if (context.Request.Path == "/ws")
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = 400;
            return;
        }

        var notifications = context.RequestServices
            .GetRequiredService<NotificationService>();

        using var socket =
            await context.WebSockets.AcceptWebSocketAsync();

        var id = Guid.NewGuid();
        notifications.AddClient(id, socket);

        var buffer = new byte[1024];

        try
        {
            while (socket.State ==
                   System.Net.WebSockets.WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(
                    new ArraySegment<byte>(buffer),
                    context.RequestAborted);

                if (result.MessageType ==
                    System.Net.WebSockets.WebSocketMessageType.Close)
                    break;
            }
        }
        finally
        {
            notifications.RemoveClient(id);

            if (socket.State ==
                System.Net.WebSockets.WebSocketState.CloseReceived)
            {
                await socket.CloseAsync(
                    System.Net.WebSockets.WebSocketCloseStatus.NormalClosure,
                    "Connection closed",
                    CancellationToken.None);
            }
        }

        return;
    }

    await next();
});

// In-memory transactions
var transactions =
    new ConcurrentDictionary<string, RentalTransaction>();

// JWT Login endpoint
app.MapPost("/api/auth/login", (LoginRequest request) =>
{
    // Demo credentials for assignment testing
    if (request.Username != "admin" ||
        request.Password != "admin123")
    {
        return Results.Unauthorized();
    }

    var claims = new[]
    {
        new Claim(ClaimTypes.Name, request.Username),
        new Claim(ClaimTypes.Role, "Admin")
    };

    var key = new SymmetricSecurityKey(
        Encoding.UTF8.GetBytes(jwtKey));

    var credentials = new SigningCredentials(
        key,
        SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
        claims: claims,
        expires: DateTime.UtcNow.AddHours(2),
        signingCredentials: credentials);

    return Results.Ok(new
    {
        token = new JwtSecurityTokenHandler().WriteToken(token)
    });
});

// Test gRPC connection
app.MapGet("/test-availability/{resourceId}", async (
    string resourceId,
    RentalCreditsClient client) =>
{
    try
    {
        var result = await client.GetAvailabilityAsync(resourceId);
        return Results.Ok(result);
    }
    catch (Grpc.Core.RpcException ex)
    {
        return Results.Problem(
            detail: ex.Status.Detail,
            statusCode: 503);
    }
});

// REST: Create rental
app.MapPost("/api/rentals", async (
    CreateRentalRequest request,
    RentalCreditsClient client,
    NotificationService notifications) =>
{
    if (string.IsNullOrWhiteSpace(request.ResourceId))
        return Results.BadRequest("Resource ID is required.");

    if (!RentalRules.IsValidQuantity(request.Quantity))
        return Results.BadRequest(
            "Quantity must be greater than zero.");

    if (!RentalRules.IsValidDays(request.Days))
        return Results.BadRequest(
            "Rental days must be between 1 and 4.");

    int credits = RentalRules.CalculateCredits(
        request.Quantity,
        request.Days);

    string transactionId = Guid.NewGuid().ToString();

    try
    {
        var result = await client.ReserveCreditsAsync(
            transactionId,
            request.ResourceId,
            credits);

        if (!result.Success)
            return Results.Conflict(new { result.Message });

        var transaction = new RentalTransaction(
            transactionId,
            request.ResourceId,
            request.Quantity,
            request.Days,
            credits);

        transactions[transactionId] = transaction;

        await notifications.BroadcastAsync(
            JsonSerializer.Serialize(new
            {
                Event = "RentalCreated",
                Transaction = transaction
            }));

        return Results.Created(
            $"/api/rentals/{transactionId}",
            transaction);
    }
    catch (Grpc.Core.RpcException ex)
    {
        return Results.Problem(
            detail: ex.Status.Detail,
            statusCode: 503);
    }
})
.RequireAuthorization();

// REST: Get all rentals
app.MapGet("/api/rentals", () =>
{
    return Results.Ok(transactions.Values);
})
.RequireAuthorization();

// REST: Get rental by ID
app.MapGet("/api/rentals/{id}", (string id) =>
{
    if (!transactions.TryGetValue(id, out var transaction))
        return Results.NotFound();

    return Results.Ok(transaction);
})
.RequireAuthorization();

// REST: Update rental
app.MapPut("/api/rentals/{id}", async (
    string id,
    CreateRentalRequest request,
    RentalCreditsClient client,
    NotificationService notifications) =>
{
    if (!transactions.TryGetValue(id, out var oldTransaction))
        return Results.NotFound();

    if (!RentalRules.IsValidQuantity(request.Quantity) ||
        !RentalRules.IsValidDays(request.Days))
    {
        return Results.BadRequest("Invalid rental data.");
    }

    int newCredits = RentalRules.CalculateCredits(
        request.Quantity,
        request.Days);

    try
    {
        var result = await client.AdjustReservationAsync(
            id,
            oldTransaction.ResourceId,
            newCredits);

        if (!result.Success)
            return Results.Conflict(new { result.Message });

        var updated = new RentalTransaction(
            id,
            oldTransaction.ResourceId,
            request.Quantity,
            request.Days,
            newCredits);

        transactions[id] = updated;

        await notifications.BroadcastAsync(
            JsonSerializer.Serialize(new
            {
                Event = "RentalUpdated",
                Transaction = updated
            }));

        return Results.Ok(updated);
    }
    catch (Grpc.Core.RpcException ex)
    {
        return Results.Problem(
            detail: ex.Status.Detail,
            statusCode: 503);
    }
})
.RequireAuthorization();

// REST: Delete rental
app.MapDelete("/api/rentals/{id}", async (
    string id,
    RentalCreditsClient client,
    NotificationService notifications) =>
{
    if (!transactions.TryGetValue(id, out var transaction))
        return Results.NotFound();

    try
    {
        var result = await client.ReleaseCreditsAsync(id);

        if (!result.Success)
            return Results.Conflict(new { result.Message });

        transactions.TryRemove(id, out _);

        await notifications.BroadcastAsync(
            JsonSerializer.Serialize(new
            {
                Event = "RentalDeleted",
                TransactionId = id
            }));

        return Results.Ok(new
        {
            message = "Rental deleted successfully."
        });
    }
    catch (Grpc.Core.RpcException ex)
    {
        return Results.Problem(
            detail: ex.Status.Detail,
            statusCode: 503);
    }
})
.RequireAuthorization();

// SOAP endpoint
((Microsoft.AspNetCore.Builder.IApplicationBuilder)app)
    .UseSoapEndpoint<IAvailabilitySoapService>(
        "/AvailabilityService.asmx",
        new SoapEncoderOptions(),
        SoapSerializer.XmlSerializer);

app.Run();

// Models
record LoginRequest(string Username, string Password);

record CreateRentalRequest(
    string ResourceId,
    int Quantity,
    int Days);

record RentalTransaction(
    string TransactionId,
    string ResourceId,
    int Quantity,
    int Days,
    int Credits);
