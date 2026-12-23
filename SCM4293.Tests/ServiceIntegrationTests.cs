using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Net.Sockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace SCM4293.Tests;

[CollectionDefinition("Live services", DisableParallelization = true)]
public sealed class LiveServiceCollection : ICollectionFixture<LiveServicesFixture>
{
}

public sealed class LiveServicesFixture : IAsyncLifetime
{
    private Process? _serviceB;
    private Process? _serviceA;
    private Task<string>? _serviceBOutput;
    private Task<string>? _serviceAOutput;
    private Task<string>? _serviceBError;
    private Task<string>? _serviceAError;

    public string JwtSecret { get; } = Convert.ToBase64String(
        System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));

    public string BaseUrl { get; private set; } = "";

    public async Task InitializeAsync()
    {
        var serviceBPort = GetFreePort();
        var serviceAPort = GetFreePort();
        var serviceBUrl = $"http://127.0.0.1:{serviceBPort}";
        BaseUrl = $"http://127.0.0.1:{serviceAPort}";

        _serviceB = StartProject("ServiceB", serviceBUrl);
        _serviceBOutput = _serviceB.StandardOutput.ReadToEndAsync();
        _serviceBError = _serviceB.StandardError.ReadToEndAsync();

        try
        {
            await WaitForPort(serviceBPort);
        }
        catch (TimeoutException error)
        {
            if (!_serviceB.HasExited)
            {
                _serviceB.Kill(entireProcessTree: true);
                await _serviceB.WaitForExitAsync();
            }
            throw new TimeoutException(
                error.Message + $"\nServiceB exited={_serviceB.HasExited}\n" +
                $"stdout: {await _serviceBOutput}\nstderr: {await _serviceBError}", error);
        }

        _serviceA = StartProject("ServiceA", BaseUrl, new Dictionary<string, string>
        {
            ["JWT_SECRET"] = JwtSecret,
            ["SERVICEB_GRPC_URL"] = serviceBUrl,
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["AUTH_ADMIN_USERNAME"] = "admin",
            ["AUTH_ADMIN_PASSWORD"] = "admin123",
            ["AUTH_USER_USERNAME"] = "user",
            ["AUTH_USER_PASSWORD"] = "user123"
        });
        _serviceAOutput = _serviceA.StandardOutput.ReadToEndAsync();
        _serviceAError = _serviceA.StandardError.ReadToEndAsync();
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            Timeout = TimeSpan.FromSeconds(2)
        };
        await WaitForEndpoint(client, BaseUrl + "/health");
    }

    public async Task DisposeAsync()
    {
        await StopProcess(_serviceA);
        await StopProcess(_serviceB);

        if (_serviceAOutput is not null) await _serviceAOutput;
        if (_serviceBOutput is not null) await _serviceBOutput;
        if (_serviceAError is not null) await _serviceAError;
        if (_serviceBError is not null) await _serviceBError;
    }

    private static Process StartProject(
        string project,
        string url,
        IReadOnlyDictionary<string, string>? extraEnvironment = null)
    {
        var dll = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", project, "bin", "Release", "net11.0",
            project + ".dll"));

        if (!File.Exists(dll))
            throw new FileNotFoundException($"Built service was not found: {dll}");

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(dll)!,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add(dll);
        start.ArgumentList.Add("--urls");
        start.ArgumentList.Add(url);
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";

        if (extraEnvironment is not null)
        {
            foreach (var pair in extraEnvironment)
                start.Environment[pair.Key] = pair.Value;
        }

        var process = Process.Start(start)
            ?? throw new InvalidOperationException($"Could not start {project}.");
        return process;
    }

    private static async Task WaitForEndpoint(HttpClient client, string url)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        Exception? lastError = null;
        string? lastStatus = null;

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var response = await client.GetAsync(url);
                if (response.IsSuccessStatusCode)
                    return;
                lastStatus = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
            }
            catch (Exception error) when (
                error is HttpRequestException or TaskCanceledException)
            {
                lastError = error;
            }

            await Task.Delay(150);
        }

        throw new TimeoutException(
            $"Service did not start at {url}. Last result: {lastStatus ?? lastError?.Message ?? "no response"}.",
            lastError);
    }

    private static async Task WaitForPort(int port)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        Exception? lastError = null;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var socket = new TcpClient();
                await socket.ConnectAsync(IPAddress.Loopback, port);
                return;
            }
            catch (SocketException error)
            {
                lastError = error;
                await Task.Delay(150);
            }
        }

        throw new TimeoutException($"ServiceB did not listen on port {port}.", lastError);
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task StopProcess(Process? process)
    {
        if (process is null) return;

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
        catch (InvalidOperationException)
        {
            // The process exited while the fixture was being disposed.
        }
        finally
        {
            process.Dispose();
        }
    }
}

[Collection("Live services")]
public class ServiceIntegrationTests(LiveServicesFixture services)
{
    [Fact]
    public async Task SwaggerUi_DocumentsRestOperationsAndBearerAuthorization()
    {
        using var client = CreateClient();

        var ui = await client.GetAsync(services.BaseUrl + "/swagger");
        Assert.Equal(HttpStatusCode.OK, ui.StatusCode);
        Assert.Contains("swagger-ui", await ui.Content.ReadAsStringAsync());

        using var document = JsonDocument.Parse(await client.GetStringAsync(
            services.BaseUrl + "/swagger/v1/swagger.json"));
        var root = document.RootElement;
        var paths = root.GetProperty("paths");
        Assert.Contains("post", paths.GetProperty("/api/auth/login").EnumerateObject()
            .Select(operation => operation.Name));
        Assert.Contains("get", paths.GetProperty("/test-availability/{resourceId}")
            .EnumerateObject().Select(operation => operation.Name));
        Assert.Contains("post", paths.GetProperty("/api/rentals").EnumerateObject()
            .Select(operation => operation.Name));
        Assert.Contains("get", paths.GetProperty("/api/rentals").EnumerateObject()
            .Select(operation => operation.Name));

        var byId = paths.GetProperty("/api/rentals/{id}");
        Assert.Contains("get", byId.EnumerateObject().Select(operation => operation.Name));
        Assert.Contains("put", byId.EnumerateObject().Select(operation => operation.Name));
        Assert.Contains("delete", byId.EnumerateObject().Select(operation => operation.Name));
        Assert.Contains("get", paths.GetProperty("/health").EnumerateObject()
            .Select(operation => operation.Name));

        var bearer = root.GetProperty("components").GetProperty("securitySchemes")
            .GetProperty("Bearer");
        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        Assert.Equal("JWT", bearer.GetProperty("bearerFormat").GetString());
        Assert.Equal("#/components/schemas/LoginRequest", paths
            .GetProperty("/api/auth/login").GetProperty("post")
            .GetProperty("requestBody").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema")
            .GetProperty("$ref").GetString());
        Assert.Equal("#/components/schemas/LoginResponse", paths
            .GetProperty("/api/auth/login").GetProperty("post")
            .GetProperty("responses").GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema")
            .GetProperty("$ref").GetString());
        Assert.False(paths.GetProperty("/api/auth/login").GetProperty("post")
            .TryGetProperty("security", out _));
        Assert.True(byId.GetProperty("put").TryGetProperty("security", out _));
        Assert.True(byId.GetProperty("delete").TryGetProperty("security", out _));
        Assert.Contains("403", byId.GetProperty("put").GetProperty("responses")
            .EnumerateObject().Select(response => response.Name));
        Assert.Contains("403", byId.GetProperty("delete").GetProperty("responses")
            .EnumerateObject().Select(response => response.Name));
        Assert.Contains("200", paths.GetProperty("/api/auth/login").GetProperty("post")
            .GetProperty("responses").EnumerateObject().Select(response => response.Name));
    }

    [Fact]
    public async Task RestCrud_UsesGrpcAndMaintainsRentalState()
    {
        using var client = CreateClient();
        var token = await Login(client, "admin", "admin123");
        SetBearer(client, token);

        var openApi = await client.GetAsync(services.BaseUrl + "/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
        Assert.Contains("/api/rentals", await openApi.Content.ReadAsStringAsync());

        var createdResponse = await client.PostAsJsonAsync(
            services.BaseUrl + "/api/rentals",
            new { resourceId = "4293-R1", quantity = 2, days = 3 });
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = await createdResponse.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("transactionId").GetString()!;
        Assert.Equal(6, created.GetProperty("credits").GetInt32());

        var all = await client.GetFromJsonAsync<JsonElement>(services.BaseUrl + "/api/rentals");
        Assert.Contains(all.EnumerateArray(), item =>
            item.GetProperty("transactionId").GetString() == id);

        var single = await client.GetFromJsonAsync<JsonElement>(
            services.BaseUrl + "/api/rentals/" + id);
        Assert.Equal(id, single.GetProperty("transactionId").GetString());

        var updatedResponse = await client.PutAsJsonAsync(
            services.BaseUrl + "/api/rentals/" + id,
            new { resourceId = "4293-R1", quantity = 3, days = 2 });
        Assert.Equal(HttpStatusCode.OK, updatedResponse.StatusCode);
        var updated = await updatedResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(6, updated.GetProperty("credits").GetInt32());

        var deletedResponse = await client.DeleteAsync(
            services.BaseUrl + "/api/rentals/" + id);
        Assert.Equal(HttpStatusCode.OK, deletedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync(services.BaseUrl + "/api/rentals/" + id)).StatusCode);
    }

    [Fact]
    public async Task RestValidationAndInsufficientCapacity_LeaveStateUnchanged()
    {
        using var client = CreateClient();
        SetBearer(client, await Login(client, "admin", "admin123"));
        var before = await client.GetFromJsonAsync<JsonElement>(services.BaseUrl + "/api/rentals");
        var beforeCount = before.GetArrayLength();

        foreach (var invalid in new[]
        {
            new { resourceId = "4293-R1", quantity = 0, days = 1 },
            new { resourceId = "4293-R1", quantity = 1, days = 0 },
            new { resourceId = "4293-R1", quantity = 1, days = 5 }
        })
        {
            var response = await client.PostAsJsonAsync(
                services.BaseUrl + "/api/rentals", invalid);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        var insufficient = await client.PostAsJsonAsync(
            services.BaseUrl + "/api/rentals",
            new { resourceId = "4293-R1", quantity = 5000, days = 1 });
        Assert.Equal(HttpStatusCode.Conflict, insufficient.StatusCode);

        var after = await client.GetFromJsonAsync<JsonElement>(services.BaseUrl + "/api/rentals");
        Assert.Equal(beforeCount, after.GetArrayLength());
    }

    [Fact]
    public async Task JwtAndAdminPolicy_RejectMissingInvalidExpiredAndNonAdminTokens()
    {
        using var client = CreateClient();
        var rentalsUrl = services.BaseUrl + "/api/rentals";
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync(services.BaseUrl + "/api/auth/login",
                new { username = "admin", password = "not-the-demo-password" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync(rentalsUrl)).StatusCode);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "not.a.valid.jwt");
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync(rentalsUrl)).StatusCode);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateExpiredToken());
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync(rentalsUrl)).StatusCode);

        var userToken = await Login(client, "user", "user123");
        SetBearer(client, userToken);
        const string id = "integration-non-admin-id";
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsJsonAsync(services.BaseUrl + "/api/rentals/" + id,
                new { resourceId = "4293-R1", quantity = 1, days = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.DeleteAsync(services.BaseUrl + "/api/rentals/" + id)).StatusCode);
    }

    [Fact]
    public async Task SoapEndpoint_ProvidesWsdlAvailabilityAndFault()
    {
        using var client = CreateClient();
        var endpoint = services.BaseUrl + "/AvailabilityService.asmx";
        var wsdl = await client.GetAsync(endpoint + "?wsdl");
        Assert.Equal(HttpStatusCode.OK, wsdl.StatusCode);
        Assert.Contains("GetAvailability", await wsdl.Content.ReadAsStringAsync());

        var success = await PostSoap(client, endpoint, "4293-R1");
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        Assert.Contains("4313", await success.Content.ReadAsStringAsync());

        var fault = await PostSoap(client, endpoint, "4293-UNKNOWN");
        Assert.Equal(HttpStatusCode.InternalServerError, fault.StatusCode);
        var body = await fault.Content.ReadAsStringAsync();
        Assert.Contains("Fault", body);
        Assert.Contains("Invalid resource ID", body);
    }

    [Fact]
    public async Task WebSocket_RequiresJwtAcknowledgesSubscriptionsAndFiltersEvents()
    {
        using var client = CreateClient();
        var adminToken = await Login(client, "admin", "admin123");
        using (var unauthorized = new ClientWebSocket())
        {
            var badUri = new Uri(ToWebSocketUrl(services.BaseUrl) + "?access_token=invalid");
            await Assert.ThrowsAnyAsync<WebSocketException>(
                () => unauthorized.ConnectAsync(badUri, CancellationToken.None));
        }

        using var r1 = await Subscribe(adminToken, "4293-R1");
        using var r2 = await Subscribe(adminToken, "4293-R2");
        using var admin = CreateClient();
        SetBearer(admin, adminToken);

        var created = await admin.PostAsJsonAsync(
            services.BaseUrl + "/api/rentals",
            new { resourceId = "4293-R1", quantity = 1, days = 1 });
        var rental = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = rental.GetProperty("transactionId").GetString()!;

        var createdEvent = await ReceiveEvent(r1);
        AssertEvent(createdEvent, id, "4293-R1", "RentalCreated");
        using (var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(350)))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await r2.ReceiveAsync(
                    new ArraySegment<byte>(new byte[2048]), timeout.Token));
        }

        await admin.PutAsJsonAsync(services.BaseUrl + "/api/rentals/" + id,
            new { resourceId = "4293-R1", quantity = 2, days = 1 });
        AssertEvent(await ReceiveEvent(r1), id, "4293-R1", "RentalUpdated");

        await admin.DeleteAsync(services.BaseUrl + "/api/rentals/" + id);
        AssertEvent(await ReceiveEvent(r1), id, "4293-R1", "RentalDeleted");

        await r1.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes("{")),
            WebSocketMessageType.Text, true, CancellationToken.None);
        using (var malformed = await ReceiveJson(r1, CancellationToken.None))
        {
            Assert.Equal("error", malformed.RootElement.GetProperty("type").GetString());
        }

        await r1.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(new
        {
            action = "subscribe",
            resourceId = "4293-UNKNOWN"
        })), WebSocketMessageType.Text, true, CancellationToken.None);
        using (var invalidResource = await ReceiveJson(r1, CancellationToken.None))
        {
            Assert.Equal("error", invalidResource.RootElement.GetProperty("type").GetString());
        }

        await r1.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(new
        {
            action = "subscribe",
            resourceId = "4293-R2"
        })), WebSocketMessageType.Text, true, CancellationToken.None);
        using (var changed = await ReceiveJson(r1, CancellationToken.None))
        {
            Assert.Equal("subscribed", changed.RootElement.GetProperty("type").GetString());
            Assert.Equal("4293-R2", changed.RootElement.GetProperty("resourceId").GetString());
        }
    }

    private string CreateExpiredToken()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(services.JwtSecret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: "SCM-4293",
            audience: "SCM-4293-Clients",
            claims: [new Claim(ClaimTypes.Role, "User")],
            expires: DateTime.UtcNow.AddMinutes(-5),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<string> Login(HttpClient client, string username, string password)
    {
        var response = await client.PostAsJsonAsync(services.BaseUrl + "/api/auth/login",
            new { username, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("token").GetString()!;
    }

    private static void SetBearer(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

    private static HttpClient CreateClient() =>
        new(new HttpClientHandler { UseProxy = false });

    private async Task<ClientWebSocket> Subscribe(string token, string resourceId)
    {
        var socket = new ClientWebSocket();
        var uri = new Uri(ToWebSocketUrl(services.BaseUrl) +
            "?access_token=" + Uri.EscapeDataString(token));
        await socket.ConnectAsync(uri, CancellationToken.None);
        var message = JsonSerializer.SerializeToUtf8Bytes(new
        {
            action = "subscribe",
            resourceId
        });
        await socket.SendAsync(new ArraySegment<byte>(message),
            WebSocketMessageType.Text, true, CancellationToken.None);
        using var ack = await ReceiveJson(socket, CancellationToken.None);
        Assert.Equal("subscribed", ack.RootElement.GetProperty("type").GetString());
        Assert.Equal(resourceId, ack.RootElement.GetProperty("resourceId").GetString());
        return socket;
    }

    private static async Task<JsonDocument> ReceiveEvent(ClientWebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        return await ReceiveJson(socket, timeout.Token);
    }

    private static async Task<JsonDocument> ReceiveJson(
        ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var bytes = new byte[4096];
        var result = await socket.ReceiveAsync(
            new ArraySegment<byte>(bytes), cancellationToken);
        return JsonDocument.Parse(bytes.AsMemory(0, result.Count));
    }

    private static void AssertEvent(
        JsonDocument document, string transactionId, string resourceId, string type)
    {
        using (document)
        {
            var data = document.RootElement;
            Assert.Equal(transactionId, data.GetProperty("transactionId").GetString());
            Assert.Equal(resourceId, data.GetProperty("resourceId").GetString());
            Assert.Equal(type, data.GetProperty("eventType").GetString());
            Assert.True(data.TryGetProperty("remainingCapacity", out _));
        }
    }

    private static string ToWebSocketUrl(string baseUrl) =>
        "ws" + baseUrl[4..] + "/ws";

    private static async Task<HttpResponseMessage> PostSoap(
        HttpClient client, string endpoint, string resourceId)
    {
        var xml = $"""<?xml version="1.0" encoding="utf-8"?><soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body><GetAvailability xmlns="http://tempuri.org/"><resourceId>{resourceId}</resourceId></GetAvailability></soap:Body></soap:Envelope>""";
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(xml, Encoding.UTF8, "text/xml")
        };
        request.Headers.Add("SOAPAction", "http://tempuri.org/IAvailabilitySoapService/GetAvailability");
        return await client.SendAsync(request);
    }
}
