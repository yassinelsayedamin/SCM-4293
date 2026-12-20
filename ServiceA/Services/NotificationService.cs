using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

namespace ServiceA.Services;

public class NotificationService
{
    private class Client
    {
        public WebSocket Socket { get; set; }
        public string ResourceId { get; set; }
        public SemaphoreSlim Lock { get; } = new(1, 1);

        public Client(WebSocket socket, string resourceId)
        {
            Socket = socket;
            ResourceId = resourceId;
        }
    }

    private readonly ConcurrentDictionary<Guid, Client> _clients = new();

    public void AddClient(Guid id, WebSocket socket, string resourceId)
    {
        var client = _clients.GetOrAdd(id, _ => new Client(socket, resourceId));
        client.ResourceId = resourceId;
    }

    public void RemoveClient(Guid id)
    {
        _clients.TryRemove(id, out _);
    }

    public async Task BroadcastAsync(string resourceId, string message)
    {
        foreach (var item in _clients)
        {
            var client = item.Value;

            if (client.ResourceId != resourceId)
                continue;

            await SendAsync(item.Key, message);
        }
    }

    public async Task SendAsync(Guid id, string message)
    {
        if (!_clients.TryGetValue(id, out var client))
            return;

        var bytes = Encoding.UTF8.GetBytes(message);
        await client.Lock.WaitAsync();

        try
        {
            if (client.Socket.State == WebSocketState.Open)
            {
                await client.Socket.SendAsync(
                    new ArraySegment<byte>(bytes),
                    WebSocketMessageType.Text,
                    true,
                    CancellationToken.None);
            }
            else
            {
                RemoveClient(id);
            }
        }
        catch
        {
            RemoveClient(id);
        }
        finally
        {
            client.Lock.Release();
        }
    }
}
