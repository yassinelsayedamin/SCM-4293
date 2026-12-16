using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

namespace ServiceA.Services;

public class NotificationService
{
    private readonly ConcurrentDictionary<Guid, WebSocket> _clients = new();

    public void AddClient(Guid id, WebSocket socket)
    {
        _clients[id] = socket;
    }

    public void RemoveClient(Guid id)
    {
        _clients.TryRemove(id, out _);
    }

    public async Task BroadcastAsync(string message)
    {
        var bytes = Encoding.UTF8.GetBytes(message);

        foreach (var client in _clients)
        {
            if (client.Value.State != WebSocketState.Open)
            {
                RemoveClient(client.Key);
                continue;
            }

            try
            {
                await client.Value.SendAsync(
                    new ArraySegment<byte>(bytes),
                    WebSocketMessageType.Text,
                    true,
                    CancellationToken.None);
            }
            catch
            {
                RemoveClient(client.Key);
            }
        }
    }
}
