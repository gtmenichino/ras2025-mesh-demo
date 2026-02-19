using Microsoft.AspNetCore.SignalR;

namespace MeshDemo.Api.Hubs;

public class MeshHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        await Clients.Caller.SendAsync("ReceiveProgress", "Connected to mesh computation hub.");
        await base.OnConnectedAsync();
    }
}
