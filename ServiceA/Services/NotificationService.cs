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
        _clients[id] = new Client(socket, resourceId);
    }

    public void RemoveClient(Guid id)
    {
        _clients.TryRemove(id, out _);
    }

    public async Task BroadcastAsync(string resourceId, string message)
    {
        var bytes = Encoding.UTF8.GetBytes(message);

        foreach (var item in _clients)
        {
            var client = item.Value;

            if (client.ResourceId != resourceId)
                continue;

            if (client.Socket.State != WebSocketState.Open)
            {
                RemoveClient(item.Key);
                continue;
            }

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
            }
            catch
            {
                RemoveClient(item.Key);
            }
            finally
            {
                client.Lock.Release();
            }
        }
    }
}