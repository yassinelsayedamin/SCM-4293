
using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using ServiceA.Clients;
using ServiceA.Soap;
using ServiceA.Services;
using ServiceA.Swagger;
using ServiceB;
using SoapCore;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

const string issuer = "SCM-4293";
const string audience = "SCM-4293-Clients";

var jwtKey = Environment.GetEnvironmentVariable("JWT_SECRET")
    ?? throw new InvalidOperationException(
        "JWT_SECRET environment variable is not configured.");

if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException(
        "JWT_SECRET must contain at least 32 bytes.");
}

var signingKey = new SymmetricSecurityKey(
    Encoding.UTF8.GetBytes(jwtKey));

var adminUsername = builder.Configuration["AUTH_ADMIN_USERNAME"]
    ?? builder.Configuration["DemoAuth:Admin:Username"];
var adminPassword = builder.Configuration["AUTH_ADMIN_PASSWORD"]
    ?? builder.Configuration["DemoAuth:Admin:Password"];
var userUsername = builder.Configuration["AUTH_USER_USERNAME"]
    ?? builder.Configuration["DemoAuth:User:Username"];
var userPassword = builder.Configuration["AUTH_USER_PASSWORD"]
    ?? builder.Configuration["DemoAuth:User:Password"];

builder.Services.AddAuthentication(
    JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = issuer,

                ValidateAudience = true,
                ValidAudience = audience,

                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero,

                ValidateIssuerSigningKey = true,
                IssuerSigningKey = signingKey
            };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];

                if (!string.IsNullOrEmpty(token) &&
                    context.Request.Path == "/ws")
                {
                    context.Token = token;
                }

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireRole("Admin");
    });
});

builder.Services.AddSingleton<RentalCreditsClient>();
builder.Services.AddSingleton<IRentalCreditsClient>(services =>
    services.GetRequiredService<RentalCreditsClient>());
builder.Services.AddSingleton<NotificationService>();

builder.Services.AddSoapCore();

builder.Services.AddSingleton<
    IAvailabilitySoapService,
    AvailabilitySoapService>();

builder.Services.AddOpenApi();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "SCM-4293 Equipment Rental API",
        Version = "v1",
        Description = "REST API for rental credits and equipment availability."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "Paste the JWT access token returned by POST /api/auth/login. Swagger UI adds the Bearer prefix automatically.",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header
    });

    options.OperationFilter<AuthorizeOperationFilter>();
});

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new HealthResponse("Healthy")))
    .WithTags("System")
    .WithSummary("Check ServiceA health")
    .WithDescription("Returns the current health status of ServiceA.")
    .Produces<HealthResponse>(StatusCodes.Status200OK);

app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "SCM-4293 API v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseAuthentication();
app.UseAuthorization();

app.UseWebSockets();

// WebSocket endpoint: /ws?access_token=JWT
app.Use(async (context, next) =>
{
    if (context.Request.Path != "/ws")
    {
        await next();
        return;
    }

    if (context.User.Identity?.IsAuthenticated != true)
    {
        context.Response.StatusCode = 401;
        return;
    }

    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = 400;
        return;
    }

    using var socket =
        await context.WebSockets.AcceptWebSocketAsync();

    var notifications = context.RequestServices
        .GetRequiredService<NotificationService>();

    var client = context.RequestServices
        .GetRequiredService<RentalCreditsClient>();

    var clientId = Guid.NewGuid();
    notifications.AddClient(clientId, socket, "");

    try
    {
        while (socket.State == WebSocketState.Open)
        {
            using var messageStream = new MemoryStream();

            var buffer = new byte[4096];
            WebSocketReceiveResult result;

            do
            {
                result = await socket.ReceiveAsync(
                    new ArraySegment<byte>(buffer),
                    context.RequestAborted);

                if (result.MessageType == WebSocketMessageType.Close)
                    break;

                if (result.MessageType != WebSocketMessageType.Text)
                {
                    await notifications.SendAsync(clientId, JsonSerializer.Serialize(new
                    {
                        type = "error",
                        message = "Only text JSON messages are supported."
                    }));

                    break;
                }

                messageStream.Write(buffer, 0, result.Count);

            } while (!result.EndOfMessage);

            if (result.MessageType == WebSocketMessageType.Close)
                break;

            try
            {
                using var document =
                    JsonDocument.Parse(messageStream.ToArray());

                var root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object)
                {
                    await notifications.SendAsync(clientId, JsonSerializer.Serialize(new
                    {
                        type = "error",
                        message = "JSON message must be an object."
                    }));

                    continue;
                }

                var action = root.TryGetProperty(
                    "action", out var actionElement) &&
                    actionElement.ValueKind == JsonValueKind.String
                        ? actionElement.GetString()
                        : null;

                var resourceId = root.TryGetProperty(
                    "resourceId", out var resourceElement) &&
                    resourceElement.ValueKind == JsonValueKind.String
                        ? resourceElement.GetString()
                        : null;

                if (action != "subscribe" ||
                    string.IsNullOrWhiteSpace(resourceId))
                {
                    await notifications.SendAsync(clientId, JsonSerializer.Serialize(new
                    {
                        type = "error",
                        message = "Send action=subscribe and a resourceId."
                    }));

                    continue;
                }

                var validResources = new[]
                {
                    "4293-R1",
                    "4293-R2",
                    "4293-R3"
                };

                if (!validResources.Contains(resourceId))
                {
                    await notifications.SendAsync(clientId, JsonSerializer.Serialize(new
                    {
                        type = "error",
                        message = "Invalid resource ID."
                    }));

                    continue;
                }

                // Confirm ServiceB is reachable.
                await client.GetAvailabilityAsync(resourceId);

                // Register or update this client's resource subscription.
                notifications.AddClient(
                    clientId,
                    socket,
                    resourceId);

                await notifications.SendAsync(clientId, JsonSerializer.Serialize(new
                {
                    type = "subscribed",
                    resourceId = resourceId,
                    message = "Subscription successful."
                }));
            }
            catch (Grpc.Core.RpcException)
            {
                await notifications.SendAsync(clientId, JsonSerializer.Serialize(new
                {
                    type = "error",
                    message = "Resource service is unavailable."
                }));
            }
            catch (JsonException)
            {
                await notifications.SendAsync(clientId, JsonSerializer.Serialize(new
                {
                    type = "error",
                    message = "Invalid JSON message."
                }));
            }
        }
    }
    finally
    {
        notifications.RemoveClient(clientId);

        if (socket.State == WebSocketState.CloseReceived)
        {
            await socket.CloseAsync(
                WebSocketCloseStatus.NormalClosure,
                "Connection closed",
                CancellationToken.None);
        }
    }
});

var transactions =
    new ConcurrentDictionary<string, RentalTransaction>();

// Login
app.MapPost("/api/auth/login", (LoginRequest request) =>
{
    string role;

    if (MatchesCredentials(
        request.Username, request.Password, adminUsername, adminPassword))
    {
        role = "Admin";
    }
    else if (MatchesCredentials(
        request.Username, request.Password, userUsername, userPassword))
    {
        role = "User";
    }
    else
    {
        return Results.Unauthorized();
    }

    var claims = new[]
    {
        new Claim(ClaimTypes.Name, request.Username),
        new Claim(ClaimTypes.Role, role)
    };

    var credentials = new SigningCredentials(
        signingKey,
        SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
        issuer: issuer,
        audience: audience,
        claims: claims,
        expires: DateTime.UtcNow.AddHours(2),
        signingCredentials: credentials);

    return Results.Ok(new
    {
        token = new JwtSecurityTokenHandler()
            .WriteToken(token)
    });
})
    .WithTags("Authentication")
    .WithSummary("Log in and obtain a JWT access token")
    .WithDescription("Validates the supplied credentials and returns a signed JWT. Demo credentials are available only when running in Development.")
    .Accepts<LoginRequest>("application/json")
    .Produces<LoginResponse>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status401Unauthorized);

// Test availability
app.MapGet("/test-availability/{resourceId}", async (
    string resourceId,
    RentalCreditsClient client) =>
{
    try
    {
        var result =
            await client.GetAvailabilityAsync(resourceId);

        return Results.Ok(result);
    }
    catch (Grpc.Core.RpcException ex)
    {
        return Results.Problem(
            detail: ex.Status.Detail,
            statusCode: 503);
    }
})
    .WithTags("Availability")
    .WithSummary("Get resource availability through ServiceB")
    .WithDescription("Returns total and remaining rental credits for a resource.")
    .Produces<AvailabilityResponse>(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status401Unauthorized)
    .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
    .RequireAuthorization();

// Create rental
app.MapPost("/api/rentals", async (
    CreateRentalRequest request,
    RentalCreditsClient client,
    NotificationService notifications) =>
{
    if (string.IsNullOrWhiteSpace(request.ResourceId))
        return Results.BadRequest("Resource ID is required.");

    if (request.Days < 1 || request.Days > 4)
        return Results.BadRequest(
            "Rental days must be between 1 and 4.");

    if (request.Quantity <= 0 || request.Quantity > int.MaxValue / request.Days)
        return Results.BadRequest("Quantity must be positive and within supported range.");

    int credits = request.Quantity * request.Days;
    string id = Guid.NewGuid().ToString();

    try
    {
        var result = await client.ReserveCreditsAsync(
            id,
            request.ResourceId,
            credits);

        if (!result.Success)
            return Results.Conflict(new { result.Message });

        var transaction = new RentalTransaction(
            id,
            request.ResourceId,
            request.Quantity,
            request.Days,
            credits);

        transactions[id] = transaction;

        await notifications.BroadcastAsync(
            request.ResourceId,
            JsonSerializer.Serialize(new
            {
                transactionId = id,
                resourceId = request.ResourceId,
                eventType = "RentalCreated",
                remainingCapacity = result.RemainingCapacity
            }));

        return Results.Created(
            $"/api/rentals/{id}",
            transaction);
    }
    catch (Grpc.Core.RpcException ex)
    {
        return Results.Problem(
            detail: ex.Status.Detail,
            statusCode: 503);
    }
})
    .WithTags("Rentals")
    .WithSummary("Create a rental reservation")
    .WithDescription("Credits are quantity multiplied by days. Quantity must be positive and rental duration must be 1–4 days.")
    .Accepts<CreateRentalRequest>("application/json")
    .Produces<RentalTransaction>(StatusCodes.Status201Created)
    .Produces<string>(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status401Unauthorized)
    .Produces(StatusCodes.Status409Conflict)
    .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
    .RequireAuthorization();

// Get all rentals
app.MapGet("/api/rentals", () =>
    Results.Ok(transactions.Values))
    .WithTags("Rentals")
    .WithSummary("List rentals")
    .Produces<IEnumerable<RentalTransaction>>(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status401Unauthorized)
    .RequireAuthorization();

// Get rental by ID
app.MapGet("/api/rentals/{id}", (string id) =>
{
    if (!transactions.TryGetValue(id, out var transaction))
        return Results.NotFound();

    return Results.Ok(transaction);
})
    .WithTags("Rentals")
    .WithSummary("Get a rental by transaction ID")
    .Produces<RentalTransaction>(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status401Unauthorized)
    .Produces(StatusCodes.Status404NotFound)
    .RequireAuthorization();

// Update rental - Admin only
app.MapPut("/api/rentals/{id}", async (
    string id,
    CreateRentalRequest request,
    RentalCreditsClient client,
    NotificationService notifications) =>
{
    if (!transactions.TryGetValue(id, out var oldTransaction))
        return Results.NotFound();

    if (request.Days < 1 || request.Days > 4 ||
        request.Quantity <= 0 ||
        request.Quantity > int.MaxValue / request.Days)
    {
        return Results.BadRequest("Invalid rental data.");
    }

    int newCredits = request.Quantity * request.Days;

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
            oldTransaction.ResourceId,
            JsonSerializer.Serialize(new
            {
                transactionId = id,
                resourceId = oldTransaction.ResourceId,
                eventType = "RentalUpdated",
                remainingCapacity = result.RemainingCapacity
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
    .WithTags("Rentals")
    .WithSummary("Adjust a rental reservation (Admin only)")
    .WithDescription("Updates the reserved credits while preserving ServiceB capacity rules. Requires the Admin role.")
    .Accepts<CreateRentalRequest>("application/json")
    .Produces<RentalTransaction>(StatusCodes.Status200OK)
    .Produces<string>(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status401Unauthorized)
    .Produces(StatusCodes.Status403Forbidden)
    .Produces(StatusCodes.Status404NotFound)
    .Produces(StatusCodes.Status409Conflict)
    .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
    .RequireAuthorization("AdminOnly");

// Delete rental - Admin only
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
            transaction.ResourceId,
            JsonSerializer.Serialize(new
            {
                transactionId = id,
                resourceId = transaction.ResourceId,
                eventType = "RentalDeleted",
                remainingCapacity = result.RemainingCapacity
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
    .WithTags("Rentals")
    .WithSummary("Release a rental reservation (Admin only)")
    .WithDescription("Releases the reservation and deletes the rental. Requires the Admin role.")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status401Unauthorized)
    .Produces(StatusCodes.Status403Forbidden)
    .Produces(StatusCodes.Status404NotFound)
    .Produces(StatusCodes.Status409Conflict)
    .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
    .RequireAuthorization("AdminOnly");

// SOAP endpoint
((Microsoft.AspNetCore.Builder.IApplicationBuilder)app)
    .UseSoapEndpoint<IAvailabilitySoapService>(
        "/AvailabilityService.asmx",
        new SoapEncoderOptions(),
        SoapSerializer.XmlSerializer);

app.Run();

static bool MatchesCredentials(
    string? username,
    string? password,
    string? expectedUsername,
    string? expectedPassword)
{
    if (username is null || password is null ||
        expectedUsername is null || expectedPassword is null ||
        !string.Equals(username, expectedUsername, StringComparison.Ordinal))
    {
        return false;
    }

    return CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(password),
        Encoding.UTF8.GetBytes(expectedPassword));
}

record LoginRequest(string Username, string Password);

record LoginResponse(string Token);

record HealthResponse(string Status);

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
